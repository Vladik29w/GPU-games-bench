using GpuGamesBench.Cli.Models;
using GpuGamesBench.Cli.Services;
using GpuGamesBench.Contracts;
using Xunit;

namespace GpuGamesBench.Cli.Tests;

public sealed class BenchmarkValidatorTests
{
    private static readonly List<GpuDto> KnownGpus =
    [
        new("rtx-4070-12gb", "GeForce RTX 4070", GpuVendor.Nvidia, 12, MemoryType.Gddr6X, 192, 2475, 200),
        new("rx-7800-xt-16gb", "Radeon RX 7800 XT", GpuVendor.Amd, 16, MemoryType.Gddr6, 256, 2430, 263)
    ];

    private static readonly List<GameDto> KnownGames =
    [
        new("cyberpunk-2077", "Cyberpunk 2077", 2020)
    ];

    [Fact]
    public void Validate_AcceptsValidRunAndFiltersInvalidOnes()
    {
        var extraction = new GeminiExtractionDto
        {
            IsValidBenchmark = true,
            TestCpu = "Core i9-13900K",
            Runs =
            [
                // Valid gameplay run
                new()
                {
                    GpuSlug = "rtx-4070-12gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "1440p", Preset = "ultra", UpscalerTech = "native", UpscalerMode = "native",
                    FrameGenMode = "off", RtLevel = "off", AvgFps = 81, Low1Pct = 65,
                    SourceType = "overlay", SceneType = "gameplay", IsCpuBottlenecked = false, TimestampSec = 50
                },
                // Dropped: menu scene
                new()
                {
                    GpuSlug = "rtx-4070-12gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "1080p", Preset = "ultra", UpscalerTech = "native", UpscalerMode = "native",
                    FrameGenMode = "off", RtLevel = "off", AvgFps = 30, Low1Pct = 30,
                    SourceType = "overlay", SceneType = "menu", IsCpuBottlenecked = false, TimestampSec = 6
                },
                // Dropped: laptop GPU
                new()
                {
                    GpuSlug = "rtx-4070-laptop", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "1080p", Preset = "ultra", UpscalerTech = "native", UpscalerMode = "native",
                    FrameGenMode = "off", RtLevel = "off", AvgFps = 70, Low1Pct = 55,
                    SourceType = "overlay", SceneType = "gameplay", IsCpuBottlenecked = false, TimestampSec = 10
                }
            ]
        };

        var result = BenchmarkValidator.Validate(extraction, KnownGpus, KnownGames);

        Assert.True(result.IsValid);
        Assert.Equal("Core i9-13900K", result.TestCpu);
        var run = Assert.Single(result.Runs);
        Assert.Equal("rtx-4070-12gb", run.GpuSlug);
        Assert.Equal(Resolution.R1440p, run.Resolution);
        Assert.Equal(GraphicsPreset.Ultra, run.Preset);
        Assert.Equal(81, run.AvgFps);
        Assert.Equal((short)65, run.Low1Pct);
    }

    [Fact]
    public void Validate_DeduplicatesAndPrefersChartOverOverlay()
    {
        var extraction = new GeminiExtractionDto
        {
            IsValidBenchmark = true,
            Runs =
            [
                new()
                {
                    GpuSlug = "rtx-4070-12gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "4k", Preset = "ultra", UpscalerTech = "dlss", UpscalerMode = "quality",
                    FrameGenMode = "2x", RtLevel = "off", AvgFps = 62, Low1Pct = 50,
                    SourceType = "overlay", SceneType = "gameplay", IsCpuBottlenecked = false, TimestampSec = 114
                },
                new()
                {
                    GpuSlug = "rtx-4070-12gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "4k", Preset = "ultra", UpscalerTech = "dlss", UpscalerMode = "quality",
                    FrameGenMode = "2x", RtLevel = "off", AvgFps = 64, Low1Pct = 52,
                    SourceType = "chart", SceneType = "chart", IsCpuBottlenecked = false, TimestampSec = 130
                }
            ]
        };

        var result = BenchmarkValidator.Validate(extraction, KnownGpus, KnownGames);

        var run = Assert.Single(result.Runs);
        Assert.Equal(BenchmarkSourceType.Chart, run.SourceType);
        Assert.Equal(64, run.AvgFps);
    }

    [Fact]
    public void Validate_KeepsFrameGen4xAnd6xSeparate_AndNormalizesMfg6xWarningFlag()
    {
        var extraction = new GeminiExtractionDto
        {
            IsValidBenchmark = true,
            Runs =
            [
                new()
                {
                    GpuSlug = "rtx-4070-12gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "1080p", Preset = "ultra", UpscalerTech = "dlss", UpscalerMode = "quality",
                    FrameGenMode = "4x", RtLevel = "off", AvgFps = 260, Low1Pct = 55,
                    SourceType = "overlay", SceneType = "gameplay", IsCpuBottlenecked = false, TimestampSec = 810
                },
                new()
                {
                    GpuSlug = "rtx-4070-12gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "1080p", Preset = "ultra", UpscalerTech = "dlss", UpscalerMode = "quality",
                    FrameGenMode = "4x", RtLevel = "off", AvgFps = 371, Low1Pct = 56,
                    SourceType = "overlay", SceneType = "gameplay", IsCpuBottlenecked = false,
                    WarningFlag = "mfg_6x", TimestampSec = 889
                }
            ]
        };

        var result = BenchmarkValidator.Validate(extraction, KnownGpus, KnownGames);

        Assert.True(result.IsValid);
        Assert.Equal(2, result.Runs.Count);

        var run4x = Assert.Single(result.Runs, r => r.FrameGenMode == FrameGenMode.X4);
        Assert.Equal(260, run4x.AvgFps);

        var run6x = Assert.Single(result.Runs, r => r.FrameGenMode == FrameGenMode.X6);
        Assert.Equal(371, run6x.AvgFps);
        Assert.Null(run6x.WarningFlag);
    }

    [Fact]
    public void Validate_AcceptsXessUltraQualityMode()
    {
        var extraction = new GeminiExtractionDto
        {
            IsValidBenchmark = true,
            Runs =
            [
                new()
                {
                    GpuSlug = "rtx-4070-12gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "1440p", Preset = "ultra", UpscalerTech = "xess", UpscalerMode = "ultra_quality",
                    FrameGenMode = "off", RtLevel = "off", AvgFps = 72, Low1Pct = 58,
                    SourceType = "overlay", SceneType = "gameplay", IsCpuBottlenecked = false, TimestampSec = 100
                }
            ]
        };

        var result = BenchmarkValidator.Validate(extraction, KnownGpus, KnownGames);

        Assert.True(result.IsValid);
        var run = Assert.Single(result.Runs);
        Assert.Equal(UpscalerTech.Xess, run.UpscalerTech);
        Assert.Equal(UpscalerMode.UltraQuality, run.UpscalerMode);
        Assert.Equal("ultra_quality", run.UpscalerMode.ToWire());
    }

    [Fact]
    public void Validate_KeepsDistinctUpscalerTechsSeparate()
    {
        var extraction = new GeminiExtractionDto
        {
            IsValidBenchmark = true,
            Runs =
            [
                new()
                {
                    GpuSlug = "rx-7800-xt-16gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "1440p", Preset = "ultra", UpscalerTech = "fsr", UpscalerMode = "quality",
                    FrameGenMode = "off", RtLevel = "off", AvgFps = 68, Low1Pct = 51,
                    SourceType = "overlay", SceneType = "gameplay", IsCpuBottlenecked = false, TimestampSec = 700
                },
                new()
                {
                    GpuSlug = "rx-7800-xt-16gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                    Resolution = "1440p", Preset = "ultra", UpscalerTech = "xess", UpscalerMode = "quality",
                    FrameGenMode = "off", RtLevel = "off", AvgFps = 66, Low1Pct = 45,
                    SourceType = "overlay", SceneType = "gameplay", IsCpuBottlenecked = false, TimestampSec = 790
                }
            ]
        };

        var result = BenchmarkValidator.Validate(extraction, KnownGpus, KnownGames);

        Assert.True(result.IsValid);
        Assert.Equal(2, result.Runs.Count);
        Assert.Contains(result.Runs, r => r.UpscalerTech == UpscalerTech.Fsr && r.AvgFps == 68);
        Assert.Contains(result.Runs, r => r.UpscalerTech == UpscalerTech.Xess && r.AvgFps == 66);
    }

    [Fact]
    public void Validate_AcceptsTsrUpscalerTech()
    {
        var extraction = new GeminiExtractionDto
        {
            IsValidBenchmark = true,
            Runs =
            [
                new()
                {
                    GpuSlug = "rx-7800-xt-16gb", GameSlug = "silent-hill-townfall", GameTitle = "Silent Hill: Townfall",
                    Resolution = "1440p", Preset = "max", UpscalerTech = "tsr", UpscalerMode = "quality",
                    FrameGenMode = "off", RtLevel = "rt", AvgFps = 64, Low1Pct = 50,
                    SourceType = "overlay", SceneType = "gameplay", IsCpuBottlenecked = false, TimestampSec = 261
                }
            ]
        };

        var result = BenchmarkValidator.Validate(extraction, KnownGpus, KnownGames);

        Assert.True(result.IsValid);
        var run = Assert.Single(result.Runs);
        Assert.Equal(UpscalerTech.Tsr, run.UpscalerTech);
        Assert.Equal("tsr", run.UpscalerTech.ToWire());
    }
}
