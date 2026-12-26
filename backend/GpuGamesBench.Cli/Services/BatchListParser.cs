using GpuGamesBench.Cli.Models;

namespace GpuGamesBench.Cli.Services;

public static class BatchListParser
{
    private const StringSplitOptions SplitOpts = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;
    private static readonly char[] ExplicitDelimiters = [',', ';', '\t'];
    private static readonly HashSet<string> HeaderTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "url", "youtube", "youtube_url", "youtubeurl", "link", "video"
    };

    public static BatchListParseResult Parse(string content)
    {
        var entries = new List<BatchVideoEntry>();
        var warnings = new List<string>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(content))
            return new BatchListParseResult(entries, warnings);

        var lines = content.Split(['\r', '\n']);
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
                continue;

            var parts = SplitLine(line);
            var rawUrl = parts.Length > 0 ? CleanToken(parts[0]) : null;
            if (rawUrl is null || HeaderTokens.Contains(rawUrl))
                continue;

            var videoId = YouTubeService.ExtractVideoId(rawUrl);
            if (videoId is null)
            {
                warnings.Add($"Line {i + 1}: invalid YouTube URL or ID '{rawUrl}'.");
                continue;
            }

            if (!seenIds.Add(videoId))
            {
                warnings.Add($"Line {i + 1}: duplicate video ID '{videoId}' skipped.");
                continue;
            }

            var gpuHint = parts.Length >= 2 ? CleanToken(parts[1]) : null;
            entries.Add(new BatchVideoEntry(videoId, gpuHint));
        }

        return new BatchListParseResult(entries, warnings);
    }

    private static string[] SplitLine(string line)
    {
        var delimiterIndex = line.IndexOfAny(ExplicitDelimiters);
        return delimiterIndex >= 0
            ? line.Split(line[delimiterIndex], 2, SplitOpts)
            : line.Split((char[]?)null, 2, SplitOpts);
    }

    private static string? CleanToken(string token)
    {
        var cleaned = token.Trim().Trim('"', '\'').Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }
}
