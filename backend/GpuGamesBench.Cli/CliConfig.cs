using GpuGamesBench.Cli.Models;
using Microsoft.Extensions.Configuration;

namespace GpuGamesBench.Cli;

public sealed class CliConfig
{
    public string Provider { get; set; } = "AzureOpenAI";
    public ApiOptions Api { get; init; } = new();
    public string RejectedCachePath { get; set; } = "rejected-videos.json";
    public AzureOpenAiOptions AzureOpenAI { get; init; } = new();
    public FrameExtractionOptions Frames { get; init; } = new();
    public GeminiOptions Gemini { get; init; } = new();
    public YouTubeOptions YouTube { get; init; } = new();

    public static CliConfig Load()
    {
        var builder = new ConfigurationBuilder();
        AddJsonIfFound(builder, "appsettings.json");
        AddJsonIfFound(builder, "appsettings.Local.json");
        builder.AddUserSecrets<CliConfig>(optional: true);
        builder.AddEnvironmentVariables();

        var config = new CliConfig();
        builder.Build().Bind(config);
        config.Normalize();
        return config;
    }

    private void Normalize()
    {
        Provider = EnvOverride("BENCH_PROVIDER", OrDefault(Provider, "AzureOpenAI"));
        Api.BaseUrl = OrDefault(Api.BaseUrl, "http://localhost:5136").TrimEnd('/');
        Api.AdminSecret = EnvOverride("BENCH_ADMIN_SECRET", OrDefault(Api.AdminSecret, "dev-admin-secret"));
        RejectedCachePath = EnvOverride("BENCH_REJECTED_CACHE", OrDefault(RejectedCachePath, "rejected-videos.json"));

        AzureOpenAI.Endpoint = EnvOverride("AZURE_OPENAI_ENDPOINT", AzureOpenAI.Endpoint);
        AzureOpenAI.ApiKey = EnvOverride("AZURE_OPENAI_API_KEY", AzureOpenAI.ApiKey);
        AzureOpenAI.Deployment = EnvOverride("AZURE_OPENAI_DEPLOYMENT", OrDefault(AzureOpenAI.Deployment, "gpt-6-luna"));
        AzureOpenAI.ReasoningEffort = AzureOpenAI.ReasoningEffort?.Trim() ?? "";
        AzureOpenAI.ImageDetail = OrDefault(AzureOpenAI.ImageDetail, "high").ToLowerInvariant();
        AzureOpenAI.MaxOutputTokens = AzureOpenAI.MaxOutputTokens > 0 ? AzureOpenAI.MaxOutputTokens : 4096;
        AzureOpenAI.ClipsPerRequest = Math.Clamp(AzureOpenAI.ClipsPerRequest > 0 ? AzureOpenAI.ClipsPerRequest : 6, 1, 15);
        AzureOpenAI.TailWindowSec = Math.Clamp(AzureOpenAI.TailWindowSec > 0 ? AzureOpenAI.TailWindowSec : 6, 2, 30);
        AzureOpenAI.MaxFullVideoDurationSec = Math.Max(0, AzureOpenAI.MaxFullVideoDurationSec);
        AzureOpenAI.MaxDescriptionChars = Math.Max(0, AzureOpenAI.MaxDescriptionChars);
        AzureOpenAI.RequestsPerMinute = Math.Max(0, AzureOpenAI.RequestsPerMinute);

        Frames.YtDlpPath = EnvOverride("YTDLP_PATH", OrDefault(Frames.YtDlpPath, "yt-dlp"));
        Frames.FfmpegPath = EnvOverride("FFMPEG_PATH", OrDefault(Frames.FfmpegPath, "ffmpeg"));
        Frames.JsRuntime = Frames.JsRuntime?.Trim() ?? "";
        Frames.FramesPerChapter = Math.Clamp(Frames.FramesPerChapter > 0 ? Frames.FramesPerChapter : 3, 1, 15);
        Frames.FrameIntervalSec = Math.Clamp(Frames.FrameIntervalSec > 0 ? Frames.FrameIntervalSec : 2, 1, 10);
        Frames.MaxFrameHeight = Math.Clamp(Frames.MaxFrameHeight > 0 ? Frames.MaxFrameHeight : 720, 360, 2160);
        Frames.JpegQuality = Math.Clamp(Frames.JpegQuality > 0 ? Frames.JpegQuality : 4, 2, 31);
        Frames.MaxParallelChapters = Math.Clamp(Frames.MaxParallelChapters > 0 ? Frames.MaxParallelChapters : 3, 1, 8);
        Frames.MaxFullVideoFrames = Math.Clamp(Frames.MaxFullVideoFrames > 0 ? Frames.MaxFullVideoFrames : 24, 1, 100);
        Frames.FallbackFramesPerChapter = Math.Clamp(Frames.FallbackFramesPerChapter > 0 ? Frames.FallbackFramesPerChapter : 2, 1, 5);
        Frames.MinFallbackChapterDurationSec = Math.Max(5, Frames.MinFallbackChapterDurationSec);
        Frames.CookiesFromBrowser = EnvOverride("YTDLP_COOKIES_FROM_BROWSER", Frames.CookiesFromBrowser);
        Frames.TempDirectory = Frames.TempDirectory?.Trim() ?? "";
        Frames.ProcessTimeoutSeconds = Math.Clamp(Frames.ProcessTimeoutSeconds > 0 ? Frames.ProcessTimeoutSeconds : 90, 15, 600);

        // Ensure the chapter tail window is always wide enough to fit the requested frame samples.
        var requiredTailSec = Frames.FramesPerChapter * Frames.FrameIntervalSec;
        if (AzureOpenAI.TailWindowSec < requiredTailSec)
        {
            AzureOpenAI.TailWindowSec = requiredTailSec;
        }

        Gemini.ApiKey = EnvOverride("GEMINI_API_KEY", Gemini.ApiKey);
        Gemini.Model = OrDefault(Gemini.Model, "gemini-3.8-flash");
        Gemini.ThinkingLevel = OrDefault(Gemini.ThinkingLevel, "LOW");
        Gemini.MaxOutputTokens = Gemini.MaxOutputTokens > 0 ? Gemini.MaxOutputTokens : 6144;
        Gemini.ClipsPerRequest = Math.Clamp(Gemini.ClipsPerRequest > 0 ? Gemini.ClipsPerRequest : 10, 1, 10);
        Gemini.TailWindowSec = Math.Clamp(Gemini.TailWindowSec > 0 ? Gemini.TailWindowSec : 6, 2, 30);
        Gemini.VideoFps = Gemini.VideoFps > 0 ? Gemini.VideoFps : 0.5;
        Gemini.MaxFullVideoDurationSec = Math.Max(0, Gemini.MaxFullVideoDurationSec);
        Gemini.MaxDescriptionChars = Math.Max(0, Gemini.MaxDescriptionChars);
        Gemini.RequestsPerMinute = Math.Max(0, Gemini.RequestsPerMinute);
        Gemini.BatchPollIntervalSeconds = Math.Max(5, Gemini.BatchPollIntervalSeconds);

        YouTube.ApiKey = EnvOverride("YOUTUBE_API_KEY", YouTube.ApiKey);
        if (YouTube.ChannelWhitelist.Count == 0)
        {
            YouTube.ChannelWhitelist.AddRange(YouTubeOptions.DefaultChannelWhitelist);
        }
    }

    private static void AddJsonIfFound(IConfigurationBuilder builder, string fileName)
    {
        var path = ResolveConfigPath(fileName);
        if (path is not null)
        {
            builder.AddJsonFile(path, optional: true, reloadOnChange: false);
        }
    }

    private static string? ResolveConfigPath(string fileName)
    {
        var cwdPath = Path.Combine(Directory.GetCurrentDirectory(), fileName);
        if (File.Exists(cwdPath)) return cwdPath;

        var baseDirPath = Path.Combine(AppContext.BaseDirectory, fileName);
        return File.Exists(baseDirPath) ? baseDirPath : null;
    }

    private static string EnvOverride(string envVar, string current)
    {
        var env = Environment.GetEnvironmentVariable(envVar);
        return string.IsNullOrWhiteSpace(env) ? current.Trim() : env.Trim();
    }

    private static string OrDefault(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}
