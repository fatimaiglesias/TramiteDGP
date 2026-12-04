using Microsoft.AspNetCore.Identity;
using TramiteDGP.Models;

namespace TramiteDGP.Data;

/// <summary>Carga los datos básicos la primera vez que se crea la base de datos.</summary>
public static class DatosIniciales
{
    public static void Cargar(AppDbContext db)
    {
        if (db.Areas.Any()) return;

        // Áreas según el organigrama de la GRE Loreto (MOP 2025) y las siglas que usa la DGP en sus libros.
        // Solo la DGP empieza activa. Las demás se activan cuando decidan usar el sistema.
        var areas = new List<Area>
        {
            new() { Sigla = "DGP", Nombre = "Dirección de Gestión Pedagógica", Activa = true, SufijoNumeracion = "GRL-GGR-GREL-DGP" },
            new() { Sigla = "GERENCIA", Nombre = "Gerencia Regional de Educación", SufijoNumeracion = "GRL-GGR-GREL-G" },
            new() { Sigla = "OGAIE", Nombre = "Oficina de Administración", SufijoNumeracion = "GRL-GGR-GREL-OGAIE" },
            new() { Sigla = "TESORERIA", Nombre = "Tesorería (Oficina de Administración)", SufijoNumeracion = "GRL-GGR-GREL-TES" },
            new() { Sigla = "UPER", Nombre = "Oficina de Recursos Humanos", SufijoNumeracion = "GRL-GGR-GREL-UPER" },
            new() { Sigla = "OAJ", Nombre = "Oficina de Asesoría Jurídica", SufijoNumeracion = "GRL-GGR-GREL-OAJ" },
            new() { Sigla = "OPPM", Nombre = "Oficina de Planeamiento, Presupuesto y Modernización", SufijoNumeracion = "GRL-GGR-GREL-OPPM" },
            new() { Sigla = "OACGD", Nombre = "Oficina de Atención al Ciudadano y Gestión Documental (Mesa de Partes)", SufijoNumeracion = "GRL-GGR-GREL-OACGD" },
            new() { Sigla = "DGI", Nombre = "Dirección de Gestión Institucional", SufijoNumeracion = "GRL-GGR-GREL-DGI" },
            new() { Sigla = "OCI", Nombre = "Órgano de Control Institucional", SufijoNumeracion = "GRL-GGR-GREL-OCI" },
            new() { Sigla = "RR.PP.", Nombre = "Relaciones Públicas", SufijoNumeracion = "GRL-GGR-GREL-RRPP" },
        };
        db.Areas.AddRange(areas);
        db.SaveChanges();
        var dgp = areas[0];

        // Especialistas de la DGP (tomados de los libros de la secretaria).
        var especialistas = new (string corto, string? completo)[]
        {
            ("ADAN", null), ("ALCIDES", "ALCIDES PEREA RIVEIRO"), ("ANA MARIA", "ANA MARIA CARRIZALES ALMEYDA"),
            ("CARLOS", "CARLOS GONZALES ASPAJO"), ("DESIDERIO", "DESIDERIO FRANCISCO MORI APUELA"), ("DIANA", null),
            ("ELIZA", null), ("ELOY", "ELOY BAILON CAYO MESTAS"), ("EMELY", "EMELY DAVILA SALDAÑA"),
            ("FELIZ", "FELIZ ABEL OCHOA CABRERA"), ("FIORELLA", null), ("FLOR", "FLOR AREVALO APAGUEÑO"),
            ("GABY", "GABY GUEVARA GALLARDO"), ("HUGO", "HUGO VASQUEZ ALVEAR"), ("JOEL", "JOEL ROLANDO TOVAR TORRES"),
            ("JOSE LISBINIO", "JOSE LISBINIO CRUZ GUIMARAES"), ("KARLA", null), ("LIBNY", "LIBNY DE FATIMA CALDERON VASQUEZ"),
            ("LILIANA", "LILIANA BARDALES MANRIQUE"), ("LITA", "LITA JESSICA PEÑA HIDALGO"), ("MARCIAL", "MARCIAL MOLINA DIAZ"),
            ("MARIA CRISTINA", "MARIA CRISTINA ARIMUYA HUAYTA"), ("MARTIN", "MARTIN VICENTE HERNANDEZ MORRON"),
            ("MIGUEL", "MIGUEL CHRISTIAN MORI RIOS"), ("NANCY", "NANCY SANCHEZ SANDOVAL"), ("OSWALDO", null),
            ("RUTH", "RUTH ONELIA AHUANARI TORRES"),
        };
        foreach (var (corto, completo) in especialistas)
            db.Especialistas.Add(new Especialista { NombreCorto = corto, NombreCompleto = completo, AreaId = dgp.Id });

        // Tipos de documento: uno por cada hoja del libro "NUMERACION DE OFICIOS".
        var tipos = new (string nombre, string prefijo, bool gerencia)[]
        {
            ("Oficio", "OFICIO", false),
            ("Oficio múltiple", "OFICIO (M)", false),
            ("Memorando", "MEMORANDO", false),
            ("Memorando múltiple", "MEMORANDO (M)", false),
            ("Informe", "INFORME", false),
            ("Carta", "CARTA", false),
            ("Pedido de requerimiento", "REQUERIMIENTO", false),
            ("Directiva", "DIRECTIVA", false),
            ("Oficio para firma de Gerencia", "OFICIO GREL", true),
            ("Oficio múltiple para firma de Gerencia", "OFICIO (M) GREL", true),
            ("Memorando para firma de Gerencia", "MEMORANDO GREL", true),
            ("Memorando múltiple para firma de Gerencia", "MEMORANDO (M) GREL", true),
            ("Oficio CPAD", "OFICIO CPAD", false),
            ("Informe CPAD", "INFORME CPAD", false),
        };
        var orden = 1;
        foreach (var (nombre, prefijo, gerencia) in tipos)
            db.TiposDocumento.Add(new TipoDocumento { Nombre = nombre, Prefijo = prefijo, FirmaGerencia = gerencia, Orden = orden++ });

        db.SaveChanges();

        // Usuarios de prueba (cambiar las contraseñas al instalar).
        var hasher = new PasswordHasher<Usuario>();
        void CrearUsuario(string usuario, string nombre, Rol rol, string clave, int? especialistaId = null)
        {
            var u = new Usuario { NombreUsuario = usuario, NombreCompleto = nombre, Rol = rol, AreaId = dgp.Id, EspecialistaId = especialistaId };
            u.PasswordHash = hasher.HashPassword(u, clave);
            db.Usuarios.Add(u);
        }
        CrearUsuario("admin", "Administrador del sistema", Rol.Administrador, "admin123");
        CrearUsuario("secretaria", "Secretaria DGP", Rol.Secretaria, "secretaria123");
        CrearUsuario("director", "Director DGP", Rol.Director, "director123");
        var eliza = db.Especialistas.First(e => e.NombreCorto == "ELIZA");
        CrearUsuario("eliza", "ELIZA (Especialista)", Rol.Especialista, "eliza123", eliza.Id);
        db.SaveChanges();
    }
}
