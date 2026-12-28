using GpuGamesBench.Cli.Services;
using Xunit;

namespace GpuGamesBench.Cli.Tests;

public sealed class CliOptionParserTests
{
    [Fact]
    public void Parse_HandlesYoutubeIdsStartingWithHyphen()
    {
        var opts = CliOptionParser.Parse(["--youtube-id", "-pNc1vVeQhg", "--force"]);

        Assert.Equal("-pNc1vVeQhg", opts["youtube-id"]);
        Assert.True(opts.ContainsKey("force"));
        Assert.Null(opts["force"]);
    }

    [Fact]
    public void Parse_HandlesEqualsSyntaxAndHelpFlag()
    {
        var opts = CliOptionParser.Parse(["--url=https://www.youtube.com/watch?v=-pNc1vVeQhg&t=10s", "--gpu=rtx-4060-ti-8gb", "-h"]);

        Assert.Equal("https://www.youtube.com/watch?v=-pNc1vVeQhg&t=10s", opts["url"]);
        Assert.Equal("rtx-4060-ti-8gb", opts["gpu"]);
        Assert.True(opts.ContainsKey("h"));
        Assert.Null(opts["h"]);
    }
}
