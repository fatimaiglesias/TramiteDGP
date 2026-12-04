using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TramiteDGP.Data;
using TramiteDGP.Models;
using TramiteDGP.Services;

namespace TramiteDGP.Controllers;

/// <summary>Libro de ENTRADA: registrar, asignar, observar, derivar, archivar.</summary>
public class EntradasController : Controller
{
    private readonly AppDbContext _db;
    public EntradasController(AppDbContext db) => _db = db;

    private static readonly EstadoTramite[] EstadosPendientes =
        { EstadoTramite.Registrado, EstadoTramite.Asignado, EstadoTramite.Observado };

    // ---------- LISTADO / BÚSQUEDA ----------
    public async Task<IActionResult> Index(string? buscar, TipoRegistro? tipo, EstadoTramite? estado,
        int? especialistaId, DateTime? desde, DateTime? hasta, int pagina = 1)
    {
        var q = ConsultaBase();

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var b = buscar.Trim();
            q = q.Where(d => d.Remitente.Contains(b) || d.Asunto.Contains(b) || (d.Documento != null && d.Documento.Contains(b)) ||
                             (d.NumExpediente != null && d.NumExpediente.Contains(b)) ||
                             (d.NumRegistroOtraOficina != null && d.NumRegistroOtraOficina.Contains(b)));
        }
        if (tipo.HasValue) q = q.Where(d => d.TipoRegistro == tipo);
        if (estado.HasValue) q = q.Where(d => d.Estado == estado);
        if (especialistaId.HasValue) q = q.Where(d => d.EspecialistaId == especialistaId);
        if (desde.HasValue) q = q.Where(d => d.FechaIngreso >= desde.Value.Date);
        if (hasta.HasValue) q = q.Where(d => d.FechaIngreso < hasta.Value.Date.AddDays(1));

        const int porPagina = 50;
        ViewBag.Total = await q.CountAsync();
        ViewBag.Pagina = pagina;
        ViewBag.Paginas = Math.Max(1, (int)Math.Ceiling((int)ViewBag.Total / (double)porPagina));
        await CargarListas(especialistaId);

        var lista = await q.OrderByDescending(d => d.FechaIngreso).ThenByDescending(d => d.Id)
            .Skip((pagina - 1) * porPagina).Take(porPagina).ToListAsync();
        return View(lista);
    }

    // ---------- PENDIENTES ----------
    public async Task<IActionResult> Pendientes(int? especialistaId, EstadoTramite? estado)
    {
        var areaId = User.AreaId();
        var q = ConsultaBase().Where(d => d.AreaActualId == areaId && EstadosPendientes.Contains(d.Estado));
        if (especialistaId.HasValue) q = q.Where(d => d.EspecialistaId == especialistaId);
        if (estado.HasValue) q = q.Where(d => d.Estado == estado);

        var lista = await q.OrderBy(d => d.FechaIngreso).ThenBy(d => d.Id).ToListAsync();
        await CargarListas(especialistaId);

        ViewBag.EnFisico = await _db.DocumentosEntrada.Include(d => d.AreaActual)
            .Where(d => d.AreaRegistroId == areaId && d.EnvioFisico && d.Estado == EstadoTramite.Derivado)
            .OrderBy(d => d.FechaIngreso).ToListAsync();

        // Documentos que otras áreas (que usan el sistema) enviaron a esta área y falta recibir.
        ViewBag.PorRecibir = await _db.DocumentosEntrada.Include(d => d.AreaRegistro)
            .Where(d => d.AreaActualId == areaId && d.AreaRegistroId != areaId && d.Estado == EstadoTramite.Derivado)
            .OrderBy(d => d.FechaIngreso).ToListAsync();
        return View(lista);
    }

    // ---------- DETALLE ----------
    public async Task<IActionResult> Detalle(int id)
    {
        var doc = await ConsultaBase()
            .Include(d => d.AreaRegistro)
            .Include(d => d.Movimientos).ThenInclude(m => m.Usuario)
            .Include(d => d.Movimientos).ThenInclude(m => m.AreaDestino)
            .Include(d => d.Respuestas).ThenInclude(r => r.TipoDocumento)
            .Include(d => d.Respuestas).ThenInclude(r => r.Area)
            .FirstOrDefaultAsync(d => d.Id == id);
        if (doc == null) return NotFound();

        await CargarListas(doc.EspecialistaId);
        ViewBag.AreasDerivar = new SelectList(await _db.Areas.Where(a => a.Id != User.AreaId()).OrderBy(a => a.Nombre)
            .Select(a => new { a.Id, Texto = a.Sigla + " - " + a.Nombre + (a.Activa ? "" : "  (en físico)") }).ToListAsync(), "Id", "Texto");
        return View(doc);
    }

    // ---------- REGISTRAR ----------
    [Authorize(Policy = "Gestion")]
    public async Task<IActionResult> Crear(TipoRegistro tipo = TipoRegistro.Externo)
    {
        await CargarListas(null);
        ViewBag.Siguiente = await Correlativos.SiguienteEntradaAsync(_db, User.AreaId(), tipo, DateTime.Today.Year);
        return View(new DocumentoEntrada { TipoRegistro = tipo, FechaIngreso = DateTime.Today });
    }

    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(DocumentoEntrada doc, bool otro = false)
    {
        if (!ModelState.IsValid)
        {
            await CargarListas(doc.EspecialistaId);
            ViewBag.Siguiente = await Correlativos.SiguienteEntradaAsync(_db, User.AreaId(), doc.TipoRegistro, doc.FechaIngreso.Year);
            return View(doc);
        }

        doc.Id = 0;
        doc.AreaRegistroId = doc.AreaActualId = User.AreaId();
        doc.Anio = doc.FechaIngreso.Year;
        doc.UsuarioRegistroId = User.Id();
        doc.FechaRegistro = DateTime.Now;
        doc.Remitente = doc.Remitente.Trim().ToUpper();
        doc.Asunto = doc.Asunto.Trim().ToUpper();
        doc.Documento = doc.Documento?.Trim().ToUpper();
        doc.Estado = doc.EspecialistaId.HasValue ? EstadoTramite.Asignado : EstadoTramite.Registrado;
        if (doc.EspecialistaId.HasValue) doc.FechaAsignacion = DateTime.Now;

        doc.Movimientos.Add(new Movimiento { UsuarioId = User.Id(), Accion = "Registrado", EstadoNuevo = EstadoTramite.Registrado,
            Detalle = $"Ingresó como registro {doc.TipoRegistro.Nombre().ToLower()}." });
        if (doc.EspecialistaId.HasValue)
        {
            var esp = await _db.Especialistas.FindAsync(doc.EspecialistaId);
            doc.Movimientos.Add(new Movimiento { UsuarioId = User.Id(), Accion = "Asignado a especialista",
                EstadoNuevo = EstadoTramite.Asignado, Detalle = esp?.NombreCorto });
        }

        _db.DocumentosEntrada.Add(doc);
        await Correlativos.GuardarEntradaAsync(_db, doc);

        TempData["Exito"] = $"Documento registrado con el N° {doc.Numero} ({doc.Codigo}).";
        return otro ? RedirectToAction(nameof(Crear), new { tipo = doc.TipoRegistro }) : RedirectToAction(nameof(Detalle), new { id = doc.Id });
    }

    // ---------- EDITAR (corregir datos mal escritos) ----------
    [Authorize(Policy = "Gestion")]
    public async Task<IActionResult> Editar(int id)
    {
        var doc = await _db.DocumentosEntrada.FirstOrDefaultAsync(d => d.Id == id && d.AreaRegistroId == User.AreaId());
        if (doc == null) return NotFound();
        await CargarListas(doc.EspecialistaId);
        return View(doc);
    }

    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, DocumentoEntrada form)
    {
        var doc = await _db.DocumentosEntrada.FirstOrDefaultAsync(d => d.Id == id && d.AreaRegistroId == User.AreaId());
        if (doc == null) return NotFound();
        if (!ModelState.IsValid) { await CargarListas(form.EspecialistaId); form.Id = id; return View(form); }

        doc.FechaIngreso = form.FechaIngreso;
        doc.NumRegistroOtraOficina = form.NumRegistroOtraOficina;
        doc.NumExpediente = form.NumExpediente;
        doc.Documento = form.Documento?.Trim().ToUpper();
        doc.Remitente = form.Remitente.Trim().ToUpper();
        doc.Asunto = form.Asunto.Trim().ToUpper();
        doc.Concepto = form.Concepto;
        doc.Folios = form.Folios;
        doc.Movimientos.Add(new Movimiento { UsuarioId = User.Id(), Accion = "Datos corregidos", EstadoNuevo = doc.Estado });
        await _db.SaveChangesAsync();
        TempData["Exito"] = "Datos actualizados.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    // ---------- ACCIONES SOBRE EL TRÁMITE ----------
    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Asignar(int id, int especialistaId)
    {
        var doc = await DocDelArea(id);
        var esp = await _db.Especialistas.FirstOrDefaultAsync(e => e.Id == especialistaId && e.AreaId == User.AreaId());
        if (doc == null || esp == null) return NotFound();

        var reasignado = doc.EspecialistaId.HasValue;
        doc.EspecialistaId = esp.Id;
        doc.FechaAsignacion = DateTime.Now;
        doc.Estado = EstadoTramite.Asignado;
        Registrar(doc, reasignado ? "Reasignado a especialista" : "Asignado a especialista", esp.NombreCorto);
        await _db.SaveChangesAsync();
        TempData["Exito"] = $"Documento entregado a {esp.NombreCorto}.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Observar(int id, string motivo)
    {
        var doc = await DocDelArea(id);
        if (doc == null) return NotFound();
        doc.Estado = EstadoTramite.Observado;
        doc.Observacion = motivo;
        Registrar(doc, "Observado", motivo);
        await _db.SaveChangesAsync();
        TempData["Exito"] = "Documento marcado como OBSERVADO.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Subsanar(int id, string? detalle)
    {
        var doc = await DocDelArea(id);
        if (doc == null || doc.Estado != EstadoTramite.Observado) return NotFound();
        doc.Estado = doc.EspecialistaId.HasValue ? EstadoTramite.Asignado : EstadoTramite.Registrado;
        Registrar(doc, "Subsanado", detalle);
        await _db.SaveChangesAsync();
        TempData["Exito"] = "Observación levantada. El documento vuelve a estar en atención.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    /// <summary>
    /// Deriva a otra área. Si el área usa el sistema (Activa) le llega a su bandeja.
    /// Si no lo usa, queda como "envío físico" y la DGP lo sigue controlando.
    /// </summary>
    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Derivar(int id, int areaId, string? detalle)
    {
        var doc = await DocDelArea(id);
        var area = await _db.Areas.FindAsync(areaId);
        if (doc == null || area == null || area.Id == User.AreaId()) return NotFound();

        doc.Estado = EstadoTramite.Derivado;
        doc.AreaActualId = area.Id;
        doc.EnvioFisico = !area.Activa;
        var texto = area.Activa ? $"Enviado por el sistema a {area.Sigla}." : $"Enviado EN FÍSICO a {area.Sigla} (el área no usa el sistema).";
        Registrar(doc, "Derivado a otra área", string.IsNullOrWhiteSpace(detalle) ? texto : $"{texto} {detalle}", area.Id);
        await _db.SaveChangesAsync();
        TempData["Exito"] = texto;
        return RedirectToAction(nameof(Detalle), new { id });
    }

    /// <summary>Recibir un documento que fue derivado (por el sistema o en físico) y volvió al área.</summary>
    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Recibir(int id, string? detalle)
    {
        var areaId = User.AreaId();
        var doc = await _db.DocumentosEntrada.FirstOrDefaultAsync(d => d.Id == id &&
            (d.AreaActualId == areaId || (d.EnvioFisico && d.AreaRegistroId == areaId)));
        if (doc == null || doc.Estado != EstadoTramite.Derivado) return NotFound();

        var deFisico = doc.EnvioFisico;
        doc.AreaActualId = areaId;
        doc.EnvioFisico = false;
        doc.Estado = EstadoTramite.Registrado;
        doc.EspecialistaId = null;
        doc.FechaAsignacion = null;
        Registrar(doc, deFisico ? "Retornó (en físico)" : "Recibido de otra área", detalle);
        await _db.SaveChangesAsync();
        TempData["Exito"] = "Documento recibido. Ahora asígnelo a un especialista.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Atender(int id, string? detalle)
    {
        var doc = await DocDelArea(id);
        if (doc == null) return NotFound();
        doc.Estado = EstadoTramite.Atendido;
        doc.FechaAtencion = DateTime.Now;
        Registrar(doc, "Atendido", detalle);
        await _db.SaveChangesAsync();
        TempData["Exito"] = "Documento marcado como ATENDIDO.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Archivar(int id, string motivo)
    {
        var doc = await DocDelArea(id);
        if (doc == null) return NotFound();
        doc.Estado = EstadoTramite.Archivado;
        doc.FechaAtencion = DateTime.Now;
        Registrar(doc, "Archivado", motivo);
        await _db.SaveChangesAsync();
        TempData["Exito"] = "Documento ARCHIVADO.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reabrir(int id)
    {
        var doc = await DocDelArea(id);
        if (doc == null) return NotFound();
        doc.Estado = doc.EspecialistaId.HasValue ? EstadoTramite.Asignado : EstadoTramite.Registrado;
        doc.FechaAtencion = null;
        Registrar(doc, "Reabierto", null);
        await _db.SaveChangesAsync();
        TempData["Exito"] = "Documento reabierto.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    // ---------- AYUDAS ----------

    /// <summary>Documentos que el usuario puede ver: los que están en su área, los que su área registró, y si es especialista solo los suyos.</summary>
    private IQueryable<DocumentoEntrada> ConsultaBase()
    {
        var areaId = User.AreaId();
        var q = _db.DocumentosEntrada.Include(d => d.Especialista).Include(d => d.AreaActual)
            .Where(d => d.AreaActualId == areaId || d.AreaRegistroId == areaId);
        if (User.IsInRole("Especialista"))
        {
            var espId = User.EspecialistaId();
            q = q.Where(d => d.EspecialistaId == espId);
        }
        return q;
    }

    private Task<DocumentoEntrada?> DocDelArea(int id) =>
        _db.DocumentosEntrada.FirstOrDefaultAsync(d => d.Id == id && d.AreaActualId == User.AreaId());

    private void Registrar(DocumentoEntrada doc, string accion, string? detalle, int? areaDestinoId = null) =>
        _db.Movimientos.Add(new Movimiento
        {
            DocumentoEntradaId = doc.Id, UsuarioId = User.Id(), Accion = accion,
            EstadoNuevo = doc.Estado, Detalle = detalle, AreaDestinoId = areaDestinoId
        });

    private async Task CargarListas(int? especialistaId)
    {
        ViewBag.Especialistas = new SelectList(await _db.Especialistas
            .Where(e => e.AreaId == User.AreaId() && (e.Activo || e.Id == especialistaId))
            .OrderBy(e => e.NombreCorto).ToListAsync(), "Id", "NombreCorto", especialistaId);
    }
}
