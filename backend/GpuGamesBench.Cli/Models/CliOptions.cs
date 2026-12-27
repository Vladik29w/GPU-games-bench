namespace GpuGamesBench.Cli.Models;

public sealed class ApiOptions
{
    public string BaseUrl { get; set; } = "http://localhost:5136";
    public string AdminSecret { get; set; } = "dev-admin-secret";
}

public sealed class GeminiOptions
{
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "gemini-3.8-flash";
    public string ThinkingLevel { get; set; } = "LOW";
    public int MaxOutputTokens { get; set; } = 6144;
    public int ClipsPerRequest { get; set; } = 10;
    public int TailWindowSec { get; set; } = 6;
    public double VideoFps { get; set; } = 0.5;
    public bool AllowFullVideoFallback { get; set; }
    public int MaxFullVideoDurationSec { get; set; } = 1200;
    public int MaxDescriptionChars { get; set; } = 500;
    public int RequestsPerMinute { get; set; } = 10;
    public int BatchPollIntervalSeconds { get; set; } = 15;
}

public sealed class AzureOpenAiOptions
{
    public string Endpoint { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Deployment { get; set; } = "gpt-6-luna";
    public string ReasoningEffort { get; set; } = "low";
    public string ImageDetail { get; set; } = "high";
    public int MaxOutputTokens { get; set; } = 4096;
    public int ClipsPerRequest { get; set; } = 6;
    public int TailWindowSec { get; set; } = 6;
    public bool AllowFullVideoFallback { get; set; }
    public int MaxFullVideoDurationSec { get; set; } = 1200;
    public int MaxDescriptionChars { get; set; } = 500;
    public int RequestsPerMinute { get; set; } = 30;
}

public sealed class FrameExtractionOptions
{
    public string YtDlpPath { get; set; } = "yt-dlp";
    public string FfmpegPath { get; set; } = "ffmpeg";
    public string JsRuntime { get; set; } = "";
    public int FramesPerChapter { get; set; } = 3;
    public int FrameIntervalSec { get; set; } = 2;
    public int MaxFrameHeight { get; set; } = 720;
    public int JpegQuality { get; set; } = 4;
    public int MaxParallelChapters { get; set; } = 3;
    public int MaxFullVideoFrames { get; set; } = 24;
    public bool EnableMidpointFallback { get; set; } = true;
    public int FallbackFramesPerChapter { get; set; } = 2;
    public int MinFallbackChapterDurationSec { get; set; } = 15;
    public string CookiesFromBrowser { get; set; } = "";
    public bool KeepTempFrames { get; set; }
    public string TempDirectory { get; set; } = "";
    public int ProcessTimeoutSeconds { get; set; } = 90;
}

public sealed class YouTubeOptions
{
    public static readonly string[] DefaultChannelWhitelist =
    [
        "Testing Games", "Benchmark", "zWORMz Gaming", "Ancient Gameplays",
        "Hardware Unboxed", "Daniel Owen", "RandomGaminginHD", "FPSTest"
    ];

    public string ApiKey { get; set; } = "";
    public List<string> ChannelWhitelist { get; set; } = [];
}
