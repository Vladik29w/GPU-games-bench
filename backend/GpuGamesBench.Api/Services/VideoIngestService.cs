using GpuGamesBench.Api.Common;
using GpuGamesBench.Api.Data;
using GpuGamesBench.Api.Models;
using GpuGamesBench.Api.Validation;
using GpuGamesBench.Contracts;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;

namespace GpuGamesBench.Api.Services;

public sealed class VideoIngestService(
    AppDbContext db,
    IOutputCacheStore cacheStore)
{
    public async Task<ServiceResult<VideoExistsResponseDto>> ExistsAsync(string? youtubeId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(youtubeId))
        {
            return ServiceResult<VideoExistsResponseDto>.BadRequest("Query parameter 'youtubeId' is required.");
        }

        var trimmedId = youtubeId.Trim();
        var exists = await db.Videos
            .AsNoTracking()
            .AnyAsync(v => v.YoutubeVideoId == trimmedId, ct);

        return ServiceResult<VideoExistsResponseDto>.Ok(new VideoExistsResponseDto(exists));
    }

    public async Task<ServiceResult<IngestResponseDto>> IngestAsync(IngestRequestDto request, CancellationToken ct)
    {
        var validationErrors = IngestRequestValidator.Validate(request);
        if (validationErrors.Count > 0)
        {
            return ServiceResult<IngestResponseDto>.Validation(validationErrors);
        }

        var (gpusBySlug, missingGpuSlugs) = await ResolveGpusAsync(request.Runs, ct);
        if (missingGpuSlugs.Count > 0)
        {
            return ServiceResult<IngestResponseDto>.Validation(new Dictionary<string, string[]>
            {
                ["runs.gpuSlug"] = [$"Unknown GPU slug(s): {string.Join(", ", missingGpuSlugs)}."]
            });
        }

        var youtubeVideoId = request.Video.YoutubeVideoId.Trim();
        var replacedExisting = false;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var existingVideo = await db.Videos
            .FirstOrDefaultAsync(v => v.YoutubeVideoId == youtubeVideoId, ct);

        if (existingVideo is not null)
        {
            if (!request.ReplaceExisting)
            {
                await transaction.RollbackAsync(ct);
                return ServiceResult<IngestResponseDto>.Conflict($"Video '{youtubeVideoId}' already exists.");
            }

            db.Videos.Remove(existingVideo);
            await db.SaveChangesAsync(ct);
            replacedExisting = true;
        }

        var gamesBySlug = await EnsureGamesExistAsync(request.Runs, ct);

        var video = new Video
        {
            YoutubeVideoId = youtubeVideoId,
            ChannelName = request.Video.ChannelName.Trim(),
            Title = request.Video.Title.Trim(),
            TestCpu = NormalizeOptional(request.Video.TestCpu),
            PublishedAt = request.Video.PublishedAt,
            ParsedAt = DateTimeOffset.UtcNow
        };

        var benchmarkRuns = CreateBenchmarkRuns(request.Runs, video, gpusBySlug, gamesBySlug);

        db.Videos.Add(video);
        db.BenchmarkRuns.AddRange(benchmarkRuns);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        await EvictBenchmarkCachesAsync(ct);

        var response = new IngestResponseDto(
            video.Id,
            video.YoutubeVideoId,
            benchmarkRuns.Count,
            replacedExisting);

        return ServiceResult<IngestResponseDto>.Ok(response);
    }

    public async Task<ServiceResult<bool>> DeleteAsync(string? youtubeId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(youtubeId))
        {
            return ServiceResult<bool>.BadRequest("Route parameter 'youtubeId' is required.");
        }

        var trimmedId = youtubeId.Trim();
        var video = await db.Videos
            .FirstOrDefaultAsync(v => v.YoutubeVideoId == trimmedId, ct);

        if (video is null)
        {
            return ServiceResult<bool>.NotFound($"Video '{trimmedId}' was not found.");
        }

        db.Videos.Remove(video);
        await db.SaveChangesAsync(ct);
        await EvictBenchmarkCachesAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    private async Task<(Dictionary<string, Gpu> Found, List<string> Missing)> ResolveGpusAsync(
        IReadOnlyList<IngestBenchmarkRunDto> runs,
        CancellationToken ct)
    {
        var requestedSlugs = runs
            .Select(r => r.GpuSlug.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var gpusBySlug = (await db.Gpus
            .AsNoTracking()
            .Where(g => requestedSlugs.Contains(g.Slug))
            .ToListAsync(ct))
            .ToDictionary(g => g.Slug, StringComparer.OrdinalIgnoreCase);

        var missing = requestedSlugs
            .Where(slug => !gpusBySlug.ContainsKey(slug))
            .OrderBy(slug => slug, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (gpusBySlug, missing);
    }

    private async Task<Dictionary<string, Game>> EnsureGamesExistAsync(
        IReadOnlyList<IngestBenchmarkRunDto> runs,
        CancellationToken ct)
    {
        var requestedSlugs = runs
            .Select(r => r.GameSlug.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var gamesBySlug = (await db.Games
            .Where(g => requestedSlugs.Contains(g.Slug))
            .ToListAsync(ct))
            .ToDictionary(g => g.Slug, StringComparer.OrdinalIgnoreCase);

        var createdAny = false;
        foreach (var run in runs)
        {
            var slug = run.GameSlug.Trim().ToLowerInvariant();
            if (gamesBySlug.ContainsKey(slug))
            {
                continue;
            }

            var newGame = new Game
            {
                Slug = slug,
                Title = run.GameTitle.Trim(),
                ReleaseYear = run.GameReleaseYear
            };

            db.Games.Add(newGame);
            gamesBySlug[slug] = newGame;
            createdAny = true;
        }

        if (createdAny)
        {
            await db.SaveChangesAsync(ct);
        }

        return gamesBySlug;
    }

    private static List<BenchmarkRun> CreateBenchmarkRuns(
        IReadOnlyList<IngestBenchmarkRunDto> runs,
        Video video,
        Dictionary<string, Gpu> gpusBySlug,
        Dictionary<string, Game> gamesBySlug)
    {
        var entities = new List<BenchmarkRun>(runs.Count);
        foreach (var run in runs)
        {
            var gpuSlug = run.GpuSlug.Trim().ToLowerInvariant();
            var gameSlug = run.GameSlug.Trim().ToLowerInvariant();

            entities.Add(new BenchmarkRun
            {
                GpuId = gpusBySlug[gpuSlug].Id,
                GameId = gamesBySlug[gameSlug].Id,
                Video = video,
                Resolution = run.Resolution,
                Preset = run.Preset,
                UpscalerTech = run.UpscalerTech,
                UpscalerMode = run.UpscalerMode,
                FrameGenMode = run.FrameGenMode,
                RtLevel = run.RtLevel,
                AvgFps = run.AvgFps,
                Low1Pct = run.Low1Pct,
                SourceType = run.SourceType,
                WarningFlag = NormalizeOptional(run.WarningFlag),
                TimestampSec = run.TimestampSec
            });
        }

        return entities;
    }

    private async Task EvictBenchmarkCachesAsync(CancellationToken ct)
    {
        await cacheStore.EvictByTagAsync(CacheTags.Compare, ct);
        await cacheStore.EvictByTagAsync(CacheTags.Games, ct);
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
