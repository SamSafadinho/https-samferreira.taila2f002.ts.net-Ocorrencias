using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace CopomMulher.Web.Infrastructure;

public class SqliteDatabase
{
    public string Path { get; }
    public string PythonExecutable { get; }
    public string BridgePath { get; }

    public SqliteDatabase(string path, string pythonExecutable, string bridgePath)
    {
        Path = path;
        PythonExecutable = pythonExecutable;
        BridgePath = bridgePath;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
    }

    public SqliteConnectionLite Open() => new(Path, PythonExecutable, BridgePath);
}

public sealed class MonitoringDatabase(string path, string pythonExecutable, string bridgePath)
    : SqliteDatabase(path, pythonExecutable, bridgePath);

public sealed class AttendanceDatabase(string path, string pythonExecutable, string bridgePath)
    : SqliteDatabase(path, pythonExecutable, bridgePath);

public sealed class SqliteConnectionLite : IDisposable
{
    private readonly Process _process;
    private readonly object _gate = new();
    private bool _disposed;

    public SqliteConnectionLite(string databasePath, string pythonExecutable, string bridgePath)
    {
        if (!File.Exists(bridgePath)) throw new FileNotFoundException("Ponte SQLite não encontrada.", bridgePath);
        var start = new ProcessStartInfo
        {
            FileName = pythonExecutable,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardInputEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        start.ArgumentList.Add("-u");
        start.ArgumentList.Add(bridgePath);
        start.ArgumentList.Add(databasePath);
        _process = Process.Start(start) ?? throw new InvalidOperationException("Não foi possível iniciar a ponte SQLite.");
        var hello = _process.StandardOutput.ReadLine();
        if (hello is null || !hello.Contains("ready", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"A ponte SQLite não iniciou corretamente. {_process.StandardError.ReadToEnd()}");
    }

    public int Execute(string sql, params object?[] values)
    {
        var result = Request("execute", sql, values);
        return result.ValueKind == JsonValueKind.Number ? result.GetInt32() : 0;
    }

    public object? Scalar(string sql, params object?[] values) => ConvertElement(Request("scalar", sql, values));

    public List<Dictionary<string, object?>> Query(string sql, params object?[] values)
    {
        var element = Request("query", sql, values);
        var rows = new List<Dictionary<string, object?>>();
        foreach (var row in element.EnumerateArray())
        {
            var valuesByName = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in row.EnumerateObject()) valuesByName[property.Name] = ConvertElement(property.Value);
            rows.Add(valuesByName);
        }
        return rows;
    }

    public long LastInsertRowId => Convert.ToInt64(ConvertElement(Request("last_insert_rowid", "", [])) ?? 0);

    private JsonElement Request(string action, string sql, object?[] values)
    {
        lock (_gate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SqliteConnectionLite));
            var payload = JsonSerializer.Serialize(new { action, sql, values });
            _process.StandardInput.WriteLine(payload);
            _process.StandardInput.Flush();
            var responseLine = _process.StandardOutput.ReadLine();
            if (responseLine is null)
                throw new InvalidOperationException($"A ponte SQLite foi encerrada. {_process.StandardError.ReadToEnd()}");
            using var response = JsonDocument.Parse(responseLine);
            if (!response.RootElement.GetProperty("ok").GetBoolean())
                throw new InvalidOperationException(response.RootElement.GetProperty("error").GetString() ?? "Erro SQLite.");
            return response.RootElement.GetProperty("result").Clone();
        }
    }

    private static object? ConvertElement(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => value.ToString()
    };

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            try
            {
                _process.StandardInput.WriteLine("{\"action\":\"close\",\"sql\":\"\",\"values\":[]}");
                _process.StandardInput.Flush();
                _process.WaitForExit(2000);
                if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            }
            finally
            {
                _process.Dispose();
                _disposed = true;
            }
        }
    }
}
