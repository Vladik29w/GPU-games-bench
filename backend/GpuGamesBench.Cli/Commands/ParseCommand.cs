using GpuGamesBench.Cli.Services;

namespace GpuGamesBench.Cli.Commands;

public sealed class ParseCommand(VideoProcessingPipeline pipeline)
{
    public async Task<int> ExecuteAsync(Dictionary<string, string?> opts, CancellationToken ct = default)
    {
        var videoId = YouTubeService.ExtractVideoId(opts.GetValueOrDefault("url"));
        if (videoId is null)
        {
            return ConsoleOutput.Fail("Command 'parse' requires valid --url <youtube-url-or-id>.");
        }

        var catalog = await pipeline.LoadCatalogAsync(ct);
        var processOptions = VideoProcessOptions.FromCli(opts, pipeline.Analyzer);

        await pipeline.ProcessVideoAsync(videoId, opts.GetValueOrDefault("gpu"), processOptions, catalog, ct);

        if (pipeline.Analyzer.SessionUsage.RequestCount > 1 && pipeline.Analyzer.SessionUsage.HasTokens)
        {
            Console.WriteLine($"Total usage (incl. retries): {ConsoleOutput.FormatUsage(pipeline.Analyzer.SessionUsage, includeFinishReason: false)}");
        }

        return 0;
    }
}
