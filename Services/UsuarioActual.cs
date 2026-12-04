using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Security.Claims;
using TramiteDGP.Models;

namespace TramiteDGP.Services;

/// <summary>Atajos para leer los datos del usuario que inició sesión.</summary>
public static class UsuarioActual
{
    public static int Id(this ClaimsPrincipal u) => int.Parse(u.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static int AreaId(this ClaimsPrincipal u) => int.Parse(u.FindFirstValue("AreaId")!);
    public static string AreaSigla(this ClaimsPrincipal u) => u.FindFirstValue("AreaSigla") ?? "";
    public static int? EspecialistaId(this ClaimsPrincipal u) =>
        int.TryParse(u.FindFirstValue("EspecialistaId"), out var id) ? id : null;
    public static bool PuedeGestionar(this ClaimsPrincipal u) =>
        u.IsInRole("Secretaria") || u.IsInRole("Director") || u.IsInRole("Administrador");
    public static bool EsAdmin(this ClaimsPrincipal u) => u.IsInRole("Administrador") || u.IsInRole("Director");
}

public static class Textos
{
    /// <summary>Devuelve el nombre amigable de un enum ([Display(Name=...)]).</summary>
    public static string Nombre(this Enum valor)
    {
        var campo = valor.GetType().GetField(valor.ToString());
        return campo?.GetCustomAttribute<DisplayAttribute>()?.Name ?? valor.ToString();
    }

    /// <summary>Clase CSS de color para cada estado (mismos colores que el flujo del trámite).</summary>
    public static string ColorEstado(EstadoTramite e) => e switch
    {
        EstadoTramite.Registrado => "estado-registrado",
        EstadoTramite.Asignado => "estado-asignado",
        EstadoTramite.Observado => "estado-observado",
        EstadoTramite.Derivado => "estado-derivado",
        EstadoTramite.Atendido => "estado-atendido",
        EstadoTramite.Archivado => "estado-archivado",
        _ => ""
    };
}
