using GpuGamesBench.Cli.Services;
using Xunit;

namespace GpuGamesBench.Cli.Tests;

public sealed class YouTubeServiceTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=zLF-lQUtGIc", "zLF-lQUtGIc")]
    [InlineData("https://www.youtube.com/watch?v=zLF-lQUtGIc&t=50s", "zLF-lQUtGIc")]
    [InlineData("https://youtu.be/zLF-lQUtGIc", "zLF-lQUtGIc")]
    [InlineData("zLF-lQUtGIc", "zLF-lQUtGIc")]
    [InlineData("https://example.com/not-youtube", null)]
    public void ExtractVideoId_HandlesStandardFormats(string input, string? expected)
    {
        Assert.Equal(expected, YouTubeService.ExtractVideoId(input));
    }
}
