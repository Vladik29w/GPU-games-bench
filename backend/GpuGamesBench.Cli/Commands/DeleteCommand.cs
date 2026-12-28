using GpuGamesBench.Cli.Services;

namespace GpuGamesBench.Cli.Commands;

public sealed class DeleteCommand(BackendApiClient api)
{
    public async Task<int> ExecuteAsync(Dictionary<string, string?> opts, CancellationToken ct = default)
    {
        var videoId = YouTubeService.ExtractVideoId(opts.GetValueOrDefault("youtube-id"));
        if (videoId is null)
        {
            return ConsoleOutput.Fail("Command 'delete' requires --youtube-id <id>.");
        }

        var deleted = await api.DeleteVideoAsync(videoId, ct);
        Console.WriteLine(deleted ? $"Deleted video '{videoId}'." : $"Video '{videoId}' not found (404).");
        return deleted ? 0 : 1;
    }
}
