using System.Text;
using CopomMulher.Web.Infrastructure;
using CopomMulher.Web.Models;

namespace CopomMulher.Web.Services;

public sealed class ReportingService(MonitoringDatabase database)
{
    public void StartShift(string team, string username)
    {
        team = team.Trim().ToUpperInvariant();
        if (!FormCatalogs.Equipes.TryGetValue(team, out var members))
            throw new InvalidOperationException("Equipe inválida.");
        using var db = database.Open();
        var open = db.Query("SELECT equipe FROM current_shifts WHERE status='ABERTO' LIMIT 1;").SingleOrDefault();
        if (open is not null)
            throw new InvalidOperationException($"Já existe um turno aberto para a Equipe {S(open, "equipe")}.");
        var now = DateTimeOffset.Now.ToString("O");
        db.Execute("""
            INSERT INTO current_shifts(id,equipe,integrantes,inicio_turno,usuario_abertura,status)
            VALUES(?,?,?,?,?,'ABERTO');
            """, Guid.NewGuid().ToString(), team, members, now, username);
        db.Execute("INSERT INTO audit_logs(id,username,action,entity,entity_id,summary,created_at) VALUES(?,?,?,?,?,?,?);",
            Guid.NewGuid().ToString(), username, "INICIAR TURNO", "Turno", team,
            $"Turno aberto para a Equipe {team}", now);
    }

    public FinalizedReportViewModel Finalize(FinalizeReportInput input, string username)
    {
        var team = input.Equipe.Trim().ToUpperInvariant();
        if (!FormCatalogs.Equipes.TryGetValue(team, out var members))
            throw new InvalidOperationException("Equipe inválida.");

        using var db = database.Open();
        var rows = db.Query("""
            SELECT o.* FROM occurrences o
            LEFT JOIN report_items ri ON ri.occurrence_id=o.id
            WHERE o.status<>'HISTÓRICO IMPORTADO'
              AND o.archived_at='' AND o.report_id='' AND ri.occurrence_id IS NULL
            ORDER BY o.data_ocorrencia,o.hora_ocorrencia;
            """).ToList();
        if (rows.Count == 0) throw new InvalidOperationException("Não há ocorrências novas para finalizar neste relatório.");

        var interventionIssues = rows.Where(row =>
        {
            var code = S(row,"intervention_code").ToUpperInvariant();
            var interventionStatus = S(row,"intervention_status").ToUpperInvariant();
            var formStatus = S(row,"intervention_form_status").ToUpperInvariant();
            if (code is "REV" or "NREV") return formStatus != "SIM" || interventionStatus != "CONCLUÍDA";
            if (code == "AVER_COPOM") return formStatus != "SIM" || interventionStatus != "CONCLUÍDA" ||
                string.IsNullOrWhiteSpace(S(row,"intervention_observation"));
            var legacyResult = S(row,"resultado_monitoramento").ToUpperInvariant();
            return code.Length == 0 && (legacyResult == "REVERTIDA" || legacyResult == "NÃO REVERTIDA" ||
                legacyResult == "NAO REVERTIDA" || legacyResult.Contains("AVERIGUADO PELO COPOM"));
        }).Select(row => FirstNonEmpty(S(row,"numero_ocorrencia"), "SEM Nº")).Distinct().ToList();
        if (interventionIssues.Count > 0)
            throw new InvalidOperationException($"Abertura de fechamento bloqueada. Corrija o preenchimento de intervenção nas ocorrências: {string.Join(", ", interventionIssues)}.");

        var now = DateTimeOffset.Now;
        var openShift = db.Query("SELECT id,equipe,inicio_turno FROM current_shifts WHERE status='ABERTO' LIMIT 1;").SingleOrDefault();
        if (openShift is not null && !string.Equals(S(openShift, "equipe"), team, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"O turno aberto pertence à Equipe {S(openShift, "equipe")}. Finalize com a equipe correta.");
        var lastEndText = Convert.ToString(db.Scalar("SELECT fim FROM report_runs ORDER BY created_at DESC LIMIT 1;"));
        var startText = openShift is null ? lastEndText : S(openShift, "inicio_turno");
        var start = DateTimeOffset.TryParse(startText, out var parsedStart) ? parsedStart : InitialStart(now);
        var counters = new Dictionary<string, ReportCounter>(StringComparer.OrdinalIgnoreCase)
        {
            ["COPOM 190"] = new(), ["DMPP"] = new(), ["CIME"] = new(), ["CEPOL"] = new(), ["VIVA FLOR"] = new()
        };
        var pendingRows = new List<Dictionary<string, object?>>();
        var completedRows = new List<Dictionary<string, object?>>();
        var pendingNumbers = new List<string>();

        foreach (var row in rows)
        {
            var status = S(row,"status").ToUpperInvariant();
            var origin = S(row,"acionamento").ToUpperInvariant();
            var outcome = $"{status} {S(row,"origem_encaminhamento")}".ToUpperInvariant();
            var agency = IdentifyAgency(origin, outcome);
            if (string.IsNullOrWhiteSpace(status) || status == "PENDENTE" || status.Contains("ANDAMENTO"))
            {
                pendingRows.Add(row);
                pendingNumbers.Add($"{FirstNonEmpty(S(row,"numero_ocorrencia"), "SEM Nº")} ({agency})");
                continue;
            }
            completedRows.Add(row);
            CountOutcome(outcome, counters[agency], agency == "VIVA FLOR");
        }

        var reportId = Guid.NewGuid().ToString();
        var agencySummaries = counters.Select(pair => pair.Value.ToViewModel(pair.Key)).ToList();
        var reversedInterventions = rows.Count(row => S(row,"intervention_code") == "REV");
        var notReversedInterventions = rows.Count(row => S(row,"intervention_code") == "NREV");
        var checkedInterventions = rows.Count(row => S(row,"intervention_code") == "AVER_COPOM");
        var fullText = BuildText(team, members, start, now, completedRows.Count, pendingRows.Count,
            pendingNumbers, agencySummaries, input.AlteracoesServico.Trim(), reversedInterventions,
            notReversedInterventions, checkedInterventions);

        db.Execute("BEGIN IMMEDIATE;");
        try
        {
            db.Execute("""
                INSERT INTO report_runs(id,equipe,integrantes,inicio,fim,concluidas,pendentes,volumetria,
                alteracoes_servico,texto_completo,created_by,created_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?);
                """, reportId, team, members, start.ToString("O"), now.ToString("O"), completedRows.Count,
                pendingRows.Count, rows.Count, input.AlteracoesServico.Trim(), fullText, username, now.ToString("O"));
            foreach (var row in completedRows)
            {
                var occurrenceId = S(row,"id");
                db.Execute("INSERT OR ABORT INTO report_items(report_id,occurrence_id,status_fechamento) VALUES(?,?,?);",
                    reportId, occurrenceId, S(row,"status"));
                db.Execute("""
                    UPDATE occurrences SET archive_status='ARQUIVADA',archived_at=?,archived_by=?,report_id=?,
                    carimbo_fechamento=?,equipe_pendente=?,updated_at=?,row_version=row_version+1
                    WHERE id=? AND archived_at='' AND report_id='';
                    """, now.ToString("O"), username, reportId, $"FNZ PELA EQUIPE {team}",
                    $"EQUIPE {team}", now.ToString("O"), occurrenceId);
                if (Convert.ToInt32(db.Scalar("SELECT changes();") ?? 0) != 1)
                    throw new InvalidOperationException($"A ocorrência {FirstNonEmpty(S(row,"numero_ocorrencia"), occurrenceId)} já foi arquivada.");
            }
            foreach (var row in pendingRows)
                db.Execute("UPDATE occurrences SET equipe_pendente=?,updated_at=?,row_version=row_version+1 WHERE id=?;",
                    $"EQUIPE PENDENTE: {team}", now.ToString("O"), S(row,"id"));
            if (openShift is not null)
                db.Execute("UPDATE current_shifts SET status='ENCERRADO',encerrado_at=?,report_id=? WHERE id=? AND status='ABERTO';",
                    now.ToString("O"), reportId, S(openShift, "id"));
            db.Execute("INSERT INTO audit_logs(id,username,action,entity,entity_id,summary,created_at) VALUES(?,?,?,?,?,?,?);",
                Guid.NewGuid().ToString(), username, "FINALIZAR RELATÓRIO", "Relatório", reportId,
                $"Equipe {team}: {completedRows.Count} concluídas e {pendingRows.Count} pendentes", now.ToString("O"));
            db.Execute("COMMIT;");
        }
        catch
        {
            db.Execute("ROLLBACK;");
            throw;
        }

        return new FinalizedReportViewModel(reportId, team, members, start.ToString("dd/MM/yyyy HH:mm"),
            now.ToString("dd/MM/yyyy HH:mm"), completedRows.Count, pendingRows.Count, rows.Count,
            pendingNumbers, agencySummaries, input.AlteracoesServico.Trim(), fullText);
    }

    private static DateTimeOffset InitialStart(DateTimeOffset now)
    {
        var start = new DateTimeOffset(now.Year, now.Month, now.Day, 7, 0, 0, now.Offset);
        return start > now ? start.AddDays(-1) : start;
    }

    private static string BuildText(string team, string members, DateTimeOffset start, DateTimeOffset end,
        int completed, int pending, IReadOnlyList<string> pendingNumbers,
        IReadOnlyList<ReportAgencySummary> agencies, string changes, int reversedInterventions,
        int notReversedInterventions, int checkedInterventions)
    {
        var text = new StringBuilder();
        text.AppendLine("📋 RELATÓRIO COPOM MULHER");
        text.AppendLine($"📅 Data: {end:dd/MM/yyyy}");
        text.AppendLine($"🕒 Período: {start:HH:mm}h às {end:HH:mm}h");
        text.AppendLine($"👥 Equipe: {team} - {members}");
        foreach (var agency in agencies)
        {
            text.AppendLine().AppendLine($"📂 {agency.Name}:");
            if (agency.Total == 0) { text.AppendLine("➖ Sem ocorrências."); continue; }
            AppendIf(text, "⚠️ FNZ pela VTR", agency.FinalizadaVtr);
            AppendIf(text, "🚔 Delegacia", agency.Delegacia);
            AppendIf(text, "😶 Não Localizada", agency.NaoLocalizadas);
            AppendIf(text, "👎 Não Houve Violência", agency.NaoHouveViolencia);
            AppendIf(text, "👭 Duplicada", agency.Duplicadas);
            AppendIf(text, "🪫 Sem Recurso", agency.SemRecurso);
            AppendIf(text, "❌ Cancelada", agency.Canceladas);
            AppendIf(text, "📍 Endereço errado/incompleto", agency.EnderecoIncorreto);
            AppendIf(text, "⛔ Não cabível", agency.NaoCabivel);
            AppendIf(text, "❓ Não classificado", agency.NaoClassificado);
            AppendIf(text, "🌷 Viva Flor Teste", agency.TestesVivaFlor);
            text.AppendLine($">> Subtotal: {agency.Total}");
        }
        text.AppendLine().AppendLine($"✅ CONCLUÍDAS: {completed}");
        text.AppendLine($"🚩 PENDENTES: {pending}");
        text.AppendLine($"📈 VOLUMETRIA TOTAL: {completed + pending}");
        text.AppendLine().AppendLine("👩‍✈️ INTERVENÇÕES DO COPOM MULHER:");
        text.AppendLine($"😍 Revertidas: {reversedInterventions}");
        text.AppendLine($"😢 Não revertidas: {notReversedInterventions}");
        text.AppendLine($"✅ Averiguadas pelo COPOM Mulher: {checkedInterventions}");
        text.AppendLine().AppendLine("🚩 LISTA DE PENDÊNCIAS:");
        if (pendingNumbers.Count == 0) text.AppendLine("Nenhuma.");
        else foreach (var number in pendingNumbers) text.AppendLine($"• {number}");
        text.AppendLine().AppendLine($"Alterações do Serviço: {changes}");
        return text.ToString().TrimEnd();
    }

    private static void AppendIf(StringBuilder text, string label, int count) { if (count > 0) text.AppendLine($"{label}: {count}"); }
    private static string IdentifyAgency(string origin, string outcome)
    {
        if (origin.Contains("DMPP")) return "DMPP";
        if (origin.Contains("CIME")) return "CIME";
        if (origin.Contains("CEPOL")) return "CEPOL";
        if (origin.Contains("VIVA FLOR") || outcome.Contains("VIVA-FLOR") || outcome.Contains("VIVA FLOR")) return "VIVA FLOR";
        return "COPOM 190";
    }
    private static void CountOutcome(string value, ReportCounter counter, bool vivaFlor)
    {
        counter.Total++;
        switch (OperationalOutcomeClassifier.Classify(value, vivaFlor))
        {
            case OperationalOutcomeKind.Delegacia: counter.Delegacia++; break;
            case OperationalOutcomeKind.FinalizadaVtr: counter.FinalizadaVtr++; break;
            case OperationalOutcomeKind.NaoLocalizada: counter.NaoLocalizadas++; break;
            case OperationalOutcomeKind.NaoHouveViolencia: counter.NaoHouveViolencia++; break;
            case OperationalOutcomeKind.Duplicada: counter.Duplicadas++; break;
            case OperationalOutcomeKind.SemRecurso: counter.SemRecurso++; break;
            case OperationalOutcomeKind.Cancelada: counter.Canceladas++; break;
            case OperationalOutcomeKind.EnderecoIncorreto: counter.EnderecoIncorreto++; break;
            case OperationalOutcomeKind.NaoCabivel: counter.NaoCabivel++; break;
            case OperationalOutcomeKind.VivaFlorTeste: counter.Tests++; break;
            default: counter.NaoClassificado++; break;
        }
    }
    private static string S(IReadOnlyDictionary<string, object?> row, string key) => Convert.ToString(row.GetValueOrDefault(key)) ?? "";
    private static string FirstNonEmpty(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
    private sealed class ReportCounter
    {
        public int Total, Delegacia, FinalizadaVtr, NaoLocalizadas, NaoHouveViolencia,
            Duplicadas, SemRecurso, Canceladas, EnderecoIncorreto, NaoCabivel, NaoClassificado, Tests;
        public ReportAgencySummary ToViewModel(string name) => new(name, Total, Delegacia, FinalizadaVtr,
            NaoLocalizadas, NaoHouveViolencia, Duplicadas, SemRecurso, Canceladas,
            EnderecoIncorreto, NaoCabivel, NaoClassificado, Tests);
    }
}
