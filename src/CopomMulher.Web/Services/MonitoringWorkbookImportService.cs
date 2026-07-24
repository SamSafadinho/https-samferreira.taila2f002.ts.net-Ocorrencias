using CopomMulher.Web.Infrastructure;
using CopomMulher.Web.Models;
using System.Globalization;
using System.Security.Cryptography;

namespace CopomMulher.Web.Services;

public sealed class MonitoringWorkbookImportService(MonitoringDatabase database)
{
    public ImportResult Import(string filePath, string description)
    {
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(filePath)));
        using var db = database.Open();
        var existing = db.Query("SELECT * FROM import_batches WHERE file_hash=? AND status='CONCLUÍDO';", hash).SingleOrDefault();
        if (existing is not null)
            return new ImportResult(S(existing, "id"), I(existing, "rows_read"), I(existing, "rows_imported"),
                I(existing, "rows_skipped"), I(existing, "rows_errors"), true, "Esta planilha de monitoramento já foi importada.");

        var rows = XlsxReader.ReadAllSheets(filePath);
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
                    if (ImportRow(db, batchId, row)) imported++; else skipped++;
                    db.Execute("RELEASE import_row;");
                }
                catch
                {
                    db.Execute("ROLLBACK TO import_row;");
                    db.Execute("RELEASE import_row;");
                    errors++;
                }
            }
            db.Execute("""
                UPDATE import_batches SET status='CONCLUÍDO',rows_read=?,rows_imported=?,rows_skipped=?,
                rows_errors=?,completed_at=? WHERE id=?;
                """, rows.Count, imported, skipped, errors, DateTimeOffset.Now.ToString("O"), batchId);
            db.Execute("COMMIT;");
        }
        catch
        {
            db.Execute("ROLLBACK;");
            throw;
        }
        return new ImportResult(batchId, rows.Count, imported, skipped, errors, false,
            errors == 0 ? "Banco de monitoramento importado com sucesso." : "Importação concluída com linhas para revisão.");
    }

    private static bool ImportRow(SqliteConnectionLite db, string batchId, XlsxRow row)
    {
        var cells = row.Values.Select(x => (Key: XlsxReader.HeaderKey(x.Key), Value: x.Value.Trim())).ToList();
        string First(params string[] candidates)
        {
            foreach (var candidate in candidates)
            {
                var key = XlsxReader.HeaderKey(candidate);
                var found = cells.FirstOrDefault(x => x.Key == key || x.Key.StartsWith(key + " "));
                if (!string.IsNullOrWhiteSpace(found.Value)) return found.Value;
            }
            return "";
        }
        List<string> All(string candidate)
        {
            var key = XlsxReader.HeaderKey(candidate);
            return cells.Where(x => x.Key == key || x.Key.StartsWith(key + " "))
                .Select(x => x.Value).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
        }

        var numbers = All("NÚMERO DA OCORRÊNCIA");
        if (numbers.Count == 0) numbers = All("Nº DA OCORRÊNCIA");
        var number = numbers.FirstOrDefault() ?? First("OCORRÊNCIA");
        var acionamento = First("ACIONAMENTO", "ACIONAMENTOS");
        if (string.IsNullOrWhiteSpace(number) || string.IsNullOrWhiteSpace(acionamento)) return false;

        var date = NormalizeDate(First("DATA"), number);
        var time = NormalizeTime(First("HORA"), number);
        var archived = row.SheetName.StartsWith("ARQUIVO_", StringComparison.OrdinalIgnoreCase);
        var stamp = First("CARIMBO", "CARIMBO DE FECHAMENTO", "FECHAMENTO");
        var team = First("EQUIPE QUE DEIXOU EM ANDAMENTO", "EQUIPE PENDENTE", "EQUIPE");
        var status = archived || !string.IsNullOrWhiteSpace(stamp)
            ? "CONCLUÍDA"
            : team.Contains("PENDENTE", StringComparison.OrdinalIgnoreCase) ? "EM ANDAMENTO" : "PENDENTE";
        var observations = All("OBSERVAÇÃO");
        var now = DateTimeOffset.Now.ToString("O");
        var existing = db.Query("SELECT id,report_id FROM occurrences WHERE numero_ocorrencia=? LIMIT 1;", number).SingleOrDefault();
        if (existing is null)
        {
            db.Execute("""
                INSERT INTO occurrences(id,acionamento,forma_violencia,numero_ocorrencia,data_ocorrencia,hora_ocorrencia,
                bpm,mesa,cidade,viatura_comandante,origem_encaminhamento,numero_ocorrencia_duplicada,
                numero_ocorrencia_duplicada_2,observacao,equipe_pendente,carimbo_fechamento,status,archive_status,
                archived_at,archived_by,report_id,import_batch_id,source_sheet,source_row,created_at,updated_at)
                VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?);
                """, Guid.NewGuid().ToString(), acionamento, First("FORMA DA VIOLÊNCIA"), number, date, time,
                First("BPM"), First("MESA"), First("CIDADE"), First("VIATURA E COMANDANTE", "VIATURA/COMANDANTE"),
                First("ORIGEM/ ENCAMINHAMENTO", "ORIGEM", "ENCAMINHAMENTO"),
                numbers.ElementAtOrDefault(1) ?? "", numbers.ElementAtOrDefault(2) ?? "",
                string.Join(" | ", observations), team, stamp, status,
                archived ? "ARQUIVADA" : "", archived ? now : "", archived ? "IMPORTAÇÃO EXCEL" : "",
                archived ? $"IMPORT:{batchId}" : "", batchId, row.SheetName, row.SourceRow, now, now);
            return true;
        }

        var existingReport = S(existing, "report_id");
        var mayArchive = archived && existingReport.StartsWith("IMPORT:", StringComparison.OrdinalIgnoreCase);
        db.Execute("""
            UPDATE occurrences SET acionamento=?,forma_violencia=?,data_ocorrencia=?,hora_ocorrencia=?,bpm=?,mesa=?,
            cidade=?,viatura_comandante=?,origem_encaminhamento=?,numero_ocorrencia_duplicada=?,
            numero_ocorrencia_duplicada_2=?,observacao=?,equipe_pendente=?,carimbo_fechamento=?,status=?,
            archive_status=?,archived_at=?,archived_by=?,report_id=?,import_batch_id=?,source_sheet=?,source_row=?,
            updated_at=?,row_version=row_version+1 WHERE id=?;
            """, acionamento, First("FORMA DA VIOLÊNCIA"), date, time, First("BPM"), First("MESA"), First("CIDADE"),
            First("VIATURA E COMANDANTE", "VIATURA/COMANDANTE"),
            First("ORIGEM/ ENCAMINHAMENTO", "ORIGEM", "ENCAMINHAMENTO"),
            numbers.ElementAtOrDefault(1) ?? "", numbers.ElementAtOrDefault(2) ?? "",
            string.Join(" | ", observations), team, stamp, status,
            archived && mayArchive ? "ARQUIVADA" : "", archived && mayArchive ? now : "",
            archived && mayArchive ? "IMPORTAÇÃO EXCEL" : "", archived && mayArchive ? $"IMPORT:{batchId}" : "",
            batchId, row.SheetName, row.SourceRow, now, S(existing, "id"));
        return true;
    }

    private static string NormalizeDate(string value, string occurrenceNumber)
    {
        if (DateTime.TryParse(value, CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.None, out var parsed) &&
            parsed.Year is >= 2000 and <= 2100)
            return parsed.ToString("yyyy-MM-dd");
        if (occurrenceNumber.Length >= 8 &&
            DateTime.TryParseExact(occurrenceNumber[..8], "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out parsed))
            return parsed.ToString("yyyy-MM-dd");
        return value;
    }

    private static string NormalizeTime(string value, string occurrenceNumber)
    {
        if (TimeSpan.TryParse(value.Replace('.', ':'), CultureInfo.GetCultureInfo("pt-BR"), out var parsed))
            return parsed.ToString(@"hh\:mm");
        if (DateTime.TryParse(value, out var date) && date.TimeOfDay != TimeSpan.Zero)
            return date.ToString("HH:mm");
        if (occurrenceNumber.Length >= 12 && TimeSpan.TryParseExact(occurrenceNumber.Substring(8, 4), "hhmm",
                CultureInfo.InvariantCulture, out parsed))
            return parsed.ToString(@"hh\:mm");
        return value;
    }

    private static string S(IReadOnlyDictionary<string, object?> row, string key) =>
        Convert.ToString(row.GetValueOrDefault(key)) ?? "";
    private static int I(IReadOnlyDictionary<string, object?> row, string key) =>
        Convert.ToInt32(row.GetValueOrDefault(key) ?? 0);
}
