using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TramiteDGP.Models;

public enum Rol
{
    Secretaria = 1,
    Especialista = 2,
    Director = 3,
    Administrador = 4
}

public enum TipoRegistro
{
    Interno = 1,
    Externo = 2,
    [Display(Name = "Resolución")] Resolucion = 3
}

public enum EstadoTramite
{
    [Display(Name = "Sin asignar")] Registrado = 1,
    [Display(Name = "Con especialista")] Asignado = 2,
    Observado = 3,
    [Display(Name = "Derivado a otra área")] Derivado = 4,
    Atendido = 5,
    Archivado = 6
}

/// <summary>
/// Áreas de la GREL. Solo las áreas con Activa = true usan el sistema.
/// Si un área no está activa, los documentos que se le derivan se registran como "envío físico"
/// y el sistema sigue funcionando sin depender de ella.
/// </summary>
public class Area
{
    public int Id { get; set; }

    [Required, StringLength(20)]
    public string Sigla { get; set; } = "";

    [Required, StringLength(150)]
    public string Nombre { get; set; } = "";

    /// <summary>true = el área usa el sistema (tiene bandeja propia).</summary>
    public bool Activa { get; set; }

    /// <summary>Sin uso: la numeración usa la sigla del área, como en el Excel ("OFICIO N° 07-2026-DGP").</summary>
    [StringLength(60)]
    public string? SufijoNumeracion { get; set; }
}

public class Especialista
{
    public int Id { get; set; }

    [Required, StringLength(40), Display(Name = "Nombre corto")]
    public string NombreCorto { get; set; } = "";

    [StringLength(150), Display(Name = "Nombre completo")]
    public string? NombreCompleto { get; set; }

    public bool Activo { get; set; } = true;

    public int AreaId { get; set; }
    public Area? Area { get; set; }
}

public class Usuario
{
    public int Id { get; set; }

    [Required, StringLength(50)]
    public string NombreUsuario { get; set; } = "";

    [Required, StringLength(150)]
    public string NombreCompleto { get; set; } = "";

    [Required, StringLength(300)]
    public string PasswordHash { get; set; } = "";

    public Rol Rol { get; set; }

    public int AreaId { get; set; }
    public Area? Area { get; set; }

    /// <summary>Solo para usuarios con rol Especialista.</summary>
    public int? EspecialistaId { get; set; }
    public Especialista? Especialista { get; set; }

    public bool Activo { get; set; } = true;
}

/// <summary>Tipos de documento que emite un área (Oficio, Memorando, Informe...). Cada uno con su correlativo anual.</summary>
public class TipoDocumento
{
    public int Id { get; set; }

    [Required, StringLength(80)]
    public string Nombre { get; set; } = "";

    /// <summary>Cómo empieza el número. Ej: "OFICIO", "OFICIO (M)", "MEMORANDO".</summary>
    [Required, StringLength(40)]
    public string Prefijo { get; set; } = "";

    /// <summary>true = lo firma la Gerencia (se controla la recepción y la numeración que pone Gerencia).</summary>
    public bool FirmaGerencia { get; set; }

    public int Orden { get; set; }
    public bool Activo { get; set; } = true;
}

/// <summary>Libro de ENTRADA: documentos que llegan al área.</summary>
public class DocumentoEntrada
{
    public int Id { get; set; }

    /// <summary>Área dueña del registro (la que lo recibió).</summary>
    public int AreaRegistroId { get; set; }
    public Area? AreaRegistro { get; set; }

    [Display(Name = "Tipo de registro")]
    public TipoRegistro TipoRegistro { get; set; }

    public int Anio { get; set; }

    [Display(Name = "N°")]
    public int Numero { get; set; }

    [Display(Name = "Fecha de ingreso"), DataType(DataType.Date)]
    public DateTime FechaIngreso { get; set; }

    [StringLength(50), Display(Name = "N° de registro (otra oficina)")]
    public string? NumRegistroOtraOficina { get; set; }

    [StringLength(50), Display(Name = "N° de expediente")]
    public string? NumExpediente { get; set; }

    [StringLength(200), Display(Name = "Documento recibido")]
    public string? Documento { get; set; }

    [Required, StringLength(200)]
    public string Remitente { get; set; } = "";

    [Required, StringLength(1000)]
    public string Asunto { get; set; } = "";

    [StringLength(80)]
    public string? Concepto { get; set; }

    public int? Folios { get; set; }

    public int? EspecialistaId { get; set; }
    public Especialista? Especialista { get; set; }

    public DateTime? FechaAsignacion { get; set; }

    public EstadoTramite Estado { get; set; } = EstadoTramite.Registrado;

    /// <summary>Área donde se encuentra el documento ahora.</summary>
    public int AreaActualId { get; set; }
    public Area? AreaActual { get; set; }

    /// <summary>true = se derivó en papel a un área que no usa el sistema.</summary>
    public bool EnvioFisico { get; set; }

    [StringLength(1000)]
    public string? Observacion { get; set; }

    public DateTime? FechaAtencion { get; set; }

    public DateTime FechaRegistro { get; set; } = DateTime.Now;
    public int UsuarioRegistroId { get; set; }

    public List<Movimiento> Movimientos { get; set; } = new();
    public List<DocumentoSalida> Respuestas { get; set; } = new();

    [NotMapped]
    public string Codigo => $"{(TipoRegistro == TipoRegistro.Interno ? "INT" : TipoRegistro == TipoRegistro.Externo ? "EXT" : "RES")}-{Anio}-{Numero:D4}";

    /// <summary>Días transcurridos desde la fecha de ingreso (regla RN-07).</summary>
    [NotMapped]
    public int DiasEsperando => (int)(DateTime.Today - FechaIngreso.Date).TotalDays;
}

/// <summary>Libro de SALIDA (numeración): documentos que emite el área.</summary>
public class DocumentoSalida
{
    public int Id { get; set; }

    public int AreaId { get; set; }
    public Area? Area { get; set; }

    [Display(Name = "Tipo de documento")]
    public int TipoDocumentoId { get; set; }
    public TipoDocumento? TipoDocumento { get; set; }

    public int Anio { get; set; }

    [Display(Name = "N°")]
    public int Numero { get; set; }

    [DataType(DataType.Date)]
    public DateTime Fecha { get; set; }

    [Required, StringLength(200)]
    public string Destinatario { get; set; } = "";

    [Required, StringLength(1000)]
    public string Asunto { get; set; } = "";

    public int? EspecialistaId { get; set; }
    public Especialista? Especialista { get; set; }

    [StringLength(300)]
    public string? Referencia { get; set; }

    [StringLength(500)]
    public string? Observacion { get; set; }

    /// <summary>Documento recibido al que responde este documento.</summary>
    public int? DocumentoEntradaId { get; set; }
    public DocumentoEntrada? DocumentoEntrada { get; set; }

    [Display(Name = "Fecha de recepción en Gerencia"), DataType(DataType.Date)]
    public DateTime? FechaRecepcionGerencia { get; set; }

    [StringLength(150), Display(Name = "Numeración puesta por Gerencia")]
    public string? NumeracionGerencia { get; set; }

    public DateTime FechaRegistro { get; set; } = DateTime.Now;
    public int UsuarioRegistroId { get; set; }

    public List<MovimientoSalida> Movimientos { get; set; } = new();

    /// <summary>
    /// Regla del libro "NUMERACION DE OFICIOS": el N° de la hoja ES el número oficial y se cita
    /// como "OFICIO N° 07-2026-DGP". Los documentos para firma de Gerencia solo llevan un N° de
    /// control interno: el número oficial lo pone la Gerencia (columna NUMERACIÓN).
    /// </summary>
    public string CodigoCompleto(string? siglaArea) =>
        TipoDocumento?.FirmaGerencia == true
            ? $"Control N° {Numero} – {TipoDocumento.Nombre}"
            : $"{TipoDocumento?.Prefijo} N° {Numero:D2}-{Anio}-{siglaArea}";

    /// <summary>Cómo se cita la respuesta en el libro de entrada (ej. "OFICIO N° 13-2026-DGP").</summary>
    public string Cita(string? siglaArea) =>
        TipoDocumento?.FirmaGerencia == true && !string.IsNullOrWhiteSpace(NumeracionGerencia)
            ? NumeracionGerencia!
            : CodigoCompleto(siglaArea);
}

/// <summary>Historial de un documento remitido: recepción y numeración de Gerencia, correcciones (con el valor anterior).</summary>
public class MovimientoSalida
{
    public int Id { get; set; }

    public int DocumentoSalidaId { get; set; }
    public DocumentoSalida? DocumentoSalida { get; set; }

    public DateTime Fecha { get; set; } = DateTime.Now;

    public int UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }

    [Required, StringLength(80)]
    public string Accion { get; set; } = "";

    [StringLength(1000)]
    public string? Detalle { get; set; }
}

/// <summary>Historial de todo lo que pasa con un documento de entrada.</summary>
public class Movimiento
{
    public int Id { get; set; }

    public int DocumentoEntradaId { get; set; }
    public DocumentoEntrada? DocumentoEntrada { get; set; }

    public DateTime Fecha { get; set; } = DateTime.Now;

    public int UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }

    [Required, StringLength(80)]
    public string Accion { get; set; } = "";

    public EstadoTramite EstadoNuevo { get; set; }

    [StringLength(1000)]
    public string? Detalle { get; set; }

    public int? AreaDestinoId { get; set; }
    public Area? AreaDestino { get; set; }
}
