using GpuGamesBench.Api.Data;
using GpuGamesBench.Api.Models;
using GpuGamesBench.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GpuGamesBench.Api.Services;

public sealed class CatalogService(AppDbContext db)
{
    public async Task<IReadOnlyList<GpuDto>> GetGpusAsync(CancellationToken ct) =>
        await db.Gpus
            .AsNoTracking()
            .OrderBy(g => g.Vendor)
            .ThenBy(g => g.Name)
            .Select(g => new GpuDto(
                g.Slug,
                g.Name,
                g.Vendor,
                g.VramGb,
                g.MemoryType,
                g.BusWidthBit,
                g.BoostClockMhz,
                g.TdpW))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<GameDto>> GetGamesAsync(CancellationToken ct) =>
        await db.Games
            .AsNoTracking()
            .OrderBy(g => g.Title)
            .Select(g => new GameDto(g.Slug, g.Title, g.ReleaseYear))
            .ToListAsync(ct);

    public static GpuDto ToDto(Gpu gpu) => new(
        gpu.Slug,
        gpu.Name,
        gpu.Vendor,
        gpu.VramGb,
        gpu.MemoryType,
        gpu.BusWidthBit,
        gpu.BoostClockMhz,
        gpu.TdpW);
}
