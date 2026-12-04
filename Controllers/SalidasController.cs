using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TramiteDGP.Data;
using TramiteDGP.Models;
using TramiteDGP.Services;

namespace TramiteDGP.Controllers;

/// <summary>Libro de SALIDA: registrar documentos remitidos (numeración) para oficios, memorandos, informes, etc.</summary>
public class SalidasController : Controller
{
    private readonly AppDbContext _db;
    public SalidasController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(int? tipoDocumentoId, string? buscar, int? especialistaId, int? anio, int pagina = 1)
    {
        var areaId = User.AreaId();
        anio ??= DateTime.Today.Year;
        var q = _db.DocumentosSalida.Include(s => s.TipoDocumento).Include(s => s.Especialista).Include(s => s.DocumentoEntrada)
            .Where(s => s.AreaId == areaId && s.Anio == anio);

        if (User.IsInRole("Especialista")) { var e = User.EspecialistaId(); q = q.Where(s => s.EspecialistaId == e); }
        if (tipoDocumentoId.HasValue) q = q.Where(s => s.TipoDocumentoId == tipoDocumentoId);
        if (especialistaId.HasValue) q = q.Where(s => s.EspecialistaId == especialistaId);
        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var b = buscar.Trim();
            var esNumero = int.TryParse(b, out var n);
            q = q.Where(s => (esNumero && s.Numero == n) || s.Asunto.Contains(b) || s.Destinatario.Contains(b) ||
                             (s.NumeracionGerencia != null && s.NumeracionGerencia.Contains(b)) ||
                             (s.Referencia != null && s.Referencia.Contains(b)));
        }

        const int porPagina = 50;
        ViewBag.Total = await q.CountAsync();
        ViewBag.Pagina = pagina;
        ViewBag.Paginas = Math.Max(1, (int)Math.Ceiling((int)ViewBag.Total / (double)porPagina));
        ViewBag.Anio = anio;
        ViewBag.Sigla = User.AreaSigla();
        await CargarListas(tipoDocumentoId, especialistaId);

        return View(await q.OrderByDescending(s => s.Fecha).ThenByDescending(s => s.Numero)
            .Skip((pagina - 1) * porPagina).Take(porPagina).ToListAsync());
    }

    [Authorize(Policy = "Gestion")]
    public async Task<IActionResult> Crear(int? tipoDocumentoId, int? entradaId)
    {
        var s = new DocumentoSalida { Fecha = DateTime.Today, TipoDocumentoId = tipoDocumentoId ?? 0 };
        if (entradaId.HasValue)
        {
            var e = await _db.DocumentosEntrada.FirstOrDefaultAsync(d => d.Id == entradaId && d.AreaActualId == User.AreaId());
            if (e != null)
            {
                s.DocumentoEntradaId = e.Id;
                s.EspecialistaId = e.EspecialistaId;
                s.Destinatario = e.Remitente;
                // Como en el libro de oficios: en OBSERVACIÓN se anota el "REG. N°" del documento que se responde.
                s.Referencia = e.NumRegistroOtraOficina ?? e.NumExpediente ?? e.Documento;
                ViewBag.Entrada = e;
            }
        }
        await CargarListas(s.TipoDocumentoId == 0 ? null : s.TipoDocumentoId, s.EspecialistaId);
        return View(s);
    }

    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(DocumentoSalida s, bool marcarAtendido = true)
    {
        var tipo = await _db.TiposDocumento.FindAsync(s.TipoDocumentoId);
        if (tipo == null) ModelState.AddModelError(nameof(s.TipoDocumentoId), "Elija el tipo de documento.");

        DocumentoEntrada? entrada = null;
        if (s.DocumentoEntradaId.HasValue)
            entrada = await _db.DocumentosEntrada.FirstOrDefaultAsync(d => d.Id == s.DocumentoEntradaId && d.AreaActualId == User.AreaId());

        if (!ModelState.IsValid)
        {
            ViewBag.Entrada = entrada;
            await CargarListas(s.TipoDocumentoId, s.EspecialistaId);
            return View(s);
        }

        s.Id = 0;
        s.AreaId = User.AreaId();
        s.Anio = s.Fecha.Year;
        s.UsuarioRegistroId = User.Id();
        s.FechaRegistro = DateTime.Now;
        s.Asunto = s.Asunto.Trim().ToUpper();
        s.Destinatario = s.Destinatario.Trim().ToUpper();
        s.DocumentoEntradaId = entrada?.Id;
        _db.DocumentosSalida.Add(s);

        if (entrada != null && marcarAtendido &&
            entrada.Estado is EstadoTramite.Registrado or EstadoTramite.Asignado or EstadoTramite.Observado)
        {
            entrada.Estado = EstadoTramite.Atendido;
            entrada.FechaAtencion = DateTime.Now;
        }

        await Correlativos.GuardarSalidaAsync(_db, s);

        _db.MovimientosSalida.Add(new MovimientoSalida
        {
            DocumentoSalidaId = s.Id, UsuarioId = User.Id(), Accion = "Registrado",
            Detalle = tipo!.FirmaGerencia
                ? $"{tipo.Nombre}, control N° {s.Numero}. Pendiente de numeración de Gerencia."
                : $"{s.CodigoCompleto(User.AreaSigla())} para {s.Destinatario}."
        });
        if (entrada != null)
        {
            _db.MovimientosSalida.Add(new MovimientoSalida
            {
                DocumentoSalidaId = s.Id, UsuarioId = User.Id(), Accion = "Responde a documento recibido",
                Detalle = $"N° {entrada.Numero} de {entrada.Remitente}"
            });
            _db.Movimientos.Add(new Movimiento
            {
                DocumentoEntradaId = entrada.Id, UsuarioId = User.Id(), EstadoNuevo = entrada.Estado,
                Accion = "Respondido con documento", Detalle = $"{s.CodigoCompleto(User.AreaSigla())} {s.Fecha:dd/MM/yyyy}"
            });
        }
        await _db.SaveChangesAsync();

        return RedirectToAction(nameof(Numero), new { id = s.Id });
    }

    /// <summary>Pantalla grande que muestra el número asignado.</summary>
    public async Task<IActionResult> Numero(int id)
    {
        var s = await _db.DocumentosSalida.Include(x => x.TipoDocumento).Include(x => x.Especialista).Include(x => x.DocumentoEntrada)
            .FirstOrDefaultAsync(x => x.Id == id && x.AreaId == User.AreaId());
        if (s == null) return NotFound();
        ViewBag.Sigla = User.AreaSigla();
        return View(s);
    }

    [Authorize(Policy = "Gestion")]
    public async Task<IActionResult> Editar(int id)
    {
        var s = await _db.DocumentosSalida.Include(x => x.TipoDocumento)
            .FirstOrDefaultAsync(x => x.Id == id && x.AreaId == User.AreaId());
        if (s == null) return NotFound();
        ViewBag.Sigla = User.AreaSigla();
        await CargarListas(s.TipoDocumentoId, s.EspecialistaId);
        return View(s);
    }

    [Authorize(Policy = "Gestion"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, DocumentoSalida form)
    {
        var s = await _db.DocumentosSalida.Include(x => x.TipoDocumento)
            .FirstOrDefaultAsync(x => x.Id == id && x.AreaId == User.AreaId());
        if (s == null) return NotFound();
        if (!ModelState.IsValid)
        {
            form.Id = id; form.TipoDocumento = s.TipoDocumento; form.Numero = s.Numero; form.Anio = s.Anio;
            ViewBag.Sigla = User.AreaSigla();
            await CargarListas(s.TipoDocumentoId, form.EspecialistaId);
            return View(form);
        }
        // El tipo, número y año NO se cambian: así nunca se rompe el correlativo.
        var nuevaFecha = new DateTime(s.Anio, form.Fecha.Month, Math.Min(form.Fecha.Day, DateTime.DaysInMonth(s.Anio, form.Fecha.Month)));
        var nuevoDestinatario = form.Destinatario.Trim().ToUpper();
        var nuevoAsunto = form.Asunto.Trim().ToUpper();
        var nuevaReferencia = Limpiar(form.Referencia);
        var nuevaObservacion = Limpiar(form.Observacion);
        var nuevaNumeracion = Limpiar(form.NumeracionGerencia);

        // Cada cambio queda en el historial con su valor anterior.
        var cambios = new List<string>();
        void Comparar(string campo, string? antes, string? despues)
        {
            if ((antes ?? "") != (despues ?? "")) cambios.Add($"{campo}: «{antes ?? "vacío"}» → «{despues ?? "vacío"}»");
        }
        Comparar("Fecha", s.Fecha.ToString("dd/MM/yyyy"), nuevaFecha.ToString("dd/MM/yyyy"));
        Comparar("Destinatario", s.Destinatario, nuevoDestinatario);
        Comparar("Asunto", s.Asunto, nuevoAsunto);
        if (s.EspecialistaId != form.EspecialistaId)
        {
            var nombres = await _db.Especialistas.Where(e => e.Id == s.EspecialistaId || e.Id == form.EspecialistaId)
                .ToDictionaryAsync(e => e.Id, e => e.NombreCorto);
            Comparar("Especialista", s.EspecialistaId is int a ? nombres.GetValueOrDefault(a) : null,
                                     form.EspecialistaId is int d ? nombres.GetValueOrDefault(d) : null);
        }
        Comparar("Referencia", s.Referencia, nuevaReferencia);
        Comparar("Observación", s.Observacion, nuevaObservacion);
        if (cambios.Count > 0)
            Registrar(s, "Datos corregidos", string.Join("; ", cambios));

        if (s.FechaRecepcionGerencia != form.FechaRecepcionGerencia)
            Registrar(s, s.FechaRecepcionGerencia == null ? "Recibido por Gerencia" : "Fecha de recepción de Gerencia corregida",
                $"{(s.FechaRecepcionGerencia == null ? "" : $"«{s.FechaRecepcionGerencia:dd/MM/yyyy}» → ")}{form.FechaRecepcionGerencia?.ToString("dd/MM/yyyy") ?? "vacío"}");
        if ((s.NumeracionGerencia ?? "") != (nuevaNumeracion ?? ""))
            Registrar(s, s.NumeracionGerencia == null ? "Numerado por Gerencia" : "Numeración de Gerencia corregida",
                $"{(s.NumeracionGerencia == null ? "" : $"«{s.NumeracionGerencia}» → ")}{nuevaNumeracion ?? "vacío"}");

        s.Fecha = nuevaFecha;
        s.Destinatario = nuevoDestinatario;
        s.Asunto = nuevoAsunto;
        s.EspecialistaId = form.EspecialistaId;
        s.Referencia = nuevaReferencia;
        s.Observacion = nuevaObservacion;
        s.FechaRecepcionGerencia = form.FechaRecepcionGerencia;
        s.NumeracionGerencia = nuevaNumeracion;
        await _db.SaveChangesAsync();
        TempData["Exito"] = "Datos actualizados.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    /// <summary>Ficha del documento remitido con su historial completo (trazabilidad).</summary>
    public async Task<IActionResult> Detalle(int id)
    {
        var q = _db.DocumentosSalida.AsNoTracking()
            .Include(x => x.TipoDocumento).Include(x => x.Especialista).Include(x => x.DocumentoEntrada)
            .Include(x => x.Movimientos).ThenInclude(m => m.Usuario)
            .Where(x => x.AreaId == User.AreaId());
        if (User.IsInRole("Especialista")) { var e = User.EspecialistaId(); q = q.Where(x => x.EspecialistaId == e); }
        var s = await q.FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();

        // Los documentos registrados antes de existir el historial no tienen el movimiento "Registrado": se arma con sus datos.
        if (!s.Movimientos.Any(m => m.Accion == "Registrado"))
        {
            var autor = await _db.Usuarios.FindAsync(s.UsuarioRegistroId);
            s.Movimientos.Insert(0, new MovimientoSalida
            {
                Fecha = s.FechaRegistro, Usuario = autor, Accion = "Registrado",
                Detalle = s.TipoDocumento!.FirmaGerencia ? $"{s.TipoDocumento.Nombre}, control N° {s.Numero}." : s.CodigoCompleto(User.AreaSigla())
            });
        }
        ViewBag.Sigla = User.AreaSigla();
        return View(s);
    }

    private static string? Limpiar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private void Registrar(DocumentoSalida s, string accion, string? detalle) =>
        _db.MovimientosSalida.Add(new MovimientoSalida { DocumentoSalidaId = s.Id, UsuarioId = User.Id(), Accion = accion, Detalle = detalle });

    /// <summary>Para mostrar en pantalla qué número le tocará (se confirma al guardar).</summary>
    [Authorize(Policy = "Gestion")]
    public async Task<IActionResult> SiguienteNumero(int tipoDocumentoId, int? anio)
    {
        var tipo = await _db.TiposDocumento.FindAsync(tipoDocumentoId);
        if (tipo == null) return Json(null);
        var a = anio ?? DateTime.Today.Year;
        var n = await Correlativos.SiguienteSalidaAsync(_db, User.AreaId(), tipoDocumentoId, a);
        var texto = tipo.FirmaGerencia ? $"Control N° {n}" : $"{tipo.Prefijo} N° {n:D2}-{a}-{User.AreaSigla()}";
        return Json(new { numero = n, texto, gerencia = tipo.FirmaGerencia });
    }

    private async Task CargarListas(int? tipoId, int? especialistaId)
    {
        ViewBag.Tipos = await _db.TiposDocumento.Where(t => t.Activo).OrderBy(t => t.Orden).ToListAsync();
        ViewBag.TiposSelect = new SelectList((List<TipoDocumento>)ViewBag.Tipos, "Id", "Nombre", tipoId);
        ViewBag.Especialistas = new SelectList(await _db.Especialistas
            .Where(e => e.AreaId == User.AreaId() && (e.Activo || e.Id == especialistaId))
            .OrderBy(e => e.NombreCorto).ToListAsync(), "Id", "NombreCorto", especialistaId);
    }
}
