using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramiteDGP.Data;
using TramiteDGP.Models;

namespace TramiteDGP.Controllers;

public class CuentaController : Controller
{
    private readonly AppDbContext _db;
    public CuentaController(AppDbContext db) => _db = db;

    [AllowAnonymous]
    public IActionResult Ingresar(string? returnUrl) => View(model: returnUrl);

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Ingresar(string usuario, string clave, string? returnUrl)
    {
        var u = await _db.Usuarios.Include(x => x.Area)
            .FirstOrDefaultAsync(x => x.NombreUsuario == (usuario ?? "").Trim().ToLower() && x.Activo);

        if (u == null || u.Area == null || !u.Area.Activa ||
            new PasswordHasher<Usuario>().VerifyHashedPassword(u, u.PasswordHash, clave ?? "") == PasswordVerificationResult.Failed)
        {
            ViewBag.Error = "Usuario o contraseña incorrectos.";
            return View(model: returnUrl);
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new(ClaimTypes.Name, u.NombreCompleto),
            new(ClaimTypes.Role, u.Rol.ToString()),
            new("AreaId", u.AreaId.ToString()),
            new("AreaSigla", u.Area.Sigla),
        };
        if (u.EspecialistaId.HasValue) claims.Add(new("EspecialistaId", u.EspecialistaId.Value.ToString()));

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));

        return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl!) : RedirectToAction("Index", "Home");
    }

    public async Task<IActionResult> Salir()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Ingresar));
    }

    [AllowAnonymous]
    public IActionResult SinPermiso() => View();
}
