using GpuGamesBench.Cli.Models;
using Microsoft.Extensions.Configuration;

namespace GpuGamesBench.Cli;

public sealed class CliConfig
{
    public ApiOptions Api { get; init; } = new();
    public string RejectedCachePath { get; set; } = "rejected-videos.json";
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
        Api.BaseUrl = OrDefault(Api.BaseUrl, "http://localhost:5136").TrimEnd('/');
        Api.AdminSecret = EnvOverride("BENCH_ADMIN_SECRET", OrDefault(Api.AdminSecret, "dev-admin-secret"));
        RejectedCachePath = EnvOverride("BENCH_REJECTED_CACHE", OrDefault(RejectedCachePath, "rejected-videos.json"));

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
