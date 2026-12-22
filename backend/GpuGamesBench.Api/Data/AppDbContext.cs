using GpuGamesBench.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace GpuGamesBench.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Gpu> Gpus => Set<Gpu>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<Video> Videos => Set<Video>();
    public DbSet<BenchmarkRun> BenchmarkRuns => Set<BenchmarkRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
