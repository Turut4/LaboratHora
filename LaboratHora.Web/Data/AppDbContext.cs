using LaboratHora.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Laboratorio> Laboratorios => Set<Laboratorio>();
    public DbSet<Agendamento> Agendamentos => Set<Agendamento>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Usuario>(entity =>
        {
            entity.ToTable("Usuarios");
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Nome).HasMaxLength(100).IsRequired();
            entity.Property(u => u.Email).HasMaxLength(150).IsRequired();
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.Matricula).HasMaxLength(30).IsRequired();
            entity.HasIndex(u => u.Matricula).IsUnique();
            entity.Property(u => u.SenhaHash).IsRequired();
            entity.Property(u => u.Papel).HasConversion<int>().IsRequired();
        });

        modelBuilder.Entity<Laboratorio>(entity =>
        {
            entity.ToTable("Laboratorios");
            entity.HasKey(l => l.Id);
            entity.Property(l => l.Numero).HasMaxLength(20).IsRequired();
            entity.HasIndex(l => l.Numero).IsUnique();
            entity.Property(l => l.Capacidade).IsRequired();
            entity.Property(l => l.Equipamentos).HasMaxLength(500);
        });

        modelBuilder.Entity<Agendamento>(entity =>
        {
            entity.ToTable("Agendamentos");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Motivo).HasMaxLength(300).IsRequired();
            entity.Property(a => a.JustificativaCancelamento).HasMaxLength(300);
            entity.Property(a => a.Status).HasConversion<int>().IsRequired();
            entity.Property(a => a.CriadoEm).IsRequired();

            entity.HasOne(a => a.Usuario)
                .WithMany(u => u.Agendamentos)
                .HasForeignKey(a => a.UsuarioId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.Laboratorio)
                .WithMany(l => l.Agendamentos)
                .HasForeignKey(a => a.LaboratorioId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
