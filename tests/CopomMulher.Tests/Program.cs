using CopomMulher.Web.Services;
using CopomMulher.Web.Models;
using CopomMulher.Web.Infrastructure;

var failures = new List<string>();
void Check(bool condition, string name)
{
    if (condition) Console.WriteLine($"OK  {name}");
    else { Console.WriteLine($"ERRO {name}"); failures.Add(name); }
}

var hash = PasswordHasher.Hash("Senha@123");
Check(PasswordHasher.Verify("Senha@123", hash), "hash de senha válido");
Check(!PasswordHasher.Verify("senha-errada", hash), "senha incorreta rejeitada");
Check(FormCatalogs.Resultados.SequenceEqual(["REVERTIDA", "NÃO REVERTIDA"]), "resultados homologados");
Check(FormCatalogs.Intervencoes.Keys.SequenceEqual(["REV", "NREV", "AVER_COPOM"]), "códigos de intervenção homologados");
Check(FormCatalogs.RegioesAdministrativas.Contains("Samambaia"), "catálogo de regiões");
Check(Math.Abs(InterventionMetrics.ReversalRate(3, 1) - 75d) < 0.001, "taxa de reversão usa REV / (REV + NREV)");
Check(InterventionMetrics.ReversalRate(0, 0) == 0, "taxa de reversão sem denominador");
Check(OperationalOutcomeClassifier.Classify("NÃO REVERTIDA", false) == OperationalOutcomeKind.NaoClassificado,
    "não revertida não entra no desfecho operacional");
Check(OperationalOutcomeClassifier.Classify("AVERIGUADO - FINALIZADO PELA VTR", false) == OperationalOutcomeKind.FinalizadaVtr,
    "finalizado pela VTR reconhecido explicitamente");
Check(OperationalOutcomeClassifier.Classify("ENDEREÇO ERRADO/INCOMPLETO", false) == OperationalOutcomeKind.EnderecoIncorreto,
    "endereço errado possui categoria própria");
Check(OperationalOutcomeClassifier.Classify("NÃO CABÍVEL PELA AGÊNCIA", false) == OperationalOutcomeKind.NaoCabivel,
    "não cabível possui categoria própria");
Check(OperationalOutcomeClassifier.Classify("VIVA FLOR - ATENDIMENTO REAL", true) == OperationalOutcomeKind.NaoClassificado,
    "Viva Flor real não é teste");
Check(OperationalOutcomeClassifier.Classify("VIVA-FLOR TESTE", true) == OperationalOutcomeKind.VivaFlorTeste,
    "Viva Flor teste exige expressão explícita");
Check(OperationalOutcomeClassifier.Classify("RESULTADO NOVO", false) == OperationalOutcomeKind.NaoClassificado,
    "resultado desconhecido não vira FNZ VTR");

var workbook = Environment.GetEnvironmentVariable("COPOM_TEST_WORKBOOK");
if (!string.IsNullOrWhiteSpace(workbook) && File.Exists(workbook))
{
    var rows = XlsxReader.ReadFirstSheet(workbook);
    Check(rows.Count >= 3990, "leitura das respostas históricas");
    Check(rows[0].Values.ContainsKey("Nome da Vítima:"), "cabeçalho da vítima");
    Check(rows[0].Values.ContainsKey("Número Ocorrência CAD COPOM PMDF:"), "cabeçalho da ocorrência CAD");
}
else Console.WriteLine("INFO teste da planilha não executado; defina COPOM_TEST_WORKBOOK.");

var python = Environment.GetEnvironmentVariable("COPOM_TEST_PYTHON");
var bridge = Path.Combine(AppContext.BaseDirectory, "db_bridge.py");
if (!string.IsNullOrWhiteSpace(python) && File.Exists(python) && File.Exists(bridge))
{
    var tempDir = Path.Combine(Path.GetTempPath(), $"copom-tests-{Guid.NewGuid():N}");
    Directory.CreateDirectory(tempDir);
    try
    {
        var database = new MonitoringDatabase(Path.Combine(tempDir, "test.db"), python, bridge);
        using (var db = database.Open())
        {
            db.Execute("""
                CREATE TABLE occurrences (
                    id TEXT PRIMARY KEY, numero_ocorrencia TEXT NOT NULL, data_ocorrencia TEXT NOT NULL,
                    hora_ocorrencia TEXT NOT NULL, status TEXT NOT NULL, acionamento TEXT NOT NULL,
                    origem_encaminhamento TEXT NOT NULL, intervention_code TEXT NOT NULL DEFAULT '',
                    intervention_status TEXT NOT NULL DEFAULT '', intervention_form_status TEXT NOT NULL DEFAULT '',
                    intervention_observation TEXT NOT NULL DEFAULT '', archived_at TEXT NOT NULL DEFAULT '',
                    archived_by TEXT NOT NULL DEFAULT '', archive_status TEXT NOT NULL DEFAULT '',
                    report_id TEXT NOT NULL DEFAULT '', carimbo_fechamento TEXT NOT NULL DEFAULT '',
                    equipe_pendente TEXT NOT NULL DEFAULT '', updated_at TEXT NOT NULL, row_version INTEGER NOT NULL DEFAULT 1
                );
                """);
            db.Execute("""
                CREATE TABLE report_runs (
                    id TEXT PRIMARY KEY,equipe TEXT,integrantes TEXT,inicio TEXT,fim TEXT,concluidas INTEGER,
                    pendentes INTEGER,volumetria INTEGER,alteracoes_servico TEXT,texto_completo TEXT,
                    created_by TEXT,created_at TEXT
                );
                """);
            db.Execute("""
                CREATE TABLE report_items (
                    report_id TEXT NOT NULL,occurrence_id TEXT NOT NULL UNIQUE,status_fechamento TEXT NOT NULL,
                    PRIMARY KEY(report_id,occurrence_id)
                );
                """);
            db.Execute("""
                CREATE TABLE current_shifts (
                    id TEXT PRIMARY KEY,equipe TEXT,integrantes TEXT,inicio_turno TEXT,usuario_abertura TEXT,
                    status TEXT,encerrado_at TEXT DEFAULT '',report_id TEXT DEFAULT ''
                );
                """);
            db.Execute("""
                CREATE TABLE audit_logs (
                    id TEXT PRIMARY KEY,username TEXT,action TEXT,entity TEXT,entity_id TEXT,summary TEXT,created_at TEXT
                );
                """);
            var now = DateTimeOffset.Now.ToString("O");
            db.Execute("""
                INSERT INTO occurrences(id,numero_ocorrencia,data_ocorrencia,hora_ocorrencia,status,acionamento,
                origem_encaminhamento,updated_at) VALUES('done','2026-1','2026-07-22','08:00','CONCLUÍDA',
                'COPOM 190','FINALIZADO PELA VTR',?);
                """, now);
            db.Execute("""
                INSERT INTO occurrences(id,numero_ocorrencia,data_ocorrencia,hora_ocorrencia,status,acionamento,
                origem_encaminhamento,updated_at) VALUES('pending','2026-2','2026-07-22','08:30','PENDENTE',
                'COPOM 190','',?);
                """, now);
        }
        var reporting = new ReportingService(database);
        reporting.Finalize(new FinalizeReportInput { Equipe = "A" }, "tester");
        reporting.Finalize(new FinalizeReportInput { Equipe = "A" }, "tester");
        using (var db = database.Open())
        {
            Check(Convert.ToInt32(db.Scalar("SELECT COUNT(*) FROM report_items WHERE occurrence_id='done';") ?? 0) == 1,
                "ocorrência arquivada não entra em novo fechamento");
            Check(!string.IsNullOrWhiteSpace(Convert.ToString(db.Scalar("SELECT archived_at FROM occurrences WHERE id='done';"))),
                "finalização grava arquivamento explícito");
            Check(string.IsNullOrWhiteSpace(Convert.ToString(db.Scalar("SELECT archived_at FROM occurrences WHERE id='pending';"))),
                "pendência permanece sem arquivamento");
            db.Execute("""
                INSERT INTO occurrences(id,numero_ocorrencia,data_ocorrencia,hora_ocorrencia,status,acionamento,
                origem_encaminhamento,intervention_code,intervention_status,intervention_form_status,updated_at)
                VALUES('blocked','2026-3','2026-07-22','09:00','CONCLUÍDA','COPOM 190','DELEGACIA',
                'REV','INICIADA','PENDENTE',?);
                """, DateTimeOffset.Now.ToString("O"));
        }
        var blocked = false;
        try { reporting.Finalize(new FinalizeReportInput { Equipe = "A" }, "tester"); }
        catch (InvalidOperationException) { blocked = true; }
        Check(blocked, "finalização bloqueada com intervenção pendente");
    }
    finally
    {
        Directory.Delete(tempDir, true);
    }
}
else Console.WriteLine("INFO testes SQLite não executados; defina COPOM_TEST_PYTHON.");

return failures.Count == 0 ? 0 : 1;
