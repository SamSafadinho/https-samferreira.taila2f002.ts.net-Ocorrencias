using CopomMulher.Web.Infrastructure;
using CopomMulher.Web.Models;

namespace CopomMulher.Web.Services;

public sealed class HistoryService(AttendanceDatabase database)
{
    public HistoryPageViewModel Search(string? search, string? resultado, int page, int pageSize)
    {
        search = search?.Trim() ?? "";
        resultado = resultado?.Trim().ToUpperInvariant() ?? "";
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 100);
        // Cada linha desta tabela já é um formulário de atendimento doméstico.
        // Registros legados podem não possuir resultado_monitoramento preenchido,
        // portanto a consulta geral deve incluí-los e aplicar o resultado apenas
        // quando o operador escolher explicitamente um dos filtros.
        var filters = new List<string> { "1=1" };
        var values = new List<object?>();
        if (resultado is "REVERTIDA" or "NÃO REVERTIDA")
        {
            filters.Add("f.resultado_monitoramento=?");
            values.Add(resultado);
        }
        if (search.Length > 0)
        {
            var fields = new[]
            {
                "f.nome_vitima", "f.telefone_vitima", "f.cpf_vitima", "f.nome_agressor",
                "f.numero_ocorrencia_cad", "f.historico_ocorrencia",
                "f.comandante_viatura", "f.responsavel_atendimento", "f.regiao_administrativa",
                "f.parentesco_agressor_vitima", "f.tipo_ameaca_agressao", "f.registro_bo"
            };
            filters.Add("(" + string.Join(" OR ", fields.Select(field => $"{field} LIKE ?")) + ")");
            var term = $"%{search}%";
            values.AddRange(Enumerable.Repeat<object?>(term, fields.Length));
        }
        var where = string.Join(" AND ", filters);
        using var db = database.Open();
        var total = Convert.ToInt32(db.Scalar($"SELECT COUNT(*) FROM domestic_violence_forms f WHERE {where};", values.ToArray()) ?? 0);
        var queryValues = values.Concat([(object?)pageSize, (page - 1) * pageSize]).ToArray();
        var rows = db.Query($"""
            SELECT f.*
            FROM domestic_violence_forms f
            WHERE {where}
            ORDER BY f.carimbo_data_hora DESC
            LIMIT ? OFFSET ?;
            """, queryValues);
        var items = rows.Select(row => new HistoryListItem(
            S(row,"occurrence_id"), S(row,"carimbo_data_hora"), S(row,"nome_vitima"),
            S(row,"telefone_vitima"), S(row,"data_hora_ocorrencia"), S(row,"nome_agressor"),
            S(row,"numero_ocorrencia_cad"),
            S(row,"historico_ocorrencia"), S(row,"comandante_viatura"), S(row,"desfecho"),
            S(row,"responsavel_atendimento"), S(row,"parentesco_agressor_vitima"),
            S(row,"regiao_administrativa"), S(row,"tipo_ameaca_agressao"), S(row,"registro_bo"),
            S(row,"resultado_monitoramento"))).ToList();
        return new HistoryPageViewModel(items, search, resultado, page, pageSize, total);
    }

    private static string S(IReadOnlyDictionary<string, object?> row, string key) => Convert.ToString(row.GetValueOrDefault(key)) ?? "";
    private static string FirstNonEmpty(string first, string second) => string.IsNullOrWhiteSpace(first) ? second : first;
}
