using CopomMulher.Web.Models;
using CopomMulher.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace CopomMulher.Web.Controllers;

[Authorize(Roles = "Admin,Administrador,Supervisor,Operador,Consulta,Auditoria")]
public sealed class HomeController(OccurrenceService occurrences, ReportingService reports) : Controller
{
    public IActionResult Index(DateTime? dataInicial, DateTime? dataFinal, string? equipe) =>
        View(occurrences.GetDashboard(dataInicial, dataFinal, equipe));

    public IActionResult Atendimentos(DateTime? dataInicial, DateTime? dataFinal, string? equipe,
        string? resultado, string? cidade, string? bpm, string? acionamento,
        string? formaViolencia, string? statusFormulario) =>
        View(occurrences.GetInterventionDashboard(dataInicial, dataFinal, equipe, resultado,
            cidade, bpm, acionamento, formaViolencia, statusFormulario));

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Administrador,Supervisor")]
    public IActionResult IniciarTurno(StartShiftInput input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Selecione a equipe que está iniciando o turno.";
            return RedirectToAction(nameof(Index));
        }
        try
        {
            reports.StartShift(input.Equipe, User.Identity?.Name ?? "desconhecido");
            TempData["Success"] = $"Turno da Equipe {input.Equipe} iniciado.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
