using System.Globalization;
using System.Text.Json;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Services;

public static class ConsoleOutput
{
    private static readonly JsonSerializerOptions IndentedWebJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static int Fail(string message)
    {
        Console.Error.WriteLine($"Error: {message}");
        return 1;
    }

    public static string FormatUsage(GeminiUsageStats usage, bool includeFinishReason = true)
    {
        var total = usage.TotalTokens > 0
            ? usage.TotalTokens
            : usage.PromptTokens + usage.BillableOutputTokens;

        var reqPart = usage.RequestCount > 1 ? $"reqs={usage.RequestCount} " : "";
        var finishPart = includeFinishReason && !string.IsNullOrWhiteSpace(usage.FinishReason)
            ? $" | finish={usage.FinishReason}"
            : "";

        var cachedPart = usage.ImageTokens > 0
            ? $"cached={usage.CachedTokens.ToString("N0", CultureInfo.InvariantCulture)}, img={usage.ImageTokens.ToString("N0", CultureInfo.InvariantCulture)}"
            : $"cached={usage.CachedTokens.ToString("N0", CultureInfo.InvariantCulture)}";

        return $"{reqPart}in={usage.PromptTokens.ToString("N0", CultureInfo.InvariantCulture)} " +
               $"({cachedPart}) " +
               $"out={usage.CandidatesTokens.ToString("N0", CultureInfo.InvariantCulture)} " +
               $"think={usage.ThoughtTokens.ToString("N0", CultureInfo.InvariantCulture)} " +
               $"total={total.ToString("N0", CultureInfo.InvariantCulture)}{finishPart}";
    }

    public static void PrintSessionSummary(string model, GeminiUsageStats usage, bool isBatch)
    {
        if (!usage.HasTokens) return;

        var label = isBatch ? "Batch total usage" : "Session total usage";
        Console.WriteLine($"\n{label} ({model}): {FormatUsage(usage, includeFinishReason: false)}");
    }

    public static void PrintDryRunPreview(IngestRequestDto request)
    {
        Console.WriteLine($"\n[DRY RUN] {request.Video.Title} | Runs: {request.Runs.Count}");
        foreach (var r in request.Runs)
        {
            var upscaler = r.UpscalerTech == UpscalerTech.Native
                ? "native"
                : $"{r.UpscalerTech.ToWire()}/{r.UpscalerMode.ToWire()}";
            var low = r.Low1Pct?.ToString() ?? "—";
            Console.WriteLine(
                $"  {r.GpuSlug,-18} | {r.GameSlug,-20} | {r.Resolution.ToWire(),-5} {r.Preset.ToWire(),-6} {upscaler,-14} RT:{r.RtLevel.ToWire(),-12} FG:{r.FrameGenMode.ToWire(),-3} | {r.AvgFps} AVG / {low} 1% | {r.SourceType.ToWire()} @{r.TimestampSec}s");
        }

        Console.WriteLine("\n" + JsonSerializer.Serialize(request, IndentedWebJson));
    }

    public static void PrintHelp() => Console.WriteLine("""
GPU Games Bench CLI Parser

Usage:
  parse          --url <youtube-url-or-id> [--gpu <gpu-slug>] [--provider azure|gemini] [--keep-frames] [--allow-full-video] [--force] [--dry-run]
  batch          --file <urls.txt|urls.csv> [--mode sync|api] [--provider azure|gemini] [--keep-frames] [--out <manifest.json>] [--wait] [--allow-full-video] [--force] [--dry-run]
  batch-collect  --job <manifest.json> [--wait] [--dry-run]
  search         --game "<game>" --gpu <gpu-slug> [--limit <n>] [--provider azure|gemini] [--keep-frames] [--include-untrusted] [--allow-full-video] [--force] [--dry-run]
  delete         --youtube-id <id>

Batch file format (one entry per line, # comments allowed):
  https://youtu.be/VIDEO_ID, rtx-4070-12gb
  https://youtu.be/VIDEO_ID

Local secrets: put API keys in appsettings.Local.json (gitignored) or env vars.
Env vars: BENCH_PROVIDER (AzureOpenAI|Gemini), YOUTUBE_API_KEY, BENCH_ADMIN_SECRET, BENCH_REJECTED_CACHE, Api__BaseUrl,
          AZURE_OPENAI_ENDPOINT, AZURE_OPENAI_API_KEY, AZURE_OPENAI_DEPLOYMENT,
          AzureOpenAI__ReasoningEffort, AzureOpenAI__ImageDetail, AzureOpenAI__MaxOutputTokens, AzureOpenAI__ClipsPerRequest,
          YTDLP_PATH, FFMPEG_PATH, YTDLP_COOKIES_FROM_BROWSER,
          Frames__FramesPerChapter, Frames__FrameIntervalSec, Frames__MaxFrameHeight, Frames__JpegQuality, Frames__KeepTempFrames,
          GEMINI_API_KEY, Gemini__Model, Gemini__ThinkingLevel, Gemini__MaxOutputTokens, Gemini__ClipsPerRequest,
          Gemini__TailWindowSec, Gemini__VideoFps, Gemini__AllowFullVideoFallback,
          Gemini__MaxFullVideoDurationSec, Gemini__MaxDescriptionChars, Gemini__RequestsPerMinute
""");
}
