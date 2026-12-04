using Microsoft.EntityFrameworkCore;
using TramiteDGP.Models;

namespace TramiteDGP.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Area> Areas => Set<Area>();
    public DbSet<Especialista> Especialistas => Set<Especialista>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<TipoDocumento> TiposDocumento => Set<TipoDocumento>();
    public DbSet<DocumentoEntrada> DocumentosEntrada => Set<DocumentoEntrada>();
    public DbSet<DocumentoSalida> DocumentosSalida => Set<DocumentoSalida>();
    public DbSet<Movimiento> Movimientos => Set<Movimiento>();
    public DbSet<MovimientoSalida> MovimientosSalida => Set<MovimientoSalida>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Area>().HasIndex(a => a.Sigla).IsUnique();
        mb.Entity<Usuario>().HasIndex(u => u.NombreUsuario).IsUnique();

        // El correlativo nunca se repite: por área, tipo y año.
        mb.Entity<DocumentoEntrada>()
            .HasIndex(d => new { d.AreaRegistroId, d.TipoRegistro, d.Anio, d.Numero }).IsUnique();
        mb.Entity<DocumentoSalida>()
            .HasIndex(d => new { d.AreaId, d.TipoDocumentoId, d.Anio, d.Numero }).IsUnique();

        mb.Entity<DocumentoEntrada>().HasIndex(d => new { d.AreaActualId, d.Estado });

        mb.Entity<DocumentoEntrada>().HasOne(d => d.AreaRegistro).WithMany().HasForeignKey(d => d.AreaRegistroId);
        mb.Entity<DocumentoEntrada>().HasOne(d => d.AreaActual).WithMany().HasForeignKey(d => d.AreaActualId);
        mb.Entity<DocumentoSalida>().HasOne(d => d.DocumentoEntrada).WithMany(e => e.Respuestas).HasForeignKey(d => d.DocumentoEntradaId);

        // SQL Server no permite múltiples rutas de borrado en cascada: nada se borra en cascada.
        foreach (var fk in mb.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;
    }
}
