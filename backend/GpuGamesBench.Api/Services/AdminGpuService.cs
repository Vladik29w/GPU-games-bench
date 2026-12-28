using GpuGamesBench.Api.Common;
using GpuGamesBench.Api.Data;
using GpuGamesBench.Api.Models;
using GpuGamesBench.Api.Validation;
using GpuGamesBench.Contracts;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GpuGamesBench.Api.Services;

public sealed record GpuUpsertOutcome(GpuDto Gpu, bool Created);

public sealed class AdminGpuService(
    AppDbContext db,
    IOutputCacheStore cacheStore)
{
    public async Task<ServiceResult<GpuDto>> CreateAsync(GpuDto? request, CancellationToken ct)
    {
        var validationErrors = GpuRequestValidator.ValidateCreate(request);
        if (validationErrors.Count > 0)
        {
            return ServiceResult<GpuDto>.Validation(validationErrors);
        }

        var slug = GpuRequestValidator.NormalizeSlug(request!.Slug);
        var name = request.Name.Trim();

        var slugExists = await db.Gpus
            .AsNoTracking()
            .AnyAsync(g => g.Slug == slug, ct);

        if (slugExists)
        {
            return ServiceResult<GpuDto>.Conflict($"GPU with slug '{slug}' already exists.");
        }

        var specConflict = await HasSpecConflictAsync(null, name, request.VramGb, request.MemoryType, ct);
        if (specConflict)
        {
            return ServiceResult<GpuDto>.Conflict($"GPU '{name}' with the same VRAM and memory type already exists.");
        }

        var gpu = new Gpu
        {
            Slug = slug,
            Name = name,
            Vendor = request.Vendor,
            VramGb = request.VramGb,
            MemoryType = request.MemoryType,
            BusWidthBit = request.BusWidthBit,
            BoostClockMhz = request.BoostClockMhz,
            TdpW = request.TdpW
        };

        db.Gpus.Add(gpu);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsSqlState(ex, PostgresErrorCodes.UniqueViolation))
        {
            return ServiceResult<GpuDto>.Conflict($"GPU with slug '{slug}' or identical specs already exists.");
        }

        await cacheStore.EvictByTagAsync(CacheTags.Gpus, ct);
        return ServiceResult<GpuDto>.Ok(CatalogService.ToDto(gpu));
    }

    public async Task<ServiceResult<GpuUpsertOutcome>> UpsertAsync(
        string? slug,
        UpsertGpuRequestDto? request,
        CancellationToken ct)
    {
        var validationErrors = GpuRequestValidator.ValidateUpsert(slug, request);
        if (validationErrors.Count > 0)
        {
            return ServiceResult<GpuUpsertOutcome>.Validation(validationErrors);
        }

        var normalizedSlug = GpuRequestValidator.NormalizeSlug(slug!);
        var name = request!.Name.Trim();

        var existing = await db.Gpus
            .FirstOrDefaultAsync(g => g.Slug == normalizedSlug, ct);

        var specConflict = await HasSpecConflictAsync(existing?.Id, name, request.VramGb, request.MemoryType, ct);
        if (specConflict)
        {
            return ServiceResult<GpuUpsertOutcome>.Conflict($"GPU '{name}' with the same VRAM and memory type already exists.");
        }

        var created = existing is null;
        var gpu = existing ?? new Gpu
        {
            Slug = normalizedSlug,
            Name = name
        };

        gpu.Name = name;
        gpu.Vendor = request.Vendor;
        gpu.VramGb = request.VramGb;
        gpu.MemoryType = request.MemoryType;
        gpu.BusWidthBit = request.BusWidthBit;
        gpu.BoostClockMhz = request.BoostClockMhz;
        gpu.TdpW = request.TdpW;

        if (created)
        {
            db.Gpus.Add(gpu);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsSqlState(ex, PostgresErrorCodes.UniqueViolation))
        {
            return ServiceResult<GpuUpsertOutcome>.Conflict($"GPU with slug '{normalizedSlug}' or identical specs already exists.");
        }

        await cacheStore.EvictByTagAsync(CacheTags.Gpus, ct);
        if (!created)
        {
            await cacheStore.EvictByTagAsync(CacheTags.Compare, ct);
        }

        return ServiceResult<GpuUpsertOutcome>.Ok(new GpuUpsertOutcome(CatalogService.ToDto(gpu), created));
    }

    public async Task<ServiceResult<bool>> DeleteAsync(string? slug, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return ServiceResult<bool>.BadRequest("Route parameter 'slug' is required.");
        }

        var normalizedSlug = GpuRequestValidator.NormalizeSlug(slug);
        var gpu = await db.Gpus
            .FirstOrDefaultAsync(g => g.Slug == normalizedSlug, ct);

        if (gpu is null)
        {
            return ServiceResult<bool>.NotFound($"GPU '{normalizedSlug}' was not found.");
        }

        var hasRuns = await db.BenchmarkRuns
            .AsNoTracking()
            .AnyAsync(r => r.GpuId == gpu.Id, ct);

        if (hasRuns)
        {
            return ServiceResult<bool>.Conflict($"Cannot delete GPU '{normalizedSlug}' because it has benchmark runs.");
        }

        db.Gpus.Remove(gpu);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsSqlState(ex, PostgresErrorCodes.ForeignKeyViolation))
        {
            return ServiceResult<bool>.Conflict($"Cannot delete GPU '{normalizedSlug}' because it has benchmark runs.");
        }

        await cacheStore.EvictByTagAsync(CacheTags.Gpus, ct);
        await cacheStore.EvictByTagAsync(CacheTags.Compare, ct);

        return ServiceResult<bool>.Ok(true);
    }

    private Task<bool> HasSpecConflictAsync(
        short? excludeGpuId,
        string name,
        short vramGb,
        MemoryType? memoryType,
        CancellationToken ct)
    {
        if (memoryType is null)
        {
            return Task.FromResult(false);
        }

        return db.Gpus
            .AsNoTracking()
            .AnyAsync(
                g => (excludeGpuId == null || g.Id != excludeGpuId)
                    && g.Name == name
                    && g.VramGb == vramGb
                    && g.MemoryType == memoryType,
                ct);
    }

    private static bool IsSqlState(DbUpdateException ex, string sqlState) =>
        ex.InnerException is PostgresException pg && pg.SqlState == sqlState;
}
