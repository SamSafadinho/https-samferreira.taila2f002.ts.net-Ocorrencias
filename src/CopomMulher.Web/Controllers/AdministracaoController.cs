using CopomMulher.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CopomMulher.Web.Controllers;

[Authorize(Roles = "Admin,Administrador")]
public sealed class AdministracaoController(
    WorkbookImportService attendanceImporter,
    MonitoringWorkbookImportService monitoringImporter,
    IWebHostEnvironment environment) : Controller
{
    [HttpGet]
    public IActionResult Importar() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(30_000_000)]
    public async Task<IActionResult> Importar(IFormFile arquivo, string tipoBanco)
    {
        if (arquivo is null || arquivo.Length == 0)
        {
            ModelState.AddModelError("arquivo", "Selecione uma planilha .xlsx.");
            return View();
        }
        if (!string.Equals(Path.GetExtension(arquivo.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("arquivo", "O arquivo precisa estar no formato .xlsx.");
            return View();
        }
        var importDir = Path.Combine(environment.ContentRootPath, "App_Data", "imports");
        Directory.CreateDirectory(importDir);
        var tempPath = Path.Combine(importDir, $"{Guid.NewGuid():N}.xlsx");
        try
        {
            await using (var stream = System.IO.File.Create(tempPath)) await arquivo.CopyToAsync(stream);
            var result = string.Equals(tipoBanco, "monitoramento", StringComparison.OrdinalIgnoreCase)
                ? monitoringImporter.Import(tempPath, $"Envio manual por {User.Identity?.Name}")
                : attendanceImporter.Import(tempPath, $"Envio manual por {User.Identity?.Name}");
            ViewBag.Result = result;
            ViewBag.DatabaseType = tipoBanco;
            return View();
        }
        finally
        {
            if (System.IO.File.Exists(tempPath)) System.IO.File.Delete(tempPath);
        }
    }
}
