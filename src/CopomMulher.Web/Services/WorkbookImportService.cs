using CopomMulher.Web.Infrastructure;
using CopomMulher.Web.Models;
using System.Security.Cryptography;

namespace CopomMulher.Web.Services;

public sealed class WorkbookImportService(AttendanceDatabase database)
{
    public ImportResult Import(string filePath, string description)
    {
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(filePath)));
        using var db = database.Open();
        var existing = db.Query("SELECT * FROM import_batches WHERE file_hash=? AND status='CONCLUÍDO';", hash).SingleOrDefault();
        if (existing is not null)
        {
            return new ImportResult(S(existing,"id"), I(existing,"rows_read"), I(existing,"rows_imported"),
                I(existing,"rows_skipped"), I(existing,"rows_errors"), true, "Esta mesma planilha já foi importada.");
        }

        var rows = XlsxReader.ReadFirstSheet(filePath);
        var batchId = Guid.NewGuid().ToString();
        var imported = 0;
        var skipped = 0;
        var errors = 0;
        db.Execute("BEGIN IMMEDIATE;");
        try
        {
            db.Execute("INSERT INTO import_batches(id,file_name,file_hash,description,status,created_at) VALUES(?,?,?,?,?,?);",
                batchId, Path.GetFileName(filePath), hash, description, "PROCESSANDO", DateTimeOffset.Now.ToString("O"));
            foreach (var row in rows)
            {
                db.Execute("SAVEPOINT import_row;");
                try
                {
                    ImportRow(db, batchId, row);
                    db.Execute("RELEASE import_row;");
                    imported++;
                }
                catch
                {
                    db.Execute("ROLLBACK TO import_row;");
                    db.Execute("RELEASE import_row;");
                    errors++;
                }
            }
            db.Execute("""
                UPDATE import_batches SET status='CONCLUÍDO',rows_read=?,rows_imported=?,rows_skipped=?,rows_errors=?,completed_at=? WHERE id=?;
                """, rows.Count, imported, skipped, errors, DateTimeOffset.Now.ToString("O"), batchId);
            db.Execute("COMMIT;");
        }
        catch
        {
            db.Execute("ROLLBACK;");
            throw;
        }
        return new ImportResult(batchId, rows.Count, imported, skipped, errors, false,
            errors == 0 ? "Importação concluída com sucesso." : "Importação concluída com linhas que precisam de revisão.");
    }

    private static void ImportRow(SqliteConnectionLite db, string batchId, XlsxRow row)
    {
        string V(string header) => row.Values.GetValueOrDefault(header, "").Trim();
        var attendanceId = Guid.NewGuid().ToString();
        var formId = Guid.NewGuid().ToString();
        var timestamp = V("Carimbo de data/hora");
        var occurrenceDateTime = V("Data/Hora da Ocorrência:");
        var number = V("Número Ocorrência CAD COPOM PMDF:");
        if (string.IsNullOrWhiteSpace(number)) number = $"LEGADO-{row.SourceRow}";
        var now = DateTimeOffset.Now.ToString("O");
        var requiredMissing = string.IsNullOrWhiteSpace(V("Nome da Vítima:")) ||
                              string.IsNullOrWhiteSpace(V("Histórico a Ocorrência:")) ||
                              string.IsNullOrWhiteSpace(V("Número Ocorrência CAD COPOM PMDF:"));
        var registration = V("Registrou BO na DP ?").ToUpperInvariant();
        var result = registration.Contains("NÃO REGISTROU") || registration.Contains("NAO REGISTROU")
            ? "NÃO REVERTIDA"
            : registration.Contains("REGISTROU LOGO")
                ? "REVERTIDA"
                : registration.Contains("AVERIGUADO")
                    ? "AVERIGUADO PELO COPOM MULHER"
                    : "HISTÓRICO IMPORTADO";
        db.Execute("""
            INSERT INTO domestic_violence_forms(id,occurrence_id,resultado_monitoramento,carimbo_data_hora,
            nome_vitima,endereco_vitima,telefone_vitima,data_hora_ocorrencia,nome_agressor,endereco_agressor,
            historico_ocorrencia,comandante_viatura,desfecho,nome_denunciante,endereco_denunciante,
            telefone_denunciante,responsavel_atendimento,parentesco_agressor_vitima,regiao_administrativa,
            tipo_ameaca_agressao,envolvimentos_agressor,faixa_idade_agressor,registro_bo,cpf_vitima,
            numero_ocorrencia_cad,data_nascimento_vitima,telefone_vitima_secundario,ponto_referencia,
            genitora_vitima,outro_envolvimento,import_batch_id,source_row,legacy_incomplete,created_at,updated_at)
            VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?);
            """, formId, attendanceId, result, timestamp, V("Nome da Vítima:"), V("Endereço da Vítima:"),
            V("Telefone da Vítima:"), occurrenceDateTime, V("Nome do Agressor:"), V("Endereço do Agressor:"),
            V("Histórico a Ocorrência:"), V("Comandante/Viatura do atendimento:"), V("Desfecho:"),
            V("Nome do Denunciante:"), V("Endereço do Denunciante:"), V("Telefone do Denunciante:"),
            V("Responsável pelo Atendimento:"), V("Parentesco do agressor com a Vítima:"),
            V("Região Administrativa da Ocorrência:"), V("Tipo de Ameaça ou Agressão:"),
            V("Agressor possui algum envolvimento com:"), V("Idade do Agressor:"), V("Registrou BO na DP ?"),
            V("CPF da Vítima:"), number, V("Data Nascimento da Vítima:"), V("Telefone da Vítima Secundário:"),
            V("Ponto de Referência:"), V("Genitora da Vítima:"), "", batchId, row.SourceRow,
            requiredMissing ? 1 : 0, now, now);
    }

    private static string S(IReadOnlyDictionary<string, object?> row, string key) => Convert.ToString(row.GetValueOrDefault(key)) ?? "";
    private static int I(IReadOnlyDictionary<string, object?> row, string key) => Convert.ToInt32(row.GetValueOrDefault(key) ?? 0);
}
