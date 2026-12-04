using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramiteDGP.Data;
using TramiteDGP.Models;
using TramiteDGP.Services;

namespace TramiteDGP.Controllers;

/// <summary>Descarga los libros en Excel con las mismas columnas que usa hoy la secretaria.</summary>
public class ExportarController : Controller
{
    private readonly AppDbContext _db;
    public ExportarController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Entradas(string? buscar, TipoRegistro? tipo, EstadoTramite? estado,
        int? especialistaId, DateTime? desde, DateTime? hasta)
    {
        var areaId = User.AreaId();
        var q = _db.DocumentosEntrada.Include(d => d.Especialista).Include(d => d.AreaActual)
            .Include(d => d.Respuestas).ThenInclude(r => r.TipoDocumento)
            .Where(d => d.AreaRegistroId == areaId || d.AreaActualId == areaId);
        if (User.IsInRole("Especialista")) { var e = User.EspecialistaId(); q = q.Where(d => d.EspecialistaId == e); }
        if (!string.IsNullOrWhiteSpace(buscar))
            q = q.Where(d => d.Remitente.Contains(buscar) || d.Asunto.Contains(buscar) || (d.Documento != null && d.Documento.Contains(buscar)) ||
                             (d.NumExpediente != null && d.NumExpediente.Contains(buscar)));
        if (tipo.HasValue) q = q.Where(d => d.TipoRegistro == tipo);
        if (estado.HasValue) q = q.Where(d => d.Estado == estado);
        if (especialistaId.HasValue) q = q.Where(d => d.EspecialistaId == especialistaId);
        if (desde.HasValue) q = q.Where(d => d.FechaIngreso >= desde.Value.Date);
        if (hasta.HasValue) q = q.Where(d => d.FechaIngreso < hasta.Value.Date.AddDays(1));

        var docs = await q.OrderBy(d => d.TipoRegistro).ThenBy(d => d.Anio).ThenBy(d => d.Numero).ToListAsync();

        using var wb = new XLWorkbook();
        foreach (var grupo in docs.GroupBy(d => d.TipoRegistro))
        {
            var ws = wb.Worksheets.Add(grupo.Key switch
            {
                TipoRegistro.Interno => "REGISTRO INTERNO",
                TipoRegistro.Externo => "REGISTRO EXTERNO",
                _ => "RESOLUCIONES"
            });
            string[] cab = grupo.Key switch
            {
                TipoRegistro.Externo => new[] { "N°", "FECHA DE INGRESO", "N° DE REGISTRO DE OTRAS OFICINAS", "N° EXPEDIENTE", "N° DE OFICIO", "REMITENTE", "ASUNTO", "DESCARGO", "RESPUESTA", "ESTADO" },
                TipoRegistro.Interno => new[] { "N°", "FECHA", "REGISTRO", "OFICIOS", "REMITENTE", "ASUNTO", "DESCARGO", "RESPUESTA", "ESTADO" },
                _ => new[] { "N°", "FECHA DE INGRESO", "CONCEPTO", "ASUNTO", "ESP. RESPONSABLE", "FECHA DE SALIDA", "DERIVO", "ESTADO" }
            };
            Encabezado(ws, $"{ws.Name} - {User.AreaSigla()}", cab);

            var fila = 3;
            foreach (var d in grupo)
            {
                var descargo = d.Especialista != null ? $"{d.Especialista.NombreCorto} {d.FechaAsignacion:dd/MM/yyyy}" : "";
                var respuesta = string.Join("; ", d.Respuestas.Select(r => $"{r.Cita(User.AreaSigla())} {r.Fecha:dd/MM/yyyy}"));
                var estadoTxt = d.Estado.Nombre() + (d.EnvioFisico ? " (en físico)" : "");
                object?[] valores = grupo.Key switch
                {
                    TipoRegistro.Externo => new object?[] { d.Numero, d.FechaIngreso, d.NumRegistroOtraOficina, d.NumExpediente, d.Documento, d.Remitente, d.Asunto, descargo, respuesta, estadoTxt },
                    TipoRegistro.Interno => new object?[] { d.Numero, d.FechaIngreso, d.NumRegistroOtraOficina, d.Documento, d.Remitente, d.Asunto, descargo, respuesta, estadoTxt },
                    _ => new object?[] { d.Numero, d.FechaIngreso, d.Concepto, d.Asunto, d.Especialista?.NombreCorto, d.FechaAtencion, d.Estado == EstadoTramite.Derivado ? d.AreaActual?.Sigla : "", estadoTxt }
                };
                Fila(ws, fila++, valores);
            }
            Terminar(ws, cab.Length);
        }
        if (!wb.Worksheets.Any()) Encabezado(wb.Worksheets.Add("SIN DATOS"), "No hay documentos con esos filtros", new[] { "" });

        return Archivo(wb, $"Registro_Entrada_{User.AreaSigla()}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    public async Task<IActionResult> Salidas(int? tipoDocumentoId, string? buscar, int? especialistaId, int? anio)
    {
        var areaId = User.AreaId();
        anio ??= DateTime.Today.Year;
        var q = _db.DocumentosSalida.Include(s => s.TipoDocumento).Include(s => s.Especialista).Include(s => s.DocumentoEntrada)
            .Where(s => s.AreaId == areaId && s.Anio == anio);
        if (User.IsInRole("Especialista")) { var e = User.EspecialistaId(); q = q.Where(s => s.EspecialistaId == e); }
        if (tipoDocumentoId.HasValue) q = q.Where(s => s.TipoDocumentoId == tipoDocumentoId);
        if (especialistaId.HasValue) q = q.Where(s => s.EspecialistaId == especialistaId);
        if (!string.IsNullOrWhiteSpace(buscar)) q = q.Where(s => s.Asunto.Contains(buscar) || s.Destinatario.Contains(buscar));

        var docs = await q.ToListAsync();
        using var wb = new XLWorkbook();
        // Una hoja por tipo de documento, con las mismas columnas y el mismo orden que el libro "NUMERACION DE OFICIOS".
        foreach (var grupo in docs.GroupBy(s => s.TipoDocumento!).OrderBy(g => g.Key.Orden))
        {
            var nombreHoja = grupo.Key.Nombre.ToUpper().Replace("PARA FIRMA DE GERENCIA", "GREL");
            var ws = wb.Worksheets.Add(nombreHoja.Length > 31 ? nombreHoja[..31] : nombreHoja);
            var gerencia = grupo.Key.FirmaGerencia;
            var cab = gerencia
                ? new[] { "N°", "FECHA", "DESTINATARIO", "ASUNTO", "ESPECIALISTA", "RECEPCIÓN", "NUMERACIÓN" }
                : new[] { "N° Ord.", "FECHA", "ASUNTO", "DESTINATARIO", "ESPECIALISTA", "OBSERVACIÓN" };
            Encabezado(ws, $"{grupo.Key.Nombre.ToUpper()} - {User.AreaSigla()} {anio}", cab);

            var fila = 3;
            foreach (var s in grupo.OrderBy(s => s.Numero))
            {
                // En el Excel, OBSERVACIÓN lleva el "REG. N°" del documento que se responde.
                var observacion = string.Join(" ", new[] { s.Referencia, s.Observacion }.Where(x => !string.IsNullOrWhiteSpace(x)));
                Fila(ws, fila++, gerencia
                    ? new object?[] { s.Numero, s.Fecha, s.Destinatario, s.Asunto, s.Especialista?.NombreCorto, s.FechaRecepcionGerencia, s.NumeracionGerencia }
                    : new object?[] { s.Numero, s.Fecha, s.Asunto, s.Destinatario, s.Especialista?.NombreCorto, observacion });
            }
            Terminar(ws, cab.Length);
        }
        if (!wb.Worksheets.Any()) Encabezado(wb.Worksheets.Add("SIN DATOS"), "No hay documentos con esos filtros", new[] { "" });

        return Archivo(wb, $"Numeracion_{User.AreaSigla()}_{anio}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    // ---------- formato ----------
    private static void Encabezado(IXLWorksheet ws, string titulo, string[] cab)
    {
        ws.Cell(1, 1).Value = titulo;
        ws.Range(1, 1, 1, Math.Max(1, cab.Length)).Merge().Style.Font.SetBold().Font.SetFontSize(14)
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        for (var i = 0; i < cab.Length; i++) ws.Cell(2, i + 1).Value = cab[i];
        ws.Range(2, 1, 2, Math.Max(1, cab.Length)).Style.Font.SetBold().Font.SetFontColor(XLColor.White)
            .Fill.SetBackgroundColor(XLColor.FromHtml("#1f4e79")).Alignment.SetWrapText();
    }

    private static void Fila(IXLWorksheet ws, int fila, object?[] valores)
    {
        for (var i = 0; i < valores.Length; i++)
        {
            var c = ws.Cell(fila, i + 1);
            switch (valores[i])
            {
                case null: break;
                case DateTime f: c.Value = f; c.Style.DateFormat.Format = "dd/MM/yyyy"; break;
                case int n: c.Value = n; break;
                default: c.Value = valores[i]!.ToString(); break;
            }
        }
    }

    private static void Terminar(IXLWorksheet ws, int columnas)
    {
        var ultima = Math.Max(2, ws.LastRowUsed()?.RowNumber() ?? 2);
        var rango = ws.Range(2, 1, ultima, columnas);
        rango.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin);
        ws.Columns(1, columnas).AdjustToContents(2, ultima, 10, 60);
        ws.Range(3, 1, ultima, columnas).Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
        ws.SheetView.FreezeRows(2);
    }

    private FileContentResult Archivo(XLWorkbook wb, string nombre)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", nombre);
    }
}
