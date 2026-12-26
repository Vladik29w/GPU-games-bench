namespace GpuGamesBench.Contracts;

public sealed record GpuDto(
    string Slug,
    string Name,
    GpuVendor Vendor,
    short VramGb,
    MemoryType? MemoryType,
    short? BusWidthBit,
    short? BoostClockMhz,
    short? TdpW
);

public sealed record GameDto(
    string Slug,
    string Title,
    short? ReleaseYear
);

public sealed record CompareResponseDto(
    IReadOnlyList<GpuDto> Gpus,
    AvailableFiltersDto AvailableFilters,
    IReadOnlyList<CompareRowDto> Rows
);

public sealed record AvailableFiltersDto(
    IReadOnlyList<Resolution> Resolutions,
    IReadOnlyList<GraphicsPreset> Presets,
    IReadOnlyList<UpscalerMode> UpscalerModes,
    IReadOnlyList<RtLevel> RtLevels,
    IReadOnlyList<FrameGenMode> FrameGenModes
);

public sealed record CompareRowDto(
    string GameSlug,
    string GameTitle,
    Resolution Resolution,
    GraphicsPreset Preset,
    UpscalerMode UpscalerMode,
    RtLevel RtLevel,
    FrameGenMode FrameGenMode,
    short BestAvgFps,
    IReadOnlyDictionary<string, BenchmarkCellDto?> ResultsByGpu
);

public sealed record BenchmarkCellDto(
    short AvgFps,
    short? Low1Pct,
    UpscalerTech UpscalerTech,
    string YoutubeUrl,
    int TimestampSec,
    string ChannelName,
    DateOnly PublishedAt,
    BenchmarkSourceType SourceType,
    string? TestCpu,
    string? WarningFlag,
    UpscalerMode? UpscalerMode = null
);
