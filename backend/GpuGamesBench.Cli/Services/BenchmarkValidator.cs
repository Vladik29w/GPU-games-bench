using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Services;

public static partial class BenchmarkValidator
{
    private const int MinFps = 1;
    private const int MaxFps = 2000;
    private const double StaleOverlayMaxRatio = 1.55;
    private const int StaleOverlayMinAbsDiff = 20;

    public static bool IsStaleOverlayCounter(int avgFps, int? liveFps, string? sourceType)
    {
        if (!string.Equals(sourceType?.Trim(), "overlay", StringComparison.OrdinalIgnoreCase)) return false;
        if (!liveFps.HasValue || liveFps.Value is < MinFps or > MaxFps || avgFps is < MinFps or > MaxFps) return false;

        var high = Math.Max(avgFps, liveFps.Value);
        var low = Math.Min(avgFps, liveFps.Value);
        var absDiff = high - low;
        var ratio = (double)high / low;

        return ratio >= StaleOverlayMaxRatio && absDiff >= StaleOverlayMinAbsDiff;
    }

    [GeneratedRegex(@"\b(laptop|mobile|max-q|maxq|max-p|notebook)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LaptopRegex();

    [GeneratedRegex(@"^(?:mfg|fg|frame[_ -]?gen)?[_ -]?6x(?:[_ -]?(?:mfg|fg))?$", RegexOptions.IgnoreCase)]
    private static partial Regex Mfg6xFlagRegex();

    public static ValidationResult Validate(
        GeminiExtractionDto extraction,
        IReadOnlyList<GpuDto> knownGpus,
        IReadOnlyList<GameDto> knownGames,
        string? gpuHintSlug = null)
    {
        var warnings = new List<string>();
        var testCpu = CleanOptional(extraction.TestCpu, 120);

        if (!extraction.IsValidBenchmark)
        {
            return new ValidationResult(false, extraction.RejectReason ?? "Not a valid benchmark.", testCpu, [], warnings);
        }

        var gpuSlugs = knownGpus.ToDictionary(g => g.Slug, g => g.Slug, StringComparer.OrdinalIgnoreCase);
        var gamesBySlug = knownGames.ToDictionary(g => g.Slug, StringComparer.OrdinalIgnoreCase);

        var validHint = !string.IsNullOrWhiteSpace(gpuHintSlug) && gpuSlugs.TryGetValue(NormalizeSlug(gpuHintSlug), out var h) ? h : null;
        var isSingleGpu = extraction.Runs.Select(r => NormalizeSlug(r.GpuSlug)).Where(s => s.Length > 0).Distinct().Count() <= 1;

        var accepted = new List<IngestBenchmarkRunDto>();
        foreach (var run in extraction.Runs)
        {
            var validated = ValidateRun(run, gpuSlugs, gamesBySlug, validHint, isSingleGpu, warnings);
            if (validated is not null)
            {
                accepted.Add(validated);
            }
        }

        var deduplicated = Deduplicate(accepted);
        return deduplicated.Count > 0
            ? new ValidationResult(true, null, testCpu, deduplicated, warnings)
            : new ValidationResult(false, "No valid benchmark runs remained after validation.", testCpu, [], warnings);
    }

    private static IngestBenchmarkRunDto? ValidateRun(
        GeminiBenchmarkRunDto run,
        Dictionary<string, string> gpuSlugs,
        Dictionary<string, GameDto> gamesBySlug,
        string? validHint,
        bool isSingleGpu,
        List<string> warnings)
    {
        var label = $"{run.GpuSlug ?? "?"} / {run.GameTitle ?? run.GameSlug ?? "?"}";

        if (run.IsMenuOrSettingsVisible == true)
        {
            warnings.Add($"Dropped ({label}): menu/settings screen visible.");
            return null;
        }

        if (run.SceneType?.Trim().ToLowerInvariant() is not ("gameplay" or "chart"))
        {
            warnings.Add($"Dropped ({label}): non-gameplay scene '{run.SceneType}'.");
            return null;
        }

        if (run.IsCpuBottlenecked)
        {
            warnings.Add($"Dropped ({label}): CPU bottlenecked.");
            return null;
        }

        if (run.AvgFps is < MinFps or > MaxFps || (run.Low1Pct.HasValue && (run.Low1Pct < MinFps || run.Low1Pct > run.AvgFps)))
        {
            warnings.Add($"Dropped ({label}): invalid FPS ({run.AvgFps} avg / {run.Low1Pct} 1% low).");
            return null;
        }

        if (IsStaleOverlayCounter(run.AvgFps, run.LiveFps, run.SourceType))
        {
            warnings.Add($"Dropped ({label}): stale/polluted overlay counter (avg_fps={run.AvgFps} vs live_fps={run.LiveFps}).");
            return null;
        }

        var gpuSlug = ResolveGpuSlug(run.GpuSlug, gpuSlugs, validHint, isSingleGpu);
        if (gpuSlug is null)
        {
            warnings.Add($"Dropped ({label}): unknown or laptop GPU '{run.GpuSlug}'.");
            return null;
        }

        var gameSlug = NormalizeSlug(string.IsNullOrWhiteSpace(run.GameSlug) ? run.GameTitle : run.GameSlug);
        if (string.IsNullOrWhiteSpace(gameSlug))
        {
            warnings.Add($"Dropped ({label}): missing game slug/title.");
            return null;
        }

        if (!EnumWireFormat.TryParseResolution(run.Resolution, out var res) ||
            !EnumWireFormat.TryParseGraphicsPreset(run.Preset, out var preset) ||
            !EnumWireFormat.TryParseUpscalerTech(run.UpscalerTech, out var upscalerTech) ||
            !EnumWireFormat.TryParseUpscalerMode(run.UpscalerMode, out var upscalerMode) ||
            !EnumWireFormat.TryParseFrameGenMode(run.FrameGenMode, out var fg) ||
            !EnumWireFormat.TryParseRtLevel(run.RtLevel, out var rt) ||
            !EnumWireFormat.TryParseSourceType(run.SourceType, out var sourceType))
        {
            warnings.Add($"Dropped ({label}): invalid enum value from Gemini response.");
            return null;
        }

        if (upscalerTech == UpscalerTech.Native && upscalerMode != UpscalerMode.Native)
        {
            warnings.Add($"Dropped ({label}): invalid upscaler combination native/{upscalerMode}.");
            return null;
        }

        var warningFlag = CleanOptional(run.WarningFlag, 48);
        if (fg == FrameGenMode.X4 && warningFlag is not null && Mfg6xFlagRegex().IsMatch(warningFlag))
        {
            fg = FrameGenMode.X6;
            warningFlag = null;
            warnings.Add($"Promoted ({label}): frame_gen_mode '4x' with '{run.WarningFlag}' normalized to '6x'.");
        }

        gamesBySlug.TryGetValue(gameSlug, out var existingGame);
        var gameTitle = !string.IsNullOrWhiteSpace(run.GameTitle) ? run.GameTitle.Trim() : existingGame?.Title ?? gameSlug;
        short? releaseYear = run.GameReleaseYear is >= 1970 and <= 2100 ? (short)run.GameReleaseYear.Value : existingGame?.ReleaseYear;

        return new IngestBenchmarkRunDto(
            gpuSlug,
            Truncate(gameSlug, 120),
            Truncate(gameTitle, 160),
            releaseYear,
            res,
            preset,
            upscalerTech,
            upscalerMode,
            fg,
            rt,
            (short)run.AvgFps,
            run.Low1Pct.HasValue ? (short)run.Low1Pct.Value : null,
            sourceType,
            warningFlag,
            Math.Max(0, run.TimestampSec));
    }

    private static string? ResolveGpuSlug(string? raw, Dictionary<string, string> gpuSlugs, string? validHint, bool isSingleGpu)
    {
        if (!string.IsNullOrWhiteSpace(raw) && LaptopRegex().IsMatch(raw.Replace('-', ' '))) return null;

        var normalized = NormalizeSlug(raw);
        if (normalized.Length > 0 && gpuSlugs.TryGetValue(normalized, out var exact)) return exact;

        if (isSingleGpu && validHint is not null && (normalized.Length == 0 || validHint.Contains(normalized, StringComparison.OrdinalIgnoreCase)))
        {
            return validHint;
        }

        return null;
    }

    private static List<IngestBenchmarkRunDto> Deduplicate(List<IngestBenchmarkRunDto> runs) =>
        runs
            .GroupBy(r => (r.GpuSlug, r.GameSlug, r.Resolution, r.Preset, r.UpscalerTech, r.UpscalerMode, r.RtLevel, r.FrameGenMode))
            .Select(g => g
                .OrderByDescending(r => r.SourceType == BenchmarkSourceType.Chart)
                .ThenByDescending(r => r.TimestampSec)
                .First())
            .OrderBy(r => r.GameSlug, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.GpuSlug, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static string NormalizeSlug(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";

        var decomposed = input.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastHyphen = true;

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
                lastHyphen = false;
            }
            else if (!lastHyphen)
            {
                sb.Append('-');
                lastHyphen = true;
            }
        }

        return sb.ToString().TrimEnd('-');
    }

    public static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength].TrimEnd('-', ' ');

    private static string? CleanOptional(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Truncate(value.Trim(), maxLength);
}
