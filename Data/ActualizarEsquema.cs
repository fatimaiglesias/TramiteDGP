using Microsoft.EntityFrameworkCore;

namespace TramiteDGP.Data;

/// <summary>
/// Agrega a una base de datos ya existente las tablas nuevas, sin borrar datos.
/// (EnsureCreated solo crea la base la primera vez; no agrega tablas a una base que ya existe.)
/// </summary>
public static class ActualizarEsquema
{
    public static void Aplicar(AppDbContext db)
    {
        // v2: historial de documentos remitidos.
        db.Database.ExecuteSqlRaw(@"
IF OBJECT_ID(N'dbo.MovimientosSalida', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MovimientosSalida (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MovimientosSalida PRIMARY KEY,
        DocumentoSalidaId int NOT NULL CONSTRAINT FK_MovimientosSalida_DocumentosSalida_DocumentoSalidaId REFERENCES dbo.DocumentosSalida(Id),
        Fecha datetime2 NOT NULL,
        UsuarioId int NOT NULL CONSTRAINT FK_MovimientosSalida_Usuarios_UsuarioId REFERENCES dbo.Usuarios(Id),
        Accion nvarchar(80) NOT NULL,
        Detalle nvarchar(1000) NULL
    );
    CREATE INDEX IX_MovimientosSalida_DocumentoSalidaId ON dbo.MovimientosSalida(DocumentoSalidaId);
    CREATE INDEX IX_MovimientosSalida_UsuarioId ON dbo.MovimientosSalida(UsuarioId);
END");
    }
}
