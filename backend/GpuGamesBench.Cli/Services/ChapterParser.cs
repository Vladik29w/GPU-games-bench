using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using GpuGamesBench.Cli.Models;

namespace GpuGamesBench.Cli.Services;

public static partial class ChapterParser
{
    public const int TailWindowSec = 10;
    public const int EndBufferSec = 3;

    private static readonly string[] TimestampFormats = [@"m\:ss", @"mm\:ss", @"h\:mm\:ss", @"hh\:mm\:ss"];

    [GeneratedRegex(@"\b(ad|ads|intro|introduction|specs?|specifications?|test\s*(setup|system|bench)|pc\s*setup|(?:pc|system)\s*config(?:uration)?|methodology|outro|conclusion|verdict|subscribe|sponsor|thanks\s*for\s*watching|unboxing|gpu[\s-]?z|cpu[\s-]?z|graphics\s*settings|video\s*settings|display\s*settings|in[\s-]?game\s*settings|test\s*settings|thermals?|temperatures?|power\s*draw|power\s*consumption|wattage|noise\s*level|acoustics?|overclock(?:ing)?|undervolt(?:ing)?|fps\s*(?:lock(?:ed)?|cap(?:ped)?|limit(?:ed)?)|comparing|showcasing|comparison|memory\s*leak)\b|^\s*settings\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex NonGameplayRegex();

    [GeneratedRegex(@"\b(8k|4320p|480p|720p|900p|5k|6k|1280\s*x\s*720|1600\s*x\s*900|2560\s*x\s*1080|3440\s*x\s*1440|3840\s*x\s*1600|5120\s*x\s*1440|7680\s*x\s*4320|1440p\s*uw|uwqhd|dqhd|ultrawide|ultra-wide|21:9|32:9)\b", RegexOptions.IgnoreCase)]
    private static partial Regex UnsupportedResolutionRegex();

    [GeneratedRegex(@"^\s*(?:[^\p{L}\p{N}\r\n]+)?((?:\d{1,2}:)?\d{1,2}:\d{2})[\]\)]?\s*(?:[-–—|:]\s*)?(.+?)\s*$")]
    private static partial Regex LeadingTimestampRegex();

    [GeneratedRegex(@"^\s*(.+?)\s*[-–—|]\s*[\[\(]?((?:\d{1,2}:)?\d{1,2}:\d{2})[\]\)]?(?:\s*[-–—|]\s*https?://\S+)?\s*$")]
    private static partial Regex TrailingTimestampRegex();

    [GeneratedRegex(@"^\s*(.+?)\s+[\[\(]?((?:\d{1,2}:)?\d{1,2}:\d{2})[\]\)]?(?:\s*[-–—|]\s*https?://\S+)?\s*$")]
    private static partial Regex TrailingSpaceTimestampRegex();

    [GeneratedRegex(@"\b(?:at|from|to|until|between|around|before|after|and|or|of|by|on|in|for|with|timestamp|timecode|starts?|ends?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingProsePrepositionRegex();

    public static int ParseIsoDuration(string? isoDuration)
    {
        if (string.IsNullOrWhiteSpace(isoDuration)) return 0;

        try
        {
            var span = XmlConvert.ToTimeSpan(isoDuration.Trim());
            return span.TotalSeconds <= 0 ? 0 : (int)Math.Round(span.TotalSeconds);
        }
        catch
        {
            return 0;
        }
    }

    public static bool IsTimestampLine(string line) =>
        TryParseLine(line.Trim(), out _, out _);

    public static IReadOnlyList<VideoChapter> Parse(
        string? description,
        int videoDurationSec = 0,
        int tailWindowSec = TailWindowSec)
    {
        if (string.IsNullOrWhiteSpace(description)) return [];

        var effectiveTail = Math.Max(1, tailWindowSec);
        var entries = new List<(int StartSec, string Title)>();

        foreach (var rawLine in description.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TryParseLine(rawLine.Trim(), out var startSec, out var title)) continue;
            if (videoDurationSec > 0 && startSec >= videoDurationSec) continue;

            entries.Add((startSec, title));
        }

        var ordered = entries
            .GroupBy(e => e.StartSec)
            .OrderBy(g => g.Key)
            .Select(g => (StartSec: g.Key, Title: g.MaxBy(x => x.Title.Length).Title))
            .ToList();

        if (ordered.Count < 2) return [];

        var chapters = new List<VideoChapter>();
        for (var i = 0; i < ordered.Count; i++)
        {
            var (startSec, title) = ordered[i];
            var realEnd = i + 1 < ordered.Count
                ? ordered[i + 1].StartSec
                : (videoDurationSec > 0 ? videoDurationSec : startSec + effectiveTail + EndBufferSec);

            var built = BuildTailChapter(startSec, realEnd, title, videoDurationSec, effectiveTail);
            if (built is not null)
            {
                chapters.Add(built);
            }
        }

        return chapters;
    }

    public static IReadOnlyList<VideoChapter> FromRanges(
        IEnumerable<(int StartSec, int EndSec, string Title)> ranges,
        int videoDurationSec = 0,
        int tailWindowSec = TailWindowSec)
    {
        var effectiveTail = Math.Max(1, tailWindowSec);
        var chapters = new List<VideoChapter>();

        foreach (var (startSec, endSec, title) in ranges.OrderBy(r => r.StartSec))
        {
            var built = BuildTailChapter(startSec, endSec, title, videoDurationSec, effectiveTail);
            if (built is not null)
            {
                chapters.Add(built);
            }
        }

        return chapters;
    }

    private static VideoChapter? BuildTailChapter(
        int startSec,
        int realEnd,
        string title,
        int videoDurationSec,
        int effectiveTail)
    {
        if (NonGameplayRegex().IsMatch(title)) return null;
        if (UnsupportedResolutionRegex().IsMatch(title)) return null;

        if (videoDurationSec > 0) realEnd = Math.Min(realEnd, videoDurationSec);
        if (realEnd <= startSec) return null;

        var chapterLength = realEnd - startSec;
        var windowEnd = chapterLength > EndBufferSec + 1 ? realEnd - EndBufferSec : realEnd;
        var windowStart = Math.Max(startSec, windowEnd - effectiveTail);

        return windowEnd > windowStart
            ? new VideoChapter(title, windowStart, windowEnd, startSec, realEnd)
            : null;
    }

    private static bool TryParseLine(string line, out int startSec, out string title)
    {
        startSec = 0;
        title = "";
        if (line.Length < 4) return false;

        string timestamp;
        var leading = LeadingTimestampRegex().Match(line);
        if (leading.Success)
        {
            timestamp = leading.Groups[1].Value;
            title = leading.Groups[2].Value;
        }
        else
        {
            var trailing = TrailingTimestampRegex().Match(line);
            if (trailing.Success)
            {
                title = trailing.Groups[1].Value;
                timestamp = trailing.Groups[2].Value;
            }
            else
            {
                var trailingSpace = TrailingSpaceTimestampRegex().Match(line);
                if (!trailingSpace.Success) return false;

                var candidateTitle = trailingSpace.Groups[1].Value.Trim();
                if (candidateTitle.Length is 0 or > 80 ||
                    candidateTitle.Contains(". ", StringComparison.Ordinal) ||
                    candidateTitle.Contains(", ", StringComparison.Ordinal) ||
                    TrailingProsePrepositionRegex().IsMatch(candidateTitle))
                {
                    return false;
                }

                title = candidateTitle;
                timestamp = trailingSpace.Groups[2].Value;
            }
        }

        title = title.Trim().Trim('-', '–', '—', '|', ':').Trim();
        return !string.IsNullOrWhiteSpace(title) && TryParseTimestampSeconds(timestamp, out startSec);
    }

    private static bool TryParseTimestampSeconds(string timestamp, out int totalSeconds)
    {
        if (TimeSpan.TryParseExact(timestamp, TimestampFormats, CultureInfo.InvariantCulture, out var span))
        {
            totalSeconds = (int)span.TotalSeconds;
            return true;
        }

        totalSeconds = 0;
        return false;
    }
}
