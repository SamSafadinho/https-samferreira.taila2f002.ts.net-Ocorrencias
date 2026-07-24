using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace CopomMulher.Web.Services;

public sealed record XlsxRow(string SheetName, int SourceRow, IReadOnlyDictionary<string, string> Values);

public static class XlsxReader
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static IReadOnlyList<XlsxRow> ReadFirstSheet(string filePath)
    {
        using var archive = ZipFile.OpenRead(filePath);
        var shared = ReadSharedStrings(archive);
        var dateStyles = ReadDateStyles(archive);
        var sheet = ResolveSheets(archive).First();
        return ReadSheet(archive, sheet.Name, sheet.Path, shared, dateStyles, false);
    }

    public static IReadOnlyList<XlsxRow> ReadAllSheets(string filePath)
    {
        using var archive = ZipFile.OpenRead(filePath);
        var shared = ReadSharedStrings(archive);
        var dateStyles = ReadDateStyles(archive);
        var result = new List<XlsxRow>();
        foreach (var sheet in ResolveSheets(archive))
            result.AddRange(ReadSheet(archive, sheet.Name, sheet.Path, shared, dateStyles, true));
        return result;
    }

    public static string HeaderKey(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.IsLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : ' ');
        }
        return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static IReadOnlyList<XlsxRow> ReadSheet(
        ZipArchive archive, string sheetName, string sheetPath, IReadOnlyList<string> shared,
        HashSet<int> dateStyles, bool detectHeader)
    {
        var entry = archive.GetEntry(sheetPath) ?? throw new InvalidDataException($"Planilha não encontrada: {sheetPath}");
        using var stream = entry.Open();
        var rows = XDocument.Load(stream).Descendants(Main + "row").ToList();
        if (rows.Count == 0) return [];

        var headerIndex = detectHeader ? FindHeaderRow(rows, shared, dateStyles) : 0;
        if (headerIndex < 0) return [];
        var headers = BuildUniqueHeaders(ReadRow(rows[headerIndex], shared, dateStyles));
        var result = new List<XlsxRow>();
        foreach (var row in rows.Skip(headerIndex + 1))
        {
            var valuesByColumn = ReadRow(row, shared, dateStyles);
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in headers)
                values[header.Value] = valuesByColumn.GetValueOrDefault(header.Key, "").Trim();
            if (values.Values.All(string.IsNullOrWhiteSpace)) continue;
            var sourceRow = int.TryParse(row.Attribute("r")?.Value, out var parsed)
                ? parsed : result.Count + headerIndex + 2;
            result.Add(new XlsxRow(sheetName, sourceRow, values));
        }
        return result;
    }

    private static int FindHeaderRow(IReadOnlyList<XElement> rows, IReadOnlyList<string> shared, HashSet<int> dateStyles)
    {
        for (var i = 0; i < Math.Min(rows.Count, 20); i++)
        {
            var keys = ReadRow(rows[i], shared, dateStyles).Values.Select(HeaderKey).ToList();
            if (keys.Any(x => x.Contains("OCORRENCIA")) &&
                keys.Any(x => x.Contains("ACIONAMENTO") || x.Contains("FORMA DA VIOLENCIA")))
                return i;
        }
        return -1;
    }

    private static Dictionary<int, string> BuildUniqueHeaders(IReadOnlyDictionary<int, string> cells)
    {
        var result = new Dictionary<int, string>();
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in cells.OrderBy(x => x.Key))
        {
            var header = NormalizeHeader(cell.Value);
            if (string.IsNullOrWhiteSpace(header)) header = $"COLUNA_{cell.Key + 1}";
            counts[header] = counts.GetValueOrDefault(header) + 1;
            result[cell.Key] = counts[header] == 1 ? header : $"{header}#{counts[header]}";
        }
        return result;
    }

    private static Dictionary<int, string> ReadRow(XElement row, IReadOnlyList<string> shared, HashSet<int> dateStyles)
    {
        var result = new Dictionary<int, string>();
        foreach (var cell in row.Elements(Main + "c"))
        {
            var reference = cell.Attribute("r")?.Value ?? "A1";
            var column = ColumnIndex(reference);
            var type = cell.Attribute("t")?.Value ?? "";
            var raw = cell.Element(Main + "v")?.Value ?? "";
            string value;
            if (type == "s" && int.TryParse(raw, out var sharedIndex) && sharedIndex >= 0 && sharedIndex < shared.Count)
                value = shared[sharedIndex];
            else if (type == "inlineStr")
                value = string.Concat(cell.Descendants(Main + "t").Select(x => x.Value));
            else if (type == "b") value = raw == "1" ? "Sim" : "Não";
            else
            {
                var styleIndex = int.TryParse(cell.Attribute("s")?.Value, out var style) ? style : -1;
                if (dateStyles.Contains(styleIndex) &&
                    double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var oa))
                {
                    try { value = DateTime.FromOADate(oa).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }
                    catch { value = raw; }
                }
                else value = raw;
            }
            result[column] = value;
        }
        return result;
    }

    private static List<string> ReadSharedStrings(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null) return [];
        using var stream = entry.Open();
        return XDocument.Load(stream).Descendants(Main + "si")
            .Select(si => string.Concat(si.Descendants(Main + "t").Select(x => x.Value))).ToList();
    }

    private static HashSet<int> ReadDateStyles(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/styles.xml");
        if (entry is null) return [];
        using var stream = entry.Open();
        var doc = XDocument.Load(stream);
        var custom = doc.Descendants(Main + "numFmt").ToDictionary(
            x => int.Parse(x.Attribute("numFmtId")!.Value), x => x.Attribute("formatCode")?.Value ?? "");
        var result = new HashSet<int>();
        var xfs = doc.Descendants(Main + "cellXfs").Elements(Main + "xf").ToList();
        for (var i = 0; i < xfs.Count; i++)
        {
            var numFmtId = int.TryParse(xfs[i].Attribute("numFmtId")?.Value, out var id) ? id : 0;
            var builtInDate = (numFmtId >= 14 && numFmtId <= 22) || (numFmtId >= 45 && numFmtId <= 47);
            var format = custom.GetValueOrDefault(numFmtId, "").ToLowerInvariant();
            if (builtInDate || format.Contains('y') || format.Contains("dd") || format.Contains("hh") || format.Contains("ss"))
                result.Add(i);
        }
        return result;
    }

    private static IReadOnlyList<(string Name, string Path)> ResolveSheets(ZipArchive archive)
    {
        var workbookEntry = archive.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("workbook.xml ausente.");
        using var workbookStream = workbookEntry.Open();
        var workbook = XDocument.Load(workbookStream);
        var relEntry = archive.GetEntry("xl/_rels/workbook.xml.rels")
            ?? throw new InvalidDataException("Relacionamentos do workbook ausentes.");
        using var relStream = relEntry.Open();
        var relationships = XDocument.Load(relStream);
        var targets = relationships.Descendants().Where(x => x.Attribute("Id") is not null)
            .ToDictionary(x => x.Attribute("Id")!.Value, x => x.Attribute("Target")?.Value ?? "");
        var result = new List<(string Name, string Path)>();
        foreach (var sheet in workbook.Descendants(Main + "sheet"))
        {
            var relationshipId = sheet.Attribute(Rel + "id")?.Value ?? "";
            if (!targets.TryGetValue(relationshipId, out var target) || string.IsNullOrWhiteSpace(target)) continue;
            target = target.Replace('\\', '/').TrimStart('/');
            var path = target.StartsWith("xl/", StringComparison.OrdinalIgnoreCase) ? target : $"xl/{target}";
            result.Add((sheet.Attribute("name")?.Value ?? $"Aba {result.Count + 1}", path));
        }
        if (result.Count == 0) throw new InvalidDataException("O arquivo não contém abas.");
        return result;
    }

    private static int ColumnIndex(string reference)
    {
        var value = 0;
        foreach (var ch in reference.TakeWhile(char.IsLetter))
            value = value * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        return value - 1;
    }

    private static string NormalizeHeader(string value)
    {
        while (value.Contains("  ")) value = value.Replace("  ", " ");
        return value.Trim();
    }
}
