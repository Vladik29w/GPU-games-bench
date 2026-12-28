using GpuGamesBench.Cli.Services;

namespace GpuGamesBench.Cli.Commands;

public sealed class SearchCommand(VideoProcessingPipeline pipeline, YouTubeService youtube)
{
    public async Task<int> ExecuteAsync(Dictionary<string, string?> opts, CancellationToken ct = default)
    {
        var game = opts.GetValueOrDefault("game");
        var gpuSlug = opts.GetValueOrDefault("gpu");
        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(gpuSlug))
        {
            return ConsoleOutput.Fail("Command 'search' requires --game \"<game>\" and --gpu <gpu-slug>.");
        }

        var limit = int.TryParse(opts.GetValueOrDefault("limit"), out var parsedLimit)
            ? Math.Clamp(parsedLimit, 1, 25)
            : 3;
        var includeUntrusted = opts.ContainsKey("include-untrusted");
        var processOptions = VideoProcessOptions.FromCli(opts, pipeline.Analyzer);

        var catalog = await pipeline.LoadCatalogAsync(ct);
        var gpu = catalog.Gpus.FirstOrDefault(g => g.Slug.Equals(gpuSlug.Trim(), StringComparison.OrdinalIgnoreCase));
        if (gpu is null)
        {
            return ConsoleOutput.Fail($"GPU slug '{gpuSlug}' not found in /api/gpus.");
        }

        Console.WriteLine($"Searching YouTube for \"{game} {gpu.Name} benchmark\" (limit: {limit})...");
        var videos = await youtube.SearchVideosAsync(game, gpu.Name, limit, ct);

        foreach (var v in videos)
        {
            Console.WriteLine($"  {(v.IsWhitelistedChannel ? "[TRUSTED]" : "[OTHER]  ")} {v.VideoId} | {v.PublishedAt:yyyy-MM-dd} | {v.ChannelName} — {v.Title}");
        }

        try
        {
            foreach (var v in videos)
            {
                // Temporarily disabled for raw YouTube search test:
                // if (!includeUntrusted && !v.IsWhitelistedChannel)
                // {
                //     Console.WriteLine($"\n=== Skipping {v.VideoId} ({v.ChannelName}) — not in whitelist (pass --include-untrusted to process) ===");
                //     continue;
                // }

                Console.WriteLine($"\n=== Processing {v.VideoId} ({v.ChannelName}) ===");
                await pipeline.ProcessVideoAsync(v.VideoId, gpu.Slug, processOptions, catalog, ct);
            }
        }
        finally
        {
            ConsoleOutput.PrintSessionSummary(pipeline.Analyzer.ModelName, pipeline.Analyzer.SessionUsage, isBatch: false);
        }

        return 0;
    }
}
