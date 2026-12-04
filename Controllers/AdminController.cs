using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TramiteDGP.Data;
using TramiteDGP.Models;
using TramiteDGP.Services;

namespace TramiteDGP.Controllers;

/// <summary>Áreas (activar/desactivar), especialistas y usuarios.</summary>
[Authorize(Policy = "Admin")]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    public AdminController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        ViewBag.Areas = await _db.Areas.OrderByDescending(a => a.Activa).ThenBy(a => a.Nombre).ToListAsync();
        ViewBag.ListaEspecialistas = await _db.Especialistas.Where(e => e.AreaId == User.AreaId()).OrderBy(e => e.NombreCorto).ToListAsync();
        ViewBag.Usuarios = await _db.Usuarios.Include(u => u.Area).Include(u => u.Especialista)
            .Where(u => User.IsInRole("Administrador") || u.AreaId == User.AreaId())
            .OrderBy(u => u.Area!.Sigla).ThenBy(u => u.NombreUsuario).ToListAsync();
        ViewBag.AreasSelect = new SelectList(await _db.Areas.OrderBy(a => a.Sigla).ToListAsync(), "Id", "Sigla", User.AreaId());
        ViewBag.EspecialistasSelect = new SelectList(await _db.Especialistas.Where(e => e.Activo).OrderBy(e => e.NombreCorto).ToListAsync(), "Id", "NombreCorto");
        return View();
    }

    // ---------- ÁREAS ----------
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrador")]
    public async Task<IActionResult> CambiarArea(int id)
    {
        var a = await _db.Areas.FindAsync(id);
        if (a == null) return NotFound();
        if (a.Id == User.AreaId() && a.Activa) { TempData["Error"] = "No puede desactivar su propia área."; return RedirectToAction(nameof(Index)); }
        a.Activa = !a.Activa;
        await _db.SaveChangesAsync();
        TempData["Exito"] = a.Activa
            ? $"{a.Sigla} ahora USA el sistema. Créele un usuario para que pueda ingresar."
            : $"{a.Sigla} ya no usa el sistema. Lo que se le envíe quedará como envío en físico.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrador")]
    public async Task<IActionResult> NuevaArea(string sigla, string nombre, string? sufijo)
    {
        if (string.IsNullOrWhiteSpace(sigla) || string.IsNullOrWhiteSpace(nombre)) { TempData["Error"] = "Escriba la sigla y el nombre."; return RedirectToAction(nameof(Index)); }
        sigla = sigla.Trim().ToUpper();
        if (await _db.Areas.AnyAsync(a => a.Sigla == sigla)) { TempData["Error"] = "Ya existe un área con esa sigla."; return RedirectToAction(nameof(Index)); }
        _db.Areas.Add(new Area { Sigla = sigla, Nombre = nombre.Trim(), SufijoNumeracion = sufijo?.Trim() });
        await _db.SaveChangesAsync();
        TempData["Exito"] = $"Área {sigla} agregada (inactiva).";
        return RedirectToAction(nameof(Index));
    }

    // ---------- ESPECIALISTAS ----------
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> NuevoEspecialista(string nombreCorto, string? nombreCompleto)
    {
        if (string.IsNullOrWhiteSpace(nombreCorto)) { TempData["Error"] = "Escriba el nombre corto."; return RedirectToAction(nameof(Index)); }
        _db.Especialistas.Add(new Especialista { NombreCorto = nombreCorto.Trim().ToUpper(), NombreCompleto = nombreCompleto?.Trim().ToUpper(), AreaId = User.AreaId() });
        await _db.SaveChangesAsync();
        TempData["Exito"] = "Especialista agregado.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarEspecialista(int id)
    {
        var e = await _db.Especialistas.FirstOrDefaultAsync(x => x.Id == id && x.AreaId == User.AreaId());
        if (e == null) return NotFound();
        e.Activo = !e.Activo;
        await _db.SaveChangesAsync();
        TempData["Exito"] = $"{e.NombreCorto}: {(e.Activo ? "activo" : "ya no aparece en las listas")}.";
        return RedirectToAction(nameof(Index));
    }

    // ---------- USUARIOS ----------
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> NuevoUsuario(string usuario, string nombre, Rol rol, int areaId, int? especialistaId, string clave)
    {
        usuario = (usuario ?? "").Trim().ToLower();
        if (usuario == "" || string.IsNullOrWhiteSpace(nombre) || string.IsNullOrWhiteSpace(clave) || clave.Length < 6)
        { TempData["Error"] = "Complete usuario, nombre y una contraseña de al menos 6 caracteres."; return RedirectToAction(nameof(Index)); }
        if (await _db.Usuarios.AnyAsync(u => u.NombreUsuario == usuario))
        { TempData["Error"] = "Ese nombre de usuario ya existe."; return RedirectToAction(nameof(Index)); }
        if (!User.IsInRole("Administrador")) areaId = User.AreaId();
        if (rol == Rol.Administrador && !User.IsInRole("Administrador")) rol = Rol.Secretaria;
        if (rol == Rol.Especialista && especialistaId == null)
        { TempData["Error"] = "Para un usuario especialista, elija a qué especialista corresponde."; return RedirectToAction(nameof(Index)); }

        var u = new Usuario { NombreUsuario = usuario, NombreCompleto = nombre.Trim(), Rol = rol, AreaId = areaId,
            EspecialistaId = rol == Rol.Especialista ? especialistaId : null };
        u.PasswordHash = new PasswordHasher<Usuario>().HashPassword(u, clave);
        _db.Usuarios.Add(u);
        await _db.SaveChangesAsync();
        TempData["Exito"] = $"Usuario '{usuario}' creado.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarClave(int id, string clave)
    {
        var u = await UsuarioPermitido(id);
        if (u == null) return NotFound();
        if (string.IsNullOrWhiteSpace(clave) || clave.Length < 6) { TempData["Error"] = "La contraseña debe tener al menos 6 caracteres."; return RedirectToAction(nameof(Index)); }
        u.PasswordHash = new PasswordHasher<Usuario>().HashPassword(u, clave);
        await _db.SaveChangesAsync();
        TempData["Exito"] = $"Contraseña de '{u.NombreUsuario}' cambiada.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarUsuario(int id)
    {
        var u = await UsuarioPermitido(id);
        if (u == null) return NotFound();
        if (u.Id == User.Id()) { TempData["Error"] = "No puede desactivarse a sí mismo."; return RedirectToAction(nameof(Index)); }
        u.Activo = !u.Activo;
        await _db.SaveChangesAsync();
        TempData["Exito"] = $"Usuario '{u.NombreUsuario}' {(u.Activo ? "activado" : "desactivado")}.";
        return RedirectToAction(nameof(Index));
    }

    private Task<Usuario?> UsuarioPermitido(int id) =>
        _db.Usuarios.FirstOrDefaultAsync(u => u.Id == id && (User.IsInRole("Administrador") || u.AreaId == User.AreaId()));
}
