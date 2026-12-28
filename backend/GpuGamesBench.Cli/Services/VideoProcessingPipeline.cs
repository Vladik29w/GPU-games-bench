using GpuGamesBench.Cli.Models;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Services;

public enum VideoProcessOutcome
{
    Ingested,
    Skipped,
    Rejected
}

public sealed record CatalogSnapshot(IReadOnlyList<GpuDto> Gpus, IReadOnlyList<GameDto> Games);

public sealed record VideoProcessOptions(bool Force, bool DryRun, bool AllowFullVideo)
{
    public static VideoProcessOptions FromCli(Dictionary<string, string?> opts, IBenchmarkAnalyzer analyzer) => new(
        Force: opts.ContainsKey("force"),
        DryRun: opts.ContainsKey("dry-run"),
        AllowFullVideo: analyzer.AllowFullVideoFallback || opts.ContainsKey("allow-full-video"));

    public static VideoProcessOptions FromCli(Dictionary<string, string?> opts, GeminiOptions geminiOptions) => new(
        Force: opts.ContainsKey("force"),
        DryRun: opts.ContainsKey("dry-run"),
        AllowFullVideo: geminiOptions.AllowFullVideoFallback || opts.ContainsKey("allow-full-video"));
}

public sealed record PreparedVideo(YouTubeVideoMetadata Metadata, IReadOnlyList<VideoChapter> Chapters);

public sealed class VideoProcessingPipeline(
    IBenchmarkAnalyzer analyzer,
    BackendApiClient api,
    YouTubeService youtube,
    RejectedVideoStore rejectedStore,
    GeminiClient? geminiBatchClient = null,
    GeminiOptions? geminiOptions = null)
{
    public IBenchmarkAnalyzer Analyzer => analyzer;
    public GeminiClient? Gemini => geminiBatchClient;
    public GeminiOptions? GeminiOptions => geminiOptions;

    public async Task<CatalogSnapshot> LoadCatalogAsync(CancellationToken ct = default)
    {
        var gpusTask = api.GetGpusAsync(ct);
        var gamesTask = api.GetGamesAsync(ct);
        await Task.WhenAll(gpusTask, gamesTask);
        return new CatalogSnapshot(gpusTask.Result, gamesTask.Result);
    }

    public async Task<PreparedVideo?> TryPrepareVideoAsync(
        string videoId,
        VideoProcessOptions options,
        bool logMetadataSummary = true,
        CancellationToken ct = default)
    {
        if (!options.Force && await api.VideoExistsAsync(videoId, ct))
        {
            Console.WriteLine($"  Skipped '{videoId}': already in DB (use --force to re-parse).");
            return null;
        }

        if (!options.Force && rejectedStore.TryGet(videoId, out var rejEntry) && rejEntry is not null)
        {
            Console.WriteLine($"  Skipped '{videoId}': previously rejected ({rejEntry.Reason}; use --force to retry).");
            return null;
        }

        var meta = await youtube.GetVideoMetadataAsync(videoId, ct);
        var chapters = ChapterParser.Parse(meta.Description, meta.DurationSec, analyzer.TailWindowSec);

        if (logMetadataSummary)
        {
            Console.WriteLine($"  {meta.Title} ({meta.ChannelName}, {meta.PublishedAt:yyyy-MM-dd}, {chapters.Count} chapter(s), {meta.DurationSec}s)");
        }

        if (!CanAnalyzeChapters(meta, chapters.Count, options.AllowFullVideo, analyzer.MaxFullVideoDurationSec, out var skipReason))
        {
            Console.WriteLine($"  Skipped '{videoId}': {skipReason}");
            return null;
        }

        return new PreparedVideo(meta, chapters);
    }

    public async Task<VideoProcessOutcome> ProcessVideoAsync(
        string videoId,
        string? gpuHint,
        VideoProcessOptions options,
        CatalogSnapshot catalog,
        CancellationToken ct = default)
    {
        var prepared = await TryPrepareVideoAsync(videoId, options, logMetadataSummary: true, ct);
        if (prepared is null)
        {
            return VideoProcessOutcome.Skipped;
        }

        var extraction = await analyzer.AnalyzeVideoAsync(prepared.Metadata, prepared.Chapters, catalog.Gpus, catalog.Games, gpuHint, ct);
        if (extraction.Usage is { HasTokens: true } usage)
        {
            Console.WriteLine($"  Video usage: {ConsoleOutput.FormatUsage(usage, includeFinishReason: false)}");
        }

        var videoInfo = new IngestVideoDto(
            prepared.Metadata.VideoId,
            BenchmarkValidator.Truncate(prepared.Metadata.ChannelName, 120),
            BenchmarkValidator.Truncate(prepared.Metadata.Title, 300),
            null,
            prepared.Metadata.PublishedAt);

        return await ValidateAndIngestAsync(videoInfo, extraction, catalog, gpuHint, options, ct);
    }

    public async Task<VideoProcessOutcome> ValidateAndIngestAsync(
        IngestVideoDto videoInfo,
        GeminiExtractionDto extraction,
        CatalogSnapshot catalog,
        string? gpuHint,
        VideoProcessOptions options,
        CancellationToken ct = default)
    {
        var validation = BenchmarkValidator.Validate(extraction, catalog.Gpus, catalog.Games, gpuHint);
        foreach (var w in validation.Warnings) Console.WriteLine($"  [warn] {w}");

        if (!validation.IsValid)
        {
            var reason = validation.RejectReason ?? "No valid benchmark runs found.";
            Console.WriteLine($"  Rejected '{videoInfo.YoutubeVideoId}': {reason}");
            if (!options.DryRun) rejectedStore.MarkRejected(videoInfo.YoutubeVideoId, reason);
            return VideoProcessOutcome.Rejected;
        }

        var request = new IngestRequestDto(
            videoInfo with { TestCpu = validation.TestCpu },
            validation.Runs,
            options.Force);

        if (options.DryRun)
        {
            ConsoleOutput.PrintDryRunPreview(request);
            return VideoProcessOutcome.Ingested;
        }

        var response = await api.IngestAsync(request, ct);
        rejectedStore.Remove(videoInfo.YoutubeVideoId);
        Console.WriteLine($"  Ingested '{response.YoutubeVideoId}' (id={response.VideoId}, runs={response.InsertedRunsCount}, replaced={response.ReplacedExisting}).");
        return VideoProcessOutcome.Ingested;
    }

    public static bool CanAnalyzeChapters(
        YouTubeVideoMetadata meta,
        int chapterCount,
        bool allowFullVideo,
        int maxFullVideoDurationSec,
        out string skipReason)
    {
        if (chapterCount > 0)
        {
            skipReason = "";
            return true;
        }

        if (!allowFullVideo)
        {
            skipReason = "no benchmark chapters found (skipping to avoid full-video token spend; pass --allow-full-video to override).";
            return false;
        }

        if (maxFullVideoDurationSec > 0 && meta.DurationSec > maxFullVideoDurationSec)
        {
            skipReason = $"no chapters found and duration {meta.DurationSec}s exceeds MaxFullVideoDurationSec ({maxFullVideoDurationSec}s).";
            return false;
        }

        skipReason = "";
        return true;
    }
}
