using GpuGamesBench.Cli.Models;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Services;

public interface IBenchmarkAnalyzer
{
    string ProviderName { get; }
    string ModelName { get; }
    int TailWindowSec { get; }
    bool AllowFullVideoFallback { get; }
    int MaxFullVideoDurationSec { get; }
    GeminiUsageStats SessionUsage { get; }

    Task<GeminiExtractionDto> AnalyzeVideoAsync(
        YouTubeVideoMetadata video,
        IReadOnlyList<VideoChapter> chapters,
        IReadOnlyList<GpuDto> knownGpus,
        IReadOnlyList<GameDto> knownGames,
        string? gpuHintSlug = null,
        CancellationToken ct = default);
}
