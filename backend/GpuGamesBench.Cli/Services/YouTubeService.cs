using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;
using GpuGamesBench.Cli.Models;

namespace GpuGamesBench.Cli.Services;

public sealed partial class YouTubeService(HttpClient httpClient, YouTubeOptions options)
{
    private const string ApiBaseUrl = "https://www.googleapis.com/youtube/v3";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoIdRegex();

    public static string? ExtractVideoId(string? urlOrId)
    {
        if (string.IsNullOrWhiteSpace(urlOrId)) return null;

        var trimmed = urlOrId.Trim();
        if (VideoIdRegex().IsMatch(trimmed)) return trimmed;

        var candidate = trimmed.Contains("://", StringComparison.Ordinal) ? trimmed : "https://" + trimmed;
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) return null;

        var host = uri.Host.ToLowerInvariant().Replace("www.", "").Replace("m.", "");
        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);

        string? extracted = host switch
        {
            "youtu.be" when segments.Length > 0 => segments[0],
            "youtube.com" or "youtube-nocookie.com" when segments.Length >= 2 && segments[0].ToLowerInvariant() is "shorts" or "embed" or "live" or "v" => segments[1],
            "youtube.com" or "youtube-nocookie.com" => HttpUtility.ParseQueryString(uri.Query)["v"],
            _ => null
        };

        return extracted is not null && VideoIdRegex().IsMatch(extracted) ? extracted : null;
    }

    public async Task<YouTubeVideoMetadata> GetVideoMetadataAsync(string videoId, CancellationToken ct = default)
    {
        EnsureApiKey();

        var url = $"{ApiBaseUrl}/videos?part=snippet,contentDetails&id={Uri.EscapeDataString(videoId)}&key={Uri.EscapeDataString(options.ApiKey)}";
        var payload = await GetJsonAsync<YouTubeVideosResponse>(url, "videos", ct);
        var item = payload.Items?.FirstOrDefault()
            ?? throw new InvalidOperationException($"YouTube video '{videoId}' was not found or is unavailable.");

        return new YouTubeVideoMetadata(
            videoId,
            item.Snippet.Title ?? videoId,
            item.Snippet.ChannelTitle ?? "Unknown",
            ParseDate(item.Snippet.PublishedAt),
            item.Snippet.Description ?? "",
            ChapterParser.ParseIsoDuration(item.ContentDetails?.Duration));
    }

    public async Task<IReadOnlyList<YouTubeSearchResult>> SearchVideosAsync(
        string game,
        string gpuName,
        int limit,
        CancellationToken ct = default)
    {
        EnsureApiKey();

        var clampedLimit = Math.Clamp(limit, 1, 25);
        var maxResults = Math.Clamp(Math.Max(clampedLimit * 3, 15), 1, 50);
        var query = $"{game.Trim()} {gpuName.Trim()} benchmark";
        var url = $"{ApiBaseUrl}/search?part=snippet&type=video&order=relevance&maxResults={maxResults}&q={Uri.EscapeDataString(query)}&key={Uri.EscapeDataString(options.ApiKey)}";

        var payload = await GetJsonAsync<YouTubeSearchResponse>(url, "search", ct);
        if (payload.Items is null) return [];

        return payload.Items
            .Where(i => i.Id?.VideoId is not null && VideoIdRegex().IsMatch(i.Id.VideoId))
            .Select((item, idx) =>
            {
                var channel = WebUtility.HtmlDecode(item.Snippet.ChannelTitle ?? "Unknown");
                var title = WebUtility.HtmlDecode(item.Snippet.Title ?? item.Id!.VideoId!);
                var rank = GetWhitelistRank(channel);
                return (
                    Result: new YouTubeSearchResult(item.Id!.VideoId!, title, channel, ParseDate(item.Snippet.PublishedAt), rank > 0),
                    Rank: rank,
                    Index: idx
                );
            })
            // Temporarily disabled whitelist ranking for raw YouTube search test:
            // .OrderByDescending(x => x.Rank)
            // .ThenBy(x => x.Index)
            .OrderBy(x => x.Index)
            .Select(x => x.Result)
            .DistinctBy(x => x.VideoId, StringComparer.Ordinal)
            .Take(clampedLimit)
            .ToList();
    }

    private int GetWhitelistRank(string channelName)
    {
        var trimmed = channelName.Trim();
        if (options.ChannelWhitelist.Any(w => trimmed.Equals(w.Trim(), StringComparison.OrdinalIgnoreCase))) return 2;
        if (options.ChannelWhitelist.Any(w => !string.IsNullOrWhiteSpace(w) && trimmed.Contains(w.Trim(), StringComparison.OrdinalIgnoreCase))) return 1;
        return 0;
    }

    private async Task<T> GetJsonAsync<T>(string url, string operation, CancellationToken ct)
    {
        using var response = await httpClient.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            var excerpt = body.Length > 300 ? body[..300] : body;
            throw new InvalidOperationException($"YouTube {operation} API failed ({(int)response.StatusCode}): {excerpt}");
        }

        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct)
            ?? throw new InvalidOperationException($"YouTube {operation} API returned an empty response.");
    }

    private void EnsureApiKey()
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new InvalidOperationException("YouTube API key is not set (set YOUTUBE_API_KEY or YouTube:ApiKey).");
        }
    }

    private static DateOnly ParseDate(string? isoTimestamp) =>
        DateTimeOffset.TryParse(isoTimestamp, out var dto)
            ? DateOnly.FromDateTime(dto.UtcDateTime)
            : DateOnly.FromDateTime(DateTime.UtcNow);

    // Minimal DTOs for YouTube Data API v3 JSON responses
    private sealed record YouTubeVideosResponse(List<YouTubeVideoItem>? Items);
    private sealed record YouTubeVideoItem(YouTubeSnippet Snippet, YouTubeContentDetails? ContentDetails);
    private sealed record YouTubeContentDetails(string? Duration);
    private sealed record YouTubeSearchResponse(List<YouTubeSearchItem>? Items);
    private sealed record YouTubeSearchItem(YouTubeSearchId? Id, YouTubeSnippet Snippet);
    private sealed record YouTubeSearchId(string? VideoId);
    private sealed record YouTubeSnippet(string? Title, string? ChannelTitle, string? Description, string? PublishedAt);
}
