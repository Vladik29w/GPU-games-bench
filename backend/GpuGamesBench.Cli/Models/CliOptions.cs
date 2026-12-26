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
