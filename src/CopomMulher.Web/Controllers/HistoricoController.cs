using CopomMulher.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CopomMulher.Web.Controllers;

[Authorize(Roles = "Admin,Administrador,Supervisor,Operador,Consulta,Auditoria")]
public sealed class HistoricoController(HistoryService history) : Controller
{
    public IActionResult Index(string? search, string? resultado, int page = 1, int pageSize = 50) =>
        View(history.Search(search, resultado, page, pageSize));
}
