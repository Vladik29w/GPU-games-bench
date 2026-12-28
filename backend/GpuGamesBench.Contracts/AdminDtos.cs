namespace GpuGamesBench.Contracts;

public sealed record VideoExistsResponseDto(bool Exists);

public sealed record IngestRequestDto(
    IngestVideoDto Video,
    IReadOnlyList<IngestBenchmarkRunDto> Runs,
    bool ReplaceExisting = false
);

public sealed record IngestVideoDto(
    string YoutubeVideoId,
    string ChannelName,
    string Title,
    string? TestCpu,
    DateOnly PublishedAt
);

public sealed record IngestBenchmarkRunDto(
    string GpuSlug,
    string GameSlug,
    string GameTitle,
    short? GameReleaseYear,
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
    int TimestampSec
);

public sealed record IngestResponseDto(
    int VideoId,
    string YoutubeVideoId,
    int InsertedRunsCount,
    bool ReplacedExisting
);

public sealed record UpsertGpuRequestDto(
    string Name,
    GpuVendor Vendor,
    short VramGb,
    MemoryType? MemoryType = null,
    short? BusWidthBit = null,
    short? BoostClockMhz = null,
    short? TdpW = null
);
