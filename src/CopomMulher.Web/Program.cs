using CopomMulher.Web.Infrastructure;
using CopomMulher.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var culture = CultureInfo.GetCultureInfo("pt-BR");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

builder.Services.AddControllersWithViews();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Conta/Entrar";
        options.AccessDeniedPath = "/Conta/AcessoNegado";
        options.Cookie.Name = "CopomMulher.Session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

var dataDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
var monitoringDatabasePath = Path.Combine(dataDirectory, "monitoramento-copom-mulher.db");
var attendanceDatabasePath = Path.Combine(dataDirectory, "atendimentos-copom-mulher.db");
var pythonExecutable = builder.Configuration["PythonExecutable"] ?? "python";
var bridgePath = Path.Combine(AppContext.BaseDirectory, "db_bridge.py");
builder.Services.AddSingleton(new MonitoringDatabase(monitoringDatabasePath, pythonExecutable, bridgePath));
builder.Services.AddSingleton(new AttendanceDatabase(attendanceDatabasePath, pythonExecutable, bridgePath));
builder.Services.AddSingleton<DatabaseInitializer>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<OccurrenceService>();
builder.Services.AddScoped<HistoryService>();
builder.Services.AddScoped<ReportingService>();
builder.Services.AddScoped<WorkbookImportService>();
builder.Services.AddScoped<MonitoringWorkbookImportService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    var mustChange = context.User.Identity?.IsAuthenticated == true &&
                     context.User.FindFirst("must_change_password")?.Value == "1";
    var allowedPath = context.Request.Path.StartsWithSegments("/Conta/AlterarSenha") ||
                      context.Request.Path.StartsWithSegments("/Conta/Sair") ||
                      context.Request.Path.StartsWithSegments("/Conta/Entrar") ||
                      context.Request.Path.StartsWithSegments("/css") ||
                      context.Request.Path.StartsWithSegments("/js") ||
                      context.Request.Path.StartsWithSegments("/images") ||
                      context.Request.Path.StartsWithSegments("/lib");
    if (mustChange && !allowedPath)
    {
        context.Response.Redirect("/Conta/AlterarSenha");
        return;
    }
    await next();
});
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().Initialize();
    var monitoringWorkbook = app.Configuration["MonitoringWorkbookPath"];
    var attendanceWorkbook = app.Configuration["AttendanceWorkbookPath"] ?? app.Configuration["SeedWorkbookPath"];

    if (!string.IsNullOrWhiteSpace(monitoringWorkbook) && File.Exists(monitoringWorkbook))
    {
        try
        {
            var result = scope.ServiceProvider.GetRequiredService<MonitoringWorkbookImportService>()
                .Import(monitoringWorkbook, "Carga automática do banco de monitoramento");
            app.Logger.LogInformation("Monitoramento: {Imported} importadas, {Skipped} ignoradas, {Errors} erros.",
                result.Imported, result.Skipped, result.Errors);
        }
        catch (Exception ex)
        {
            app.Logger.LogError(ex, "Não foi possível importar o banco de monitoramento.");
        }
    }

    if (!string.IsNullOrWhiteSpace(attendanceWorkbook) && File.Exists(attendanceWorkbook))
    {
        try
        {
            var result = scope.ServiceProvider.GetRequiredService<WorkbookImportService>()
                .Import(attendanceWorkbook, "Carga automática do banco de atendimentos");
            app.Logger.LogInformation("Atendimentos: {Imported} importados, {Skipped} ignorados, {Errors} erros.",
                result.Imported, result.Skipped, result.Errors);
        }
        catch (Exception ex)
        {
            app.Logger.LogError(ex, "Não foi possível importar o banco de atendimentos.");
        }
    }
}

if (args.Contains("--import-databases", StringComparer.OrdinalIgnoreCase)) return;

app.Run();

public partial class Program;
