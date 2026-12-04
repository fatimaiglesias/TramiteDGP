using Microsoft.EntityFrameworkCore;
using TramiteDGP.Data;
using TramiteDGP.Models;

namespace TramiteDGP.Services;

/// <summary>
/// Entrega el siguiente número de cada libro. La base de datos tiene un índice único
/// (área + tipo + año + número), así que si dos personas guardan a la vez, una reintenta
/// con el número siguiente: nunca hay números repetidos.
/// </summary>
public static class Correlativos
{
    public static async Task<int> SiguienteEntradaAsync(AppDbContext db, int areaId, TipoRegistro tipo, int anio) =>
        (await db.DocumentosEntrada
            .Where(d => d.AreaRegistroId == areaId && d.TipoRegistro == tipo && d.Anio == anio)
            .MaxAsync(d => (int?)d.Numero) ?? 0) + 1;

    public static async Task<int> SiguienteSalidaAsync(AppDbContext db, int areaId, int tipoDocumentoId, int anio) =>
        (await db.DocumentosSalida
            .Where(d => d.AreaId == areaId && d.TipoDocumentoId == tipoDocumentoId && d.Anio == anio)
            .MaxAsync(d => (int?)d.Numero) ?? 0) + 1;

    public static async Task GuardarEntradaAsync(AppDbContext db, DocumentoEntrada doc)
    {
        for (var intento = 0; ; intento++)
        {
            doc.Numero = await SiguienteEntradaAsync(db, doc.AreaRegistroId, doc.TipoRegistro, doc.Anio);
            try { await db.SaveChangesAsync(); return; }
            catch (DbUpdateException) when (intento < 5) { }
        }
    }

    public static async Task GuardarSalidaAsync(AppDbContext db, DocumentoSalida doc)
    {
        for (var intento = 0; ; intento++)
        {
            doc.Numero = await SiguienteSalidaAsync(db, doc.AreaId, doc.TipoDocumentoId, doc.Anio);
            try { await db.SaveChangesAsync(); return; }
            catch (DbUpdateException) when (intento < 5) { }
        }
    }
}
