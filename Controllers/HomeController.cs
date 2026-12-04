using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramiteDGP.Data;
using TramiteDGP.Models;
using TramiteDGP.Services;

namespace TramiteDGP.Controllers;

public class HomeController : Controller
{
    private readonly AppDbContext _db;
    public HomeController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        var areaId = User.AreaId();
        var q = _db.DocumentosEntrada.Where(d => d.AreaActualId == areaId);
        var espId = User.EspecialistaId();
        if (User.IsInRole("Especialista")) q = q.Where(d => d.EspecialistaId == espId);

        var inicioMes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        ViewBag.SinAsignar = await q.CountAsync(d => d.Estado == EstadoTramite.Registrado);
        ViewBag.EnAtencion = await q.CountAsync(d => d.Estado == EstadoTramite.Asignado);
        ViewBag.Observados = await q.CountAsync(d => d.Estado == EstadoTramite.Observado);
        // Pendientes que ingresaron hace más de 7 días (RN-07: se cuenta desde la fecha de ingreso).
        ViewBag.Atrasados = await q.CountAsync(d =>
            (d.Estado == EstadoTramite.Registrado || d.Estado == EstadoTramite.Asignado || d.Estado == EstadoTramite.Observado) &&
            d.FechaIngreso < DateTime.Today.AddDays(-7));
        ViewBag.AtendidosMes = await q.CountAsync(d => d.Estado == EstadoTramite.Atendido && d.FechaAtencion >= inicioMes);
        ViewBag.EnFisico = await _db.DocumentosEntrada.CountAsync(d =>
            d.AreaRegistroId == areaId && d.EnvioFisico && d.Estado == EstadoTramite.Derivado);
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
