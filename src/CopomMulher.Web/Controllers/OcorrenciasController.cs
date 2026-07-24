using CopomMulher.Web.Models;
using CopomMulher.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CopomMulher.Web.Controllers;

[Authorize(Roles = "Admin,Administrador,Supervisor,Operador,Consulta,Auditoria")]
public sealed class OcorrenciasController(OccurrenceService occurrences) : Controller
{
    public IActionResult Index(string? search, string? status, int page = 1, int pageSize = 25) =>
        View(occurrences.GetPage(search, status, page, pageSize));

    [HttpGet]
    [Authorize(Roles = "Admin,Administrador,Supervisor,Operador")]
    public IActionResult Nova() => View("Editar", new OccurrenceEditViewModel());

    [HttpGet]
    [Authorize(Roles = "Admin,Administrador,Supervisor,Operador")]
    public IActionResult Editar(string id)
    {
        var model = occurrences.GetEdit(id);
        return model is null ? NotFound() : View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Administrador,Supervisor,Operador")]
    public IActionResult Salvar(OccurrenceEditViewModel model)
    {
        if (!ModelState.IsValid) return View("Editar", model);
        var id = occurrences.SaveOccurrence(model, User.Identity?.Name ?? "desconhecido");
        TempData["Success"] = string.IsNullOrWhiteSpace(model.Id) ? "Ocorrência cadastrada." : "Ocorrência atualizada.";
        return RedirectToAction(nameof(Index), new { highlight = id });
    }

    [HttpGet]
    [Authorize(Roles = "Admin,Administrador,Supervisor,Operador")]
    public IActionResult Resultado(string id, string codigo)
    {
        if (codigo is not ("REV" or "NREV")) return BadRequest("Resultado inválido.");
        var model = occurrences.GetResultForm(id, codigo);
        if (model is null) return NotFound();
        ViewBag.OccurrenceNumber = model.NumeroOcorrenciaCad;
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Administrador,Supervisor,Operador")]
    public IActionResult Resultado(DomesticViolenceFormViewModel model)
    {
        model.EnvolvimentosAgressor ??= [];
        if (!ModelState.IsValid)
        {
            ViewBag.OccurrenceNumber = model.NumeroOcorrenciaCad;
            return View(model);
        }
        occurrences.SaveResult(model, User.Identity?.Name ?? "desconhecido");
        TempData["Success"] = $"Ocorrência marcada como {model.ResultadoMonitoramento} e formulário salvo.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Administrador,Supervisor,Operador")]
    public IActionResult IniciarIntervencao(StartInterventionInput model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Selecione o resultado da intervenção: Revertida, Não Revertida ou Averiguado pelo COPOM Mulher.";
            return RedirectToAction(nameof(Index));
        }
        try
        {
            occurrences.StartIntervention(model, User.Identity?.Name ?? "desconhecido");
            return model.InterventionCode == "AVER_COPOM"
                ? RedirectToAction(nameof(Averiguado), new { id = model.OccurrenceId })
                : RedirectToAction(nameof(Resultado), new { id = model.OccurrenceId, codigo = model.InterventionCode });
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    [Authorize(Roles = "Admin,Administrador,Supervisor,Operador")]
    public IActionResult Averiguado(string id)
    {
        var model = occurrences.GetAveriguadoForm(id);
        return model is null ? NotFound() : View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Administrador,Supervisor,Operador")]
    public IActionResult Averiguado(AveriguadoInterventionViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        occurrences.SaveAveriguado(model, User.Identity?.Name ?? "desconhecido");
        TempData["Success"] = "Intervenção registrada como AVERIGUADO PELO COPOM MULHER.";
        return RedirectToAction(nameof(Index));
    }
}
