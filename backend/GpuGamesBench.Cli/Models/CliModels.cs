using System.Text.Json.Serialization;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Models;

public sealed record YouTubeVideoMetadata(
    string VideoId,
    string Title,
    string ChannelName,
    DateOnly PublishedAt,
    string Description,
    int DurationSec);

public sealed record YouTubeSearchResult(
    string VideoId,
    string Title,
    string ChannelName,
    DateOnly PublishedAt,
    bool IsWhitelistedChannel);

public sealed record VideoChapter(
    string Title,
    int StartSec,
    int EndSec,
    int FullStartSec = -1,
    int FullEndSec = -1)
{
    public int EffectiveFullStartSec => FullStartSec >= 0 ? FullStartSec : StartSec;
    public int EffectiveFullEndSec => FullEndSec >= 0 ? FullEndSec : EndSec;
}

public sealed record GeminiUsageStats(
    int PromptTokens = 0,
    int CachedTokens = 0,
    int CandidatesTokens = 0,
    int ThoughtTokens = 0,
    int ToolUsePromptTokens = 0,
    int TotalTokens = 0,
    string? FinishReason = null,
    int RequestCount = 0,
    int ImageTokens = 0)
{
    public static GeminiUsageStats Empty { get; } = new();

    public int UncachedInputTokens => Math.Max(0, PromptTokens - CachedTokens);

    // Some Gemini endpoints already include thoughtsTokenCount inside candidatesTokenCount;
    // OpenAI Responses API also includes reasoning_tokens inside output_tokens;
    // detect that via totalTokenCount to avoid double-counting.
    public int BillableOutputTokens =>
        TotalTokens > 0 && PromptTokens + ToolUsePromptTokens + CandidatesTokens == TotalTokens
            ? CandidatesTokens
            : CandidatesTokens + ThoughtTokens;

    public bool HasTokens =>
        PromptTokens > 0 || CandidatesTokens > 0 || ThoughtTokens > 0 || TotalTokens > 0;

    public GeminiUsageStats Add(GeminiUsageStats? other) =>
        other is null
            ? this
            : new GeminiUsageStats(
                PromptTokens + other.PromptTokens,
                CachedTokens + other.CachedTokens,
                CandidatesTokens + other.CandidatesTokens,
                ThoughtTokens + other.ThoughtTokens,
                ToolUsePromptTokens + other.ToolUsePromptTokens,
                TotalTokens + other.TotalTokens,
                other.FinishReason ?? FinishReason,
                RequestCount + other.RequestCount,
                ImageTokens + other.ImageTokens);
}

public sealed record GeminiExtractionDto
{
    [JsonPropertyName("is_valid_benchmark")] public bool IsValidBenchmark { get; init; }
    [JsonPropertyName("reject_reason")] public string? RejectReason { get; init; }
    [JsonPropertyName("test_cpu")] public string? TestCpu { get; init; }
    [JsonPropertyName("runs")] public List<GeminiBenchmarkRunDto> Runs { get; init; } = [];
    [JsonIgnore] public GeminiUsageStats? Usage { get; init; }
}

public sealed record GeminiBenchmarkRunDto
{
    [JsonPropertyName("gpu_slug")] public string? GpuSlug { get; init; }
    [JsonPropertyName("game_slug")] public string? GameSlug { get; init; }
    [JsonPropertyName("game_title")] public string? GameTitle { get; init; }
    [JsonPropertyName("game_release_year")] public int? GameReleaseYear { get; init; }
    [JsonPropertyName("resolution")] public string? Resolution { get; init; }
    [JsonPropertyName("preset")] public string? Preset { get; init; }
    [JsonPropertyName("upscaler_tech")] public string? UpscalerTech { get; init; }
    [JsonPropertyName("upscaler_mode")] public string? UpscalerMode { get; init; }
    [JsonPropertyName("frame_gen_mode")] public string? FrameGenMode { get; init; }
    [JsonPropertyName("rt_level")] public string? RtLevel { get; init; }
    [JsonPropertyName("avg_fps")] public int AvgFps { get; init; }
    [JsonPropertyName("low_1pct")] public int? Low1Pct { get; init; }
    [JsonPropertyName("live_fps")] public int? LiveFps { get; init; }
    [JsonPropertyName("source_type")] public string? SourceType { get; init; }
    [JsonPropertyName("is_menu_or_settings_visible")] public bool? IsMenuOrSettingsVisible { get; init; }
    [JsonPropertyName("scene_type")] public string? SceneType { get; init; }
    [JsonPropertyName("is_cpu_bottlenecked")] public bool IsCpuBottlenecked { get; init; }
    [JsonPropertyName("warning_flag")] public string? WarningFlag { get; init; }
    [JsonPropertyName("timestamp_sec")] public int TimestampSec { get; init; }
}

public sealed record ValidationResult(
    bool IsValid,
    string? RejectReason,
    string? TestCpu,
    IReadOnlyList<IngestBenchmarkRunDto> Runs,
    IReadOnlyList<string> Warnings);

public sealed record BatchVideoEntry(string VideoId, string? GpuHintSlug);

public sealed record BatchListParseResult(
    IReadOnlyList<BatchVideoEntry> Entries,
    IReadOnlyList<string> Warnings);

public sealed record GeminiBatchItem(string Key, object Request);

public sealed record GeminiBatchItemResult(
    string Key,
    GeminiExtractionDto? Extraction,
    string? Error,
    GeminiUsageStats? Usage = null);

public sealed record GeminiBatchStatus(
    string Name,
    string State,
    bool Done,
    string? ErrorMessage,
    IReadOnlyList<GeminiBatchItemResult> Results);

public sealed record BatchManifestRequest(
    string Key,
    string VideoId,
    IReadOnlyList<VideoChapter> Chapters);

public sealed record BatchManifestVideo(
    string VideoId,
    string ChannelName,
    string Title,
    DateOnly PublishedAt,
    string? GpuHintSlug);

public sealed record BatchJobManifest(
    string BatchName,
    string Model,
    bool Force,
    DateTimeOffset CreatedAt,
    IReadOnlyList<BatchManifestVideo> Videos,
    IReadOnlyList<BatchManifestRequest> Requests);
