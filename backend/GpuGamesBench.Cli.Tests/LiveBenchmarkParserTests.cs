using GpuGamesBench.Cli.Services;
using GpuGamesBench.Contracts;
using Xunit;
using Xunit.Abstractions;

namespace GpuGamesBench.Cli.Tests;

public sealed class LiveBenchmarkParserTests(ITestOutputHelper output)
{
    // Real Testing Games video: "GeForce RTX 4070 12GB - Test in 10 Games | 1080p | 1440p | 4K |"
    private const string RealBenchmarkVideoUrl = "https://www.youtube.com/watch?v=zLF-lQUtGIc";

    [Fact(Skip = "Live API test: set YOUTUBE_API_KEY and GEMINI_API_KEY, then remove Skip to run.")]
    public async Task ParseFirstChapter_RealRtx4070Video_ExtractsValidBenchmarkRun()
    {
        var config = CliConfig.Load();
        Assert.False(string.IsNullOrWhiteSpace(config.YouTube.ApiKey), "Set YOUTUBE_API_KEY first.");
        Assert.False(string.IsNullOrWhiteSpace(config.Gemini.ApiKey), "Set GEMINI_API_KEY first.");

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        var youtube = new YouTubeService(http, config.YouTube);
        var gemini = new GeminiClient(http, config.Gemini);

        var videoId = YouTubeService.ExtractVideoId(RealBenchmarkVideoUrl)!;
        var metadata = await youtube.GetVideoMetadataAsync(videoId);
        var chapters = ChapterParser.Parse(metadata.Description, metadata.DurationSec);

        Assert.NotEmpty(chapters);

        // Analyze only the first gameplay chapter (Cyberpunk 2077 1080p) to keep the smoke test fast & cheap
        var firstChapter = chapters.Take(1).ToList();
        var knownGpus = new List<GpuDto>
        {
            new("rtx-4070-12gb", "GeForce RTX 4070", GpuVendor.Nvidia, 12, MemoryType.Gddr6X, 192, 2475, 200)
        };
        var knownGames = new List<GameDto>
        {
            new("cyberpunk-2077", "Cyberpunk 2077", 2020)
        };

        var extraction = await gemini.AnalyzeVideoAsync(metadata, firstChapter, knownGpus, knownGames, "rtx-4070-12gb");
        var validation = BenchmarkValidator.Validate(extraction, knownGpus, knownGames, "rtx-4070-12gb");

        output.WriteLine($"Video: {metadata.Title} ({metadata.ChannelName})");
        output.WriteLine($"CPU:   {validation.TestCpu}");
        foreach (var run in validation.Runs)
        {
            output.WriteLine($"Run:   {run.GpuSlug} | {run.GameTitle} | {run.Resolution.ToWire()} {run.Preset.ToWire()} | {run.AvgFps} AVG / {run.Low1Pct?.ToString() ?? "—"} 1% Low (@{run.TimestampSec}s)");
        }

        Assert.True(validation.IsValid, validation.RejectReason);
        Assert.NotEmpty(validation.Runs);
        Assert.All(validation.Runs, r => Assert.Equal("rtx-4070-12gb", r.GpuSlug));
    }
}
