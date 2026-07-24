using CopomMulher.Web.Models;
using CopomMulher.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CopomMulher.Web.Controllers;

public sealed class ContaController(AuthService auth) : Controller
{
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Entrar(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Entrar(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = auth.Validate(model.UserName, model.Password);
        if (user is null)
        {
            ModelState.AddModelError("", "Usuário ou senha inválidos.");
            return View(model);
        }
        var claims = new[]
        {
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim("display_name", user.DisplayName),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim("must_change_password", user.MustChangePassword ? "1" : "0")
        };
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        if (user.MustChangePassword) return RedirectToAction(nameof(AlterarSenha));
        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl);
        return RedirectToAction("Index", "Home");
    }

    [Authorize]
    [HttpGet]
    public IActionResult AlterarSenha() => View(new ChangePasswordViewModel());

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AlterarSenha(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        if (!auth.ChangePassword(User.Identity?.Name ?? "", model.CurrentPassword, model.NewPassword))
        {
            ModelState.AddModelError(nameof(model.CurrentPassword), "A senha atual está incorreta.");
            return View(model);
        }
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["Success"] = "Senha alterada. Entre novamente com a nova senha.";
        return RedirectToAction(nameof(Entrar));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Sair()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Entrar));
    }

    [AllowAnonymous]
    public IActionResult AcessoNegado() => View();
}
