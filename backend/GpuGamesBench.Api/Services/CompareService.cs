using GpuGamesBench.Api.Common;
using GpuGamesBench.Api.Data;
using GpuGamesBench.Api.Models;
using GpuGamesBench.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GpuGamesBench.Api.Services;

public sealed record CompareQuery(
    string? Gpus,
    string? Res,
    string? Preset,
    string? UpscalerMode,
    string? Rt,
    string? Fg,
    string? Game);

public sealed class CompareService(AppDbContext db)
{
    public async Task<ServiceResult<CompareResponseDto>> CompareAsync(CompareQuery query, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query.Gpus))
        {
            return ServiceResult<CompareResponseDto>.BadRequest("Query parameter 'gpus' is required.");
        }

        var requestedSlugs = ParseGpuSlugs(query.Gpus);
        if (requestedSlugs.Count == 0)
        {
            return ServiceResult<CompareResponseDto>.BadRequest("Query parameter 'gpus' must contain at least one GPU slug.");
        }

        if (!TryParseFilters(query, out var filters, out var filterError))
        {
            return ServiceResult<CompareResponseDto>.BadRequest(filterError!);
        }

        var orderedGpus = await LoadOrderedGpusAsync(requestedSlugs, ct);
        if (orderedGpus.Count == 0)
        {
            return ServiceResult<CompareResponseDto>.NotFound("No matching GPUs were found.");
        }

        var allRuns = await LoadRunsForGpusAsync(orderedGpus.Select(g => g.Id).ToList(), ct);
        var availableFilters = BuildAvailableFilters(allRuns);
        var filteredRuns = ApplyFilters(allRuns, filters!);
        var rows = BuildComparisonRows(orderedGpus, filteredRuns);
        var gpuDtos = orderedGpus.Select(CatalogService.ToDto).ToList();

        return ServiceResult<CompareResponseDto>.Ok(new CompareResponseDto(gpuDtos, availableFilters, rows));
    }

    private static List<string> ParseGpuSlugs(string gpusParam) =>
        gpusParam
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private async Task<List<Gpu>> LoadOrderedGpusAsync(List<string> requestedSlugs, CancellationToken ct)
    {
        var gpusBySlug = (await db.Gpus
            .AsNoTracking()
            .Where(g => requestedSlugs.Contains(g.Slug))
            .ToListAsync(ct))
            .ToDictionary(g => g.Slug, StringComparer.OrdinalIgnoreCase);

        return requestedSlugs
            .Where(gpusBySlug.ContainsKey)
            .Select(slug => gpusBySlug[slug])
            .ToList();
    }

    private async Task<List<RunProjection>> LoadRunsForGpusAsync(List<short> gpuIds, CancellationToken ct) =>
        await db.BenchmarkRuns
            .AsNoTracking()
            .Where(r => gpuIds.Contains(r.GpuId))
            .Select(r => new RunProjection(
                r.Id,
                r.GpuId,
                r.Game.Slug,
                r.Game.Title,
                r.Resolution,
                r.Preset,
                r.UpscalerTech,
                r.UpscalerMode,
                r.FrameGenMode,
                r.RtLevel,
                r.AvgFps,
                r.Low1Pct,
                r.SourceType,
                r.WarningFlag,
                r.TimestampSec,
                r.Video.YoutubeVideoId,
                r.Video.ChannelName,
                r.Video.TestCpu,
                r.Video.PublishedAt))
            .ToListAsync(ct);

    private static UpscalerMode NormalizeForComparison(UpscalerMode mode) =>
        mode == UpscalerMode.UltraQuality ? UpscalerMode.Quality : mode;

    private static AvailableFiltersDto BuildAvailableFilters(IReadOnlyList<RunProjection> runs) => new(
        runs.Select(r => r.Resolution).Distinct().Order().ToList(),
        runs.Select(r => r.Preset).Distinct().Order().ToList(),
        runs.Select(r => NormalizeForComparison(r.UpscalerMode)).Distinct().Order().ToList(),
        runs.Select(r => r.RtLevel).Distinct().Order().ToList(),
        runs.Select(r => r.FrameGenMode).Distinct().Order().ToList());

    private static bool TryParseFilters(CompareQuery query, out ParsedCompareFilters? filters, out string? errorMessage)
    {
        filters = null;
        errorMessage = null;

        if (!TryParseOptionalEnum<Resolution>(query.Res, "res", EnumWireFormat.TryParseResolution, out var res, out errorMessage) ||
            !TryParseOptionalEnum<GraphicsPreset>(query.Preset, "preset", EnumWireFormat.TryParseGraphicsPreset, out var preset, out errorMessage) ||
            !TryParseOptionalEnum<UpscalerMode>(query.UpscalerMode, "upscalerMode", EnumWireFormat.TryParseUpscalerMode, out var upscalerMode, out errorMessage) ||
            !TryParseOptionalEnum<RtLevel>(query.Rt, "rt", EnumWireFormat.TryParseRtLevel, out var rt, out errorMessage) ||
            !TryParseOptionalEnum<FrameGenMode>(query.Fg, "fg", EnumWireFormat.TryParseFrameGenMode, out var fg, out errorMessage))
        {
            return false;
        }

        var gameSlug = string.IsNullOrWhiteSpace(query.Game) ? null : query.Game.Trim();
        filters = new ParsedCompareFilters(res, preset, upscalerMode, rt, fg, gameSlug);
        return true;
    }

    private delegate bool TryParseWireEnum<TEnum>(string? value, out TEnum result) where TEnum : struct, Enum;

    private static bool TryParseOptionalEnum<TEnum>(
        string? rawValue,
        string paramName,
        TryParseWireEnum<TEnum> parser,
        out TEnum? result,
        out string? errorMessage)
        where TEnum : struct, Enum
    {
        result = null;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return true;
        }

        if (parser(rawValue, out var parsed))
        {
            result = parsed;
            return true;
        }

        errorMessage = $"Invalid value '{rawValue.Trim()}' for query parameter '{paramName}'.";
        return false;
    }

    private static IEnumerable<RunProjection> ApplyFilters(IEnumerable<RunProjection> runs, ParsedCompareFilters filters)
    {
        if (filters.Resolution is { } res)
        {
            runs = runs.Where(r => r.Resolution == res);
        }

        if (filters.Preset is { } preset)
        {
            runs = runs.Where(r => r.Preset == preset);
        }

        if (filters.UpscalerMode is { } upscalerMode)
        {
            runs = upscalerMode == UpscalerMode.Quality
                ? runs.Where(r => r.UpscalerMode is UpscalerMode.Quality or UpscalerMode.UltraQuality)
                : runs.Where(r => r.UpscalerMode == upscalerMode);
        }

        if (filters.RtLevel is { } rt)
        {
            runs = runs.Where(r => r.RtLevel == rt);
        }

        if (filters.FrameGenMode is { } fg)
        {
            runs = runs.Where(r => r.FrameGenMode == fg);
        }

        if (filters.GameSlug is { } gameSlug)
        {
            runs = runs.Where(r => r.GameSlug.Equals(gameSlug, StringComparison.OrdinalIgnoreCase));
        }

        return runs;
    }

    private static List<CompareRowDto> BuildComparisonRows(
        IReadOnlyList<Gpu> orderedGpus,
        IEnumerable<RunProjection> filteredRuns)
    {
        var gpuById = orderedGpus.ToDictionary(g => g.Id);

        return filteredRuns
            .GroupBy(r => new RowKey(
                r.GameSlug.ToLowerInvariant(),
                r.Resolution,
                r.Preset,
                NormalizeForComparison(r.UpscalerMode),
                r.RtLevel,
                r.FrameGenMode))
            .Select(group => BuildRow(group, orderedGpus, gpuById))
            .OrderBy(r => r.GameTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Resolution)
            .ThenBy(r => r.Preset)
            .ThenBy(r => r.RtLevel)
            .ThenBy(r => r.UpscalerMode)
            .ThenBy(r => r.FrameGenMode)
            .ToList();
    }

    private static UpscalerTech GetPreferredUpscaler(GpuVendor vendor) => vendor switch
    {
        GpuVendor.Nvidia => UpscalerTech.Dlss,
        GpuVendor.Amd => UpscalerTech.Fsr,
        GpuVendor.Intel => UpscalerTech.Xess,
        _ => UpscalerTech.Native
    };

    private static CompareRowDto BuildRow(
        IGrouping<RowKey, RunProjection> group,
        IReadOnlyList<Gpu> orderedGpus,
        Dictionary<short, Gpu> gpuById)
    {
        var sample = group.First();
        var resultsByGpu = orderedGpus.ToDictionary(
            g => g.Slug,
            _ => (BenchmarkCellDto?)null,
            StringComparer.OrdinalIgnoreCase);

        short bestAvgFps = 0;

        foreach (var gpuGroup in group.GroupBy(r => r.GpuId))
        {
            var gpu = gpuById[gpuGroup.Key];
            var preferredUpscaler = GetPreferredUpscaler(gpu.Vendor);

            var newest = gpuGroup
                .OrderByDescending(r => r.UpscalerTech == preferredUpscaler)
                .ThenByDescending(r => r.PublishedAt)
                .ThenByDescending(r => r.UpscalerMode == UpscalerMode.Quality)
                .ThenByDescending(r => r.RunId)
                .First();

            var gpuSlug = gpu.Slug;
            var youtubeUrl = $"https://www.youtube.com/watch?v={newest.YoutubeVideoId}&t={newest.TimestampSec}s";

            resultsByGpu[gpuSlug] = new BenchmarkCellDto(
                newest.AvgFps,
                newest.Low1Pct,
                newest.UpscalerTech,
                youtubeUrl,
                newest.TimestampSec,
                newest.ChannelName,
                newest.PublishedAt,
                newest.SourceType,
                newest.TestCpu,
                newest.WarningFlag,
                newest.UpscalerMode);

            if (newest.AvgFps > bestAvgFps)
            {
                bestAvgFps = newest.AvgFps;
            }
        }

        return new CompareRowDto(
            sample.GameSlug,
            sample.GameTitle,
            sample.Resolution,
            sample.Preset,
            group.Key.UpscalerMode,
            sample.RtLevel,
            sample.FrameGenMode,
            bestAvgFps,
            resultsByGpu);
    }

    private sealed record ParsedCompareFilters(
        Resolution? Resolution,
        GraphicsPreset? Preset,
        UpscalerMode? UpscalerMode,
        RtLevel? RtLevel,
        FrameGenMode? FrameGenMode,
        string? GameSlug);

    private sealed record RowKey(
        string GameSlug,
        Resolution Resolution,
        GraphicsPreset Preset,
        UpscalerMode UpscalerMode,
        RtLevel RtLevel,
        FrameGenMode FrameGenMode);

    private sealed record RunProjection(
        int RunId,
        short GpuId,
        string GameSlug,
        string GameTitle,
        Resolution Resolution,
        GraphicsPreset Preset,
        UpscalerTech UpscalerTech,
        UpscalerMode UpscalerMode,
        FrameGenMode FrameGenMode,
        RtLevel RtLevel,
        short AvgFps,
        short? Low1Pct,
        BenchmarkSourceType SourceType,
        string? WarningFlag,
        int TimestampSec,
        string YoutubeVideoId,
        string ChannelName,
        string? TestCpu,
        DateOnly PublishedAt);
}
