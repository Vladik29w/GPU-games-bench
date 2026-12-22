using GpuGamesBench.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace GpuGamesBench.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Gpu> Gpus => Set<Gpu>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<BenchmarkResult> BenchmarkResults => Set<BenchmarkResult>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Gpu>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.Manufacturer).HasMaxLength(60).IsRequired();
            entity.HasIndex(e => e.Name).IsUnique();
        });

        modelBuilder.Entity<Game>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).HasMaxLength(150).IsRequired();
            entity.Property(e => e.Engine).HasMaxLength(80);
            entity.HasIndex(e => e.Title).IsUnique();
        });

        modelBuilder.Entity<BenchmarkResult>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Resolution).HasMaxLength(20).IsRequired();
            entity.Property(e => e.QualityPreset).HasMaxLength(40).IsRequired();

            entity.HasOne(e => e.Gpu)
                .WithMany(g => g.Benchmarks)
                .HasForeignKey(e => e.GpuId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Game)
                .WithMany(g => g.Benchmarks)
                .HasForeignKey(e => e.GameId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
