using CopomMulher.Web.Models;
using CopomMulher.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CopomMulher.Web.Controllers;

[Authorize(Roles = "Admin,Administrador,Supervisor")]
public sealed class RelatoriosController(ReportingService reports) : Controller
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Finalizar(FinalizeReportInput input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Selecione uma equipe para finalizar o relatório.";
            return RedirectToAction("Index", "Ocorrencias");
        }
        try
        {
            return View("Finalizado", reports.Finalize(input, User.Identity?.Name ?? "desconhecido"));
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction("Index", "Ocorrencias");
        }
    }
}
