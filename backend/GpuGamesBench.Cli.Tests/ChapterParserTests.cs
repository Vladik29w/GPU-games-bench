using GpuGamesBench.Cli.Services;
using Xunit;

namespace GpuGamesBench.Cli.Tests;

public sealed class ChapterParserTests
{
    // Real description from "GeForce RTX 4070 12GB - Test in 10 Games" (Testing Games)
    // https://www.youtube.com/watch?v=zLF-lQUtGIc (duration PT23M40S = 1420s)
    private const string TestingGamesRtx4070Description = """
        GeForce RTX 4070 12GB + i9 13900K l 1080p l 1440p l 4K l

        Ad - 0:00
        Games :
        CYBERPUNK 2077 l 1080p l - 0:06 -  https://gvo.deals/TestingGamesCP2077
        CYBERPUNK 2077 l 1440p l - 0:50
        CYBERPUNK 2077 l 4K l - 1:17
        CYBERPUNK 2077 l 4K l DLSS 3 - 1:54
        Red Dead Redemption 2 l 1080p l - 4:49 - https://gvo.deals/TestingGamesRDR2
        Red Dead Redemption 2 l 1440p l - 5:40
        Red Dead Redemption 2 l 4K l - 6:24
        """;

    [Fact]
    public void ParseIsoDuration_ParsesRealVideoDuration()
    {
        Assert.Equal(1420, ChapterParser.ParseIsoDuration("PT23M40S"));
        Assert.Equal(0, ChapterParser.ParseIsoDuration("invalid"));
    }

    [Fact]
    public void Parse_RealTestingGamesDescription_FiltersAdAndParsesAffiliateLinks()
    {
        var chapters = ChapterParser.Parse(TestingGamesRtx4070Description, videoDurationSec: 1420);

        Assert.Equal(7, chapters.Count);
        Assert.DoesNotContain(chapters, c => c.Title.Equals("Ad", StringComparison.OrdinalIgnoreCase));

        // First gameplay chapter runs 0:06..0:50 -> tail window with 3s buffer is 37s..47s (10s)
        Assert.Equal("CYBERPUNK 2077 l 1080p l", chapters[0].Title);
        Assert.Equal(37, chapters[0].StartSec);
        Assert.Equal(47, chapters[0].EndSec);

        // RDR 2 1080p runs 4:49 (289s)..5:40 (340s) -> tail window with 3s buffer is 327s..337s (10s)
        Assert.Equal("Red Dead Redemption 2 l 1080p l", chapters[4].Title);
        Assert.Equal(327, chapters[4].StartSec);
        Assert.Equal(337, chapters[4].EndSec);
    }

    [Fact]
    public void Parse_ShortChapters_HandlesBufferGracefully()
    {
        const string description = """
            0:00 Intro
            0:10 Short 8s Game
            0:18 Tiny 4s Game
            0:22 Final Game
            """;

        var chapters = ChapterParser.Parse(description, videoDurationSec: 60);

        Assert.Equal(3, chapters.Count);
        // 10..18 (len 8 > 4): windowEnd = 15, windowStart = 10
        Assert.Equal(10, chapters[0].StartSec);
        Assert.Equal(15, chapters[0].EndSec);
        // 18..22 (len 4 <= 4): preserve full 4s
        Assert.Equal(18, chapters[1].StartSec);
        Assert.Equal(22, chapters[1].EndSec);
        // 22..60 (len 38): tail 47..57
        Assert.Equal(47, chapters[2].StartSec);
        Assert.Equal(57, chapters[2].EndSec);
    }

    [Fact]
    public void Parse_UnsupportedResolutions_FiltersOutAndKeepsSupportedAndResolutionLess()
    {
        const string description = """
            0:00 Intro
            0:20 Cyberpunk 2077 1080p Ultra
            1:00 Cyberpunk 2077 2K Ultra
            1:40 Cyberpunk 2077 1440p RT Overdrive
            2:20 Cyberpunk 2077 4K DLSS
            3:00 Cyberpunk 2077 8K Native
            3:40 Cyberpunk 2077 4320p
            4:20 Alan Wake 2 720p Low
            5:00 Starfield 900p Medium
            5:40 Red Dead Redemption 2 3440x1440 Ultrawide
            6:20 Forza Horizon 5 5120x1440 32:9
            7:00 Doom Eternal 21:9
            7:40 Control 5K
            8:20 Metro Exodus 6K
            9:00 God of War Ragnarok
            """;

        var chapters = ChapterParser.Parse(description, videoDurationSec: 600);

        Assert.Equal(
            [
                "Cyberpunk 2077 1080p Ultra",
                "Cyberpunk 2077 2K Ultra",
                "Cyberpunk 2077 1440p RT Overdrive",
                "Cyberpunk 2077 4K DLSS",
                "God of War Ragnarok"
            ],
            chapters.Select(c => c.Title).ToArray());
    }

    [Fact]
    public void Parse_CircleBulletTimecodes_ParsesAllMxBenchmarkPcChapters()
    {
        const string description = """
            Timecodes:
            ○ 0:00 - 4K DLSS 4.5 Quality, DLSS FG Off, Ray Tracing Off
            ○ 1:18 - 4K DLSS 4.5 Performance, DLSS FG Off, Ray Tracing Off
            ● 2:32 - 4K DLSS 4.5 Performance, DLSS FG 2X, Ray Tracing Off
            ▸ 3:44 - 1440p DLAA, DLSS FG Off, Ray Tracing Off
            🔥 [4:10] 1080p Ultra
            """;

        var chapters = ChapterParser.Parse(description, videoDurationSec: 300, tailWindowSec: 6);

        Assert.Equal(5, chapters.Count);
        Assert.Equal("4K DLSS 4.5 Quality, DLSS FG Off, Ray Tracing Off", chapters[0].Title);
        Assert.Equal(69, chapters[0].StartSec);
        Assert.Equal(75, chapters[0].EndSec);
        Assert.Equal("1440p DLAA, DLSS FG Off, Ray Tracing Off", chapters[3].Title);
        Assert.Equal("1080p Ultra", chapters[4].Title);
    }

    [Fact]
    public void Parse_FiltersFpsLockAndNonGameplayShowcaseChapters()
    {
        const string description = """
            0:00 PC Configuration
            0:40 1440p Ultra / FSR4 N
            2:00 1440p Ultra / FSR4 N / 70 FPS Lock
            3:00 4K Ultra / FSR4 Q / 60 FPS Cap
            4:00 Comparing FG's latency
            4:30 Showcasing Ray Reconstruction
            5:00 Memory Leak!
            5:30 4K Ultra / FSR4 Q
            6:30 Thanks for Watching :)
            """;

        var chapters = ChapterParser.Parse(description, videoDurationSec: 420, tailWindowSec: 6);

        Assert.Equal(
            [
                "1440p Ultra / FSR4 N",
                "4K Ultra / FSR4 Q"
            ],
            chapters.Select(c => c.Title).ToArray());
    }

    [Fact]
    public void Parse_SpaceSeparatedTrailingTimestamps_ParsesPandaBenchmarksChapters()
    {
        const string description = """
            Note: stutter fixed at 1:23
            1080p HIGH 0:00
            1080p ULTRA 1:23
            1080p ULTRA / DLSS Q 3:32
            1440p HIGH 5:14
            1440p ULTRA / RTX ON / DLSS B 10:02
            4K HIGH / DLSS P 13:33
            """;

        var chapters = ChapterParser.Parse(description, videoDurationSec: 917, tailWindowSec: 6);

        Assert.Equal(
            [
                "1080p HIGH",
                "1080p ULTRA",
                "1080p ULTRA / DLSS Q",
                "1440p HIGH",
                "1440p ULTRA / RTX ON / DLSS B",
                "4K HIGH / DLSS P"
            ],
            chapters.Select(c => c.Title).ToArray());

        Assert.Equal(74, chapters[0].StartSec);
        Assert.Equal(80, chapters[0].EndSec);
        Assert.Equal(908, chapters[^1].StartSec);
        Assert.Equal(914, chapters[^1].EndSec);
    }
}
