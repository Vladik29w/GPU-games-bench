using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Services;

public sealed class AzureOpenAiClient(HttpClient httpClient, AzureOpenAiOptions options)
{
    private const int MaxRetries = 2;
    private const int MaxRetryDelaySeconds = 60;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private DateTimeOffset? _lastRequestAt;
    private GeminiUsageStats _sessionUsage = GeminiUsageStats.Empty;

    public GeminiUsageStats SessionUsage => _sessionUsage;
    public AzureOpenAiOptions Options => options;

    public void ResetSessionUsage() => _sessionUsage = GeminiUsageStats.Empty;

    public static string ResolveResponsesEndpoint(string rawEndpoint)
    {
        var trimmed = rawEndpoint.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new InvalidOperationException(
                "Azure OpenAI endpoint is not set (set AZURE_OPENAI_ENDPOINT, AzureOpenAI:Endpoint, or appsettings.Local.json).");
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException($"Azure OpenAI endpoint '{trimmed}' is not a valid absolute URL.");
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/responses", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        string targetPath;
        if (path.EndsWith("/openai/v1", StringComparison.OrdinalIgnoreCase))
        {
            targetPath = $"{path}/responses";
        }
        else if (path.EndsWith("/openai", StringComparison.OrdinalIgnoreCase))
        {
            targetPath = $"{path}/v1/responses";
        }
        else if (string.IsNullOrEmpty(path))
        {
            targetPath = "/openai/v1/responses";
        }
        else
        {
            targetPath = $"{path}/openai/v1/responses";
        }

        var builder = new UriBuilder(uri) { Path = targetPath };
        return builder.Uri.ToString();
    }

    public IReadOnlyList<IReadOnlyList<ExtractedChapterFrames>> ChunkChapterFrames(
        IReadOnlyList<ExtractedChapterFrames> chapters)
    {
        if (chapters.Count == 0) return [];

        var size = Math.Clamp(options.ClipsPerRequest, 1, 15);
        var chunks = new List<IReadOnlyList<ExtractedChapterFrames>>((chapters.Count + size - 1) / size);
        for (var i = 0; i < chapters.Count; i += size)
        {
            chunks.Add(chapters.Skip(i).Take(size).ToList());
        }
        return chunks;
    }

    public async Task<GeminiExtractionDto> AnalyzeExtractedFramesAsync(
        YouTubeVideoMetadata video,
        ExtractedVideoFrames extracted,
        IReadOnlyList<GpuDto> knownGpus,
        IReadOnlyList<GameDto> knownGames,
        string? gpuHintSlug = null,
        CancellationToken ct = default)
    {
        EnsureConfigured();

        var systemPrompt = BenchmarkPromptBuilder.BuildSystemPrompt(knownGpus, knownGames, isFrameMode: true);
        var chunks = ChunkChapterFrames(extracted.Chapters);

        Console.WriteLine(
            $"  -> Azure OpenAI ({options.Deployment}) analyzing {extracted.TotalFrameCount} frame(s) from {extracted.Chapters.Count} clip(s) in {chunks.Count} request(s) (detail={options.ImageDetail}, reasoning={options.ReasoningEffort}, maxOut={options.MaxOutputTokens})...");

        var runs = new List<GeminiBenchmarkRunDto>();
        var totalUsage = GeminiUsageStats.Empty;
        string? testCpu = null;
        string? lastRejectReason = null;
        var anyValid = false;
        var succeeded = 0;
        Exception? lastError = null;

        for (var i = 0; i < chunks.Count; i++)
        {
            var chunk = chunks[i];
            var frameCount = chunk.Sum(c => c.Frames.Count);
            var label = chunk.Count == 1
                ? $"{chunk[0].Chapter.Title} ({frameCount} frame(s))"
                : $"{chunk.Count} clips, {frameCount} frame(s) ({chunk[0].Chapter.StartSec}s..{chunk[^1].Chapter.EndSec}s)";
            Console.WriteLine($"     [{i + 1}/{chunks.Count}] {label}");

            try
            {
                var requestObj = await BuildResponsesRequestAsync(
                    video,
                    chunk,
                    systemPrompt,
                    gpuHintSlug,
                    extracted.IsFullVideoMode,
                    ct);
                var payload = JsonSerializer.Serialize(requestObj);
                var result = await CallResponsesApiAsync(payload, ct);

                totalUsage = totalUsage.Add(result.Usage);
                succeeded++;
                testCpu ??= string.IsNullOrWhiteSpace(result.TestCpu) ? null : result.TestCpu;

                if (!result.IsValidBenchmark && result.Runs.Count == 0)
                {
                    lastRejectReason = result.RejectReason;
                    Console.WriteLine($"        skipped: {result.RejectReason ?? "not a valid benchmark batch"}");
                    continue;
                }

                var keptCount = 0;
                var droppedMenuCount = 0;
                var droppedStaleCount = 0;
                foreach (var run in result.Runs)
                {
                    if (run.IsMenuOrSettingsVisible == true)
                    {
                        droppedMenuCount++;
                        continue;
                    }

                    if (BenchmarkValidator.IsStaleOverlayCounter(run.AvgFps, run.LiveFps, run.SourceType))
                    {
                        droppedStaleCount++;
                        Console.WriteLine($"        [warn] dropped stale overlay counter @{run.TimestampSec}s (avg_fps={run.AvgFps} vs live_fps={run.LiveFps})");
                        continue;
                    }

                    runs.Add(run with { TimestampSec = Math.Max(0, run.TimestampSec) });
                    keptCount++;
                }

                if (keptCount > 0) anyValid = true;
                var notes = new List<string>();
                if (droppedMenuCount > 0) notes.Add($"dropped {droppedMenuCount} menu/settings");
                if (droppedStaleCount > 0) notes.Add($"dropped {droppedStaleCount} stale counter");
                var noteSuffix = notes.Count > 0 ? $" ({string.Join(", ", notes)})" : "";
                Console.WriteLine($"        extracted {keptCount} run(s){noteSuffix}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastError = ex;
                Console.Error.WriteLine($"        warning: Azure OpenAI chunk failed: {ex.Message}");
            }
        }

        if (succeeded == 0)
        {
            throw new InvalidOperationException(
                lastError is null
                    ? "All Azure OpenAI analysis requests failed."
                    : $"All Azure OpenAI analysis requests failed. Last error: {lastError.Message}",
                lastError);
        }

        return anyValid || runs.Count > 0
            ? new GeminiExtractionDto { IsValidBenchmark = true, TestCpu = testCpu, Runs = runs, Usage = totalUsage }
            : new GeminiExtractionDto { IsValidBenchmark = false, RejectReason = lastRejectReason ?? "No valid benchmark runs found.", TestCpu = testCpu, Usage = totalUsage };
    }

    public async Task<object> BuildResponsesRequestAsync(
        YouTubeVideoMetadata video,
        IReadOnlyList<ExtractedChapterFrames> chapterChunk,
        string systemPrompt,
        string? gpuHint,
        bool isFullVideoMode,
        CancellationToken ct = default)
    {
        var content = new List<object>();

        for (var i = 0; i < chapterChunk.Count; i++)
        {
            var clip = chapterChunk[i];
            for (var f = 0; f < clip.Frames.Count; f++)
            {
                var frame = clip.Frames[f];
                var bytes = await File.ReadAllBytesAsync(frame.FilePath, ct);
                var dataUrl = $"data:image/jpeg;base64,{Convert.ToBase64String(bytes)}";

                var caption = isFullVideoMode
                    ? $"Sample frame {f + 1}/{clip.Frames.Count} @{frame.TimestampSec}s"
                    : $"Clip {i + 1}: '{clip.Chapter.Title}' | frame {f + 1}/{clip.Frames.Count} @{frame.TimestampSec}s";

                content.Add(new { type = "input_text", text = caption });
                content.Add(new
                {
                    type = "input_image",
                    image_url = dataUrl,
                    detail = options.ImageDetail
                });
            }
        }

        content.Add(new { type = "input_text", text = BuildUserPrompt(video, gpuHint, chapterChunk, isFullVideoMode) });

        var payload = new Dictionary<string, object?>
        {
            ["model"] = options.Deployment,
            ["instructions"] = systemPrompt,
            ["input"] = new[]
            {
                new
                {
                    role = "user",
                    content = content.ToArray()
                }
            },
            ["max_output_tokens"] = options.MaxOutputTokens,
            ["text"] = new
            {
                format = new
                {
                    type = "json_schema",
                    name = "gpu_benchmark_extraction",
                    strict = true,
                    schema = StrictResponseSchema
                }
            }
        };

        if (!string.IsNullOrWhiteSpace(options.ReasoningEffort))
        {
            payload["reasoning"] = new { effort = options.ReasoningEffort.Trim().ToLowerInvariant() };
        }

        return payload;
    }

    public static GeminiUsageStats ExtractUsage(JsonElement root)
    {
        var status = root.TryGetProperty("status", out var statusEl) && statusEl.ValueKind == JsonValueKind.String
            ? statusEl.GetString()
            : null;
        string? finishReason = status;

        if (string.Equals(status, "incomplete", StringComparison.OrdinalIgnoreCase) &&
            root.TryGetProperty("incomplete_details", out var incompleteEl) &&
            incompleteEl.ValueKind == JsonValueKind.Object &&
            incompleteEl.TryGetProperty("reason", out var reasonEl) &&
            reasonEl.ValueKind == JsonValueKind.String)
        {
            finishReason = reasonEl.GetString();
        }

        if (!root.TryGetProperty("usage", out var usageEl) || usageEl.ValueKind != JsonValueKind.Object)
        {
            return new GeminiUsageStats(FinishReason: finishReason, RequestCount: 1);
        }

        static int ReadInt(JsonElement obj, string prop) =>
            obj.TryGetProperty(prop, out var el) && el.TryGetInt32(out var val) ? val : 0;

        var cachedTokens = 0;
        var imageTokens = 0;
        if (usageEl.TryGetProperty("input_tokens_details", out var inDetails) && inDetails.ValueKind == JsonValueKind.Object)
        {
            cachedTokens = ReadInt(inDetails, "cached_tokens");
            imageTokens = ReadInt(inDetails, "image_tokens");
        }

        var reasoningTokens = 0;
        if (usageEl.TryGetProperty("output_tokens_details", out var outDetails) && outDetails.ValueKind == JsonValueKind.Object)
        {
            reasoningTokens = ReadInt(outDetails, "reasoning_tokens");
        }

        return new GeminiUsageStats(
            PromptTokens: ReadInt(usageEl, "input_tokens"),
            CachedTokens: cachedTokens,
            CandidatesTokens: ReadInt(usageEl, "output_tokens"),
            ThoughtTokens: reasoningTokens,
            ToolUsePromptTokens: 0,
            TotalTokens: ReadInt(usageEl, "total_tokens"),
            FinishReason: finishReason,
            RequestCount: 1,
            ImageTokens: imageTokens);
    }

    public static GeminiExtractionDto ParseResponsesPayload(JsonElement root)
    {
        var usage = ExtractUsage(root);

        if (root.TryGetProperty("error", out var errorEl) && errorEl.ValueKind == JsonValueKind.Object)
        {
            var errMsg = errorEl.TryGetProperty("message", out var msgEl) ? msgEl.GetString() : errorEl.GetRawText();
            throw new InvalidOperationException($"Azure OpenAI returned error: {errMsg}");
        }

        string? jsonText = null;
        string? refusalText = null;

        if (root.TryGetProperty("output", out var outputEl) && outputEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in outputEl.EnumerateArray())
            {
                var itemType = item.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
                if (!string.Equals(itemType, "message", StringComparison.OrdinalIgnoreCase)) continue;
                if (!item.TryGetProperty("content", out var contentEl) || contentEl.ValueKind != JsonValueKind.Array) continue;

                foreach (var part in contentEl.EnumerateArray())
                {
                    var partType = part.TryGetProperty("type", out var ptEl) ? ptEl.GetString() : null;
                    if (string.Equals(partType, "refusal", StringComparison.OrdinalIgnoreCase) &&
                        part.TryGetProperty("refusal", out var rEl) &&
                        !string.IsNullOrWhiteSpace(rEl.GetString()))
                    {
                        refusalText = rEl.GetString();
                    }
                    else if (string.Equals(partType, "output_text", StringComparison.OrdinalIgnoreCase) &&
                             part.TryGetProperty("text", out var txtEl) &&
                             !string.IsNullOrWhiteSpace(txtEl.GetString()))
                    {
                        jsonText = txtEl.GetString();
                    }
                }
            }
        }

        if (refusalText is not null && jsonText is null)
        {
            return new GeminiExtractionDto
            {
                IsValidBenchmark = false,
                RejectReason = $"Model refused request: {refusalText}",
                Usage = usage
            };
        }

        if (string.IsNullOrWhiteSpace(jsonText))
        {
            throw new InvalidOperationException(
                $"Azure OpenAI returned empty output_text (finishReason={usage.FinishReason ?? "unknown"}).");
        }

        var trimmed = jsonText.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var nl = trimmed.IndexOf('\n');
            var end = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (nl >= 0 && end > nl) trimmed = trimmed[(nl + 1)..end].Trim();
        }

        var dto = JsonSerializer.Deserialize<GeminiExtractionDto>(trimmed, JsonOptions)
            ?? throw new JsonException("Failed to deserialize Azure OpenAI JSON.");
        return dto with { Usage = usage };
    }

    private async Task<GeminiExtractionDto> CallResponsesApiAsync(string jsonPayload, CancellationToken ct)
    {
        var endpoint = ResolveResponsesEndpoint(options.Endpoint);

        for (var attempt = 0; attempt <= MaxRetries; attempt++)
        {
            await WaitForRateLimitSlotAsync(ct);

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Add("api-key", options.ApiKey);
            request.Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

            using var response = await httpClient.SendAsync(request, ct);
            _lastRequestAt = DateTimeOffset.UtcNow;
            var body = await response.Content.ReadAsStringAsync(ct);

            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(body);
                var usage = ExtractUsage(doc.RootElement);
                _sessionUsage = _sessionUsage.Add(usage);

                if (usage.HasTokens || !string.IsNullOrWhiteSpace(usage.FinishReason))
                {
                    Console.WriteLine($"        tokens: {ConsoleOutput.FormatUsage(usage)}");
                }

                if (string.Equals(usage.FinishReason, "max_output_tokens", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"Azure OpenAI hit max_output_tokens ({options.MaxOutputTokens}) without retrying. Increase AzureOpenAI__MaxOutputTokens or lower ClipsPerRequest.");
                }

                try
                {
                    return ParseResponsesPayload(doc.RootElement);
                }
                catch (JsonException ex) when (attempt < MaxRetries)
                {
                    var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
                    Console.Error.WriteLine($"        Azure OpenAI returned malformed JSON ({ex.Message}), retrying in {delay.TotalSeconds:0}s...");
                    await Task.Delay(delay, ct);
                    continue;
                }
            }

            if ((response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500) && attempt < MaxRetries)
            {
                var delay = GetRetryDelay(response, attempt);
                Console.Error.WriteLine($"        Azure OpenAI HTTP {(int)response.StatusCode}, retrying in {delay.TotalSeconds:0}s...");
                await Task.Delay(delay, ct);
                continue;
            }

            var excerpt = body.Length > 500 ? body[..500] : body;
            throw new InvalidOperationException($"Azure OpenAI API failed ({(int)response.StatusCode}): {excerpt}");
        }

        throw new InvalidOperationException("Azure OpenAI API request exhausted retries.");
    }

    private async Task WaitForRateLimitSlotAsync(CancellationToken ct)
    {
        if (options.RequestsPerMinute <= 0 || _lastRequestAt is null) return;

        var minInterval = TimeSpan.FromSeconds(60.0 / options.RequestsPerMinute);
        var elapsed = DateTimeOffset.UtcNow - _lastRequestAt.Value;
        var remaining = minInterval - elapsed;
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, ct);
        }
    }

    private static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        if (response.Headers.RetryAfter?.Delta is { } headerDelay && headerDelay > TimeSpan.Zero)
        {
            return TimeSpan.FromSeconds(Math.Min(headerDelay.TotalSeconds, MaxRetryDelaySeconds));
        }

        return TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
    }

    private string BuildUserPrompt(
        YouTubeVideoMetadata video,
        string? gpuHint,
        IReadOnlyList<ExtractedChapterFrames> chapterChunk,
        bool isFullVideoMode)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Title: {video.Title}");
        sb.AppendLine($"Channel: {video.ChannelName} | Published: {video.PublishedAt:yyyy-MM-dd}");
        if (!string.IsNullOrWhiteSpace(gpuHint)) sb.AppendLine($"GPU hint (single-GPU): {gpuHint}");

        var maxDesc = isFullVideoMode
            ? Math.Max(options.MaxDescriptionChars, 1000)
            : options.MaxDescriptionChars;
        var cleanedDesc = GeminiClient.CleanDescription(video.Description, maxDesc, stripTimestamps: !isFullVideoMode);
        if (!string.IsNullOrWhiteSpace(cleanedDesc))
        {
            sb.AppendLine($"Description:\n{cleanedDesc}");
        }

        if (isFullVideoMode)
        {
            sb.AppendLine("\nAnalyze all sampled screenshots from the video and extract all valid desktop GPU benchmark runs.");
        }
        else if (chapterChunk.Count == 1)
        {
            var ch = chapterChunk[0].Chapter;
            sb.AppendLine($"\nInspect ONLY Clip 1 ('{ch.Title}', {ch.StartSec}s..{ch.EndSec}s). Use the exact '@Xs' timestamp from the chosen frame label.");
        }
        else
        {
            sb.AppendLine($"\nExtract runs for ALL {chapterChunk.Count} clip(s) above (at most 1 run per GPU per clip). Use the exact '@Xs' timestamp from each chosen frame label. is_valid_benchmark=true if >=1 valid run.");
        }

        return sb.ToString();
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            throw new InvalidOperationException(
                "Azure OpenAI endpoint is not set (set AZURE_OPENAI_ENDPOINT, AzureOpenAI:Endpoint, or appsettings.Local.json).");
        }

        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new InvalidOperationException(
                "Azure OpenAI API key is not set (set AZURE_OPENAI_API_KEY, AzureOpenAI:ApiKey, or appsettings.Local.json).");
        }

        if (string.IsNullOrWhiteSpace(options.Deployment))
        {
            throw new InvalidOperationException(
                "Azure OpenAI deployment name is not set (set AZURE_OPENAI_DEPLOYMENT, AzureOpenAI:Deployment, or appsettings.Local.json).");
        }
    }

    // OpenAI strict JSON Schema requires:
    // - lowercase types
    // - additionalProperties: false on every object
    // - every property listed in required (nullable fields use ["<type>", "null"])
    public static readonly object StrictResponseSchema = new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "is_valid_benchmark", "reject_reason", "test_cpu", "runs" },
        properties = new
        {
            is_valid_benchmark = new { type = "boolean" },
            reject_reason = new { type = new[] { "string", "null" } },
            test_cpu = new { type = new[] { "string", "null" } },
            runs = new
            {
                type = "array",
                items = new
                {
                    type = "object",
                    additionalProperties = false,
                    required = new[]
                    {
                        "gpu_slug", "game_slug", "game_title", "game_release_year",
                        "resolution", "preset", "upscaler_tech", "upscaler_mode",
                        "frame_gen_mode", "rt_level", "avg_fps", "low_1pct", "live_fps",
                        "source_type", "is_menu_or_settings_visible", "scene_type",
                        "is_cpu_bottlenecked", "warning_flag", "timestamp_sec"
                    },
                    properties = new
                    {
                        gpu_slug = new { type = "string" },
                        game_slug = new { type = "string" },
                        game_title = new { type = "string" },
                        game_release_year = new { type = new[] { "integer", "null" } },
                        resolution = new { type = "string", @enum = new[] { "1080p", "1440p", "4k" } },
                        preset = new { type = "string", @enum = new[] { "low", "medium", "high", "ultra", "max", "custom" } },
                        upscaler_tech = new { type = "string", @enum = new[] { "native", "dlss", "fsr", "xess", "tsr" } },
                        upscaler_mode = new { type = "string", @enum = new[] { "native", "ultra_quality", "quality", "balanced", "performance", "ultra_performance" } },
                        frame_gen_mode = new { type = "string", @enum = new[] { "off", "2x", "3x", "4x", "6x" } },
                        rt_level = new { type = "string", @enum = new[] { "off", "rt", "path_tracing" } },
                        avg_fps = new { type = "integer" },
                        low_1pct = new { type = new[] { "integer", "null" } },
                        live_fps = new { type = new[] { "integer", "null" } },
                        source_type = new { type = "string", @enum = new[] { "chart", "overlay" } },
                        is_menu_or_settings_visible = new { type = "boolean" },
                        scene_type = new { type = "string", @enum = new[] { "gameplay", "chart", "menu", "cutscene", "other" } },
                        is_cpu_bottlenecked = new { type = "boolean" },
                        warning_flag = new { type = new[] { "string", "null" } },
                        timestamp_sec = new { type = "integer" }
                    }
                }
            }
        }
    };
}

public sealed class AzureFrameBenchmarkAnalyzer(
    VideoFrameExtractor frameExtractor,
    AzureOpenAiClient azureClient) : IBenchmarkAnalyzer
{
    public string ProviderName => "AzureOpenAI";
    public string ModelName => azureClient.Options.Deployment;
    public int TailWindowSec => azureClient.Options.TailWindowSec;
    public bool AllowFullVideoFallback => azureClient.Options.AllowFullVideoFallback;
    public int MaxFullVideoDurationSec => azureClient.Options.MaxFullVideoDurationSec;
    public GeminiUsageStats SessionUsage => azureClient.SessionUsage;

    public async Task<GeminiExtractionDto> AnalyzeVideoAsync(
        YouTubeVideoMetadata video,
        IReadOnlyList<VideoChapter> chapters,
        IReadOnlyList<GpuDto> knownGpus,
        IReadOnlyList<GameDto> knownGames,
        string? gpuHintSlug = null,
        CancellationToken ct = default)
    {
        Console.WriteLine($"  -> Extracting frames with yt-dlp + ffmpeg for '{video.VideoId}'...");
        using var extracted = await frameExtractor.ExtractFramesAsync(video, chapters, ct);
        Console.WriteLine($"     extracted {extracted.TotalFrameCount} frame(s) across {extracted.Chapters.Count} clip(s) into '{extracted.TempDirectory}'");

        var pass1 = await azureClient.AnalyzeExtractedFramesAsync(video, extracted, knownGpus, knownGames, gpuHintSlug, ct);

        if (!frameExtractor.Options.EnableMidpointFallback || extracted.IsFullVideoMode || chapters.Count == 0)
        {
            return pass1;
        }

        var missedChapters = FindMissedChapters(chapters, pass1.Runs, frameExtractor.Options.MinFallbackChapterDurationSec);
        if (missedChapters.Count == 0)
        {
            return pass1;
        }

        Console.WriteLine(
            $"  -> Midpoint fallback: {missedChapters.Count}/{chapters.Count} chapter(s) had no valid gameplay/chart run; sampling earlier frames...");

        try
        {
            using var fallbackExtracted = await frameExtractor.ExtractMidpointFallbackFramesAsync(video, missedChapters, ct);
            if (fallbackExtracted.TotalFrameCount == 0)
            {
                return pass1;
            }

            Console.WriteLine($"     extracted {fallbackExtracted.TotalFrameCount} fallback frame(s) across {fallbackExtracted.Chapters.Count} chapter(s) into '{fallbackExtracted.TempDirectory}'");
            var pass2 = await azureClient.AnalyzeExtractedFramesAsync(video, fallbackExtracted, knownGpus, knownGames, gpuHintSlug, ct);

            var mergedRuns = new List<GeminiBenchmarkRunDto>(pass1.Runs.Count + pass2.Runs.Count);
            mergedRuns.AddRange(pass1.Runs);
            mergedRuns.AddRange(pass2.Runs);

            var combinedUsage = (pass1.Usage ?? GeminiUsageStats.Empty).Add(pass2.Usage);
            var testCpu = !string.IsNullOrWhiteSpace(pass1.TestCpu) ? pass1.TestCpu : pass2.TestCpu;
            var anyValid = pass1.IsValidBenchmark || pass2.IsValidBenchmark || mergedRuns.Count > 0;

            return anyValid
                ? new GeminiExtractionDto { IsValidBenchmark = true, TestCpu = testCpu, Runs = mergedRuns, Usage = combinedUsage }
                : new GeminiExtractionDto { IsValidBenchmark = false, RejectReason = pass2.RejectReason ?? pass1.RejectReason, TestCpu = testCpu, Usage = combinedUsage };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.Error.WriteLine($"  [warn] Midpoint fallback failed: {ex.Message}");
            return pass1;
        }
    }

    public static IReadOnlyList<VideoChapter> FindMissedChapters(
        IReadOnlyList<VideoChapter> chapters,
        IReadOnlyList<GeminiBenchmarkRunDto> runs,
        int minFallbackChapterDurationSec)
    {
        var minDuration = Math.Max(5, minFallbackChapterDurationSec);
        var validTimestamps = runs
            .Where(r => r.SceneType?.Trim().ToLowerInvariant() is "gameplay" or "chart")
            .Select(r => r.TimestampSec)
            .ToList();

        var missed = new List<VideoChapter>();
        foreach (var ch in chapters)
        {
            var matched = validTimestamps.Any(ts => ts >= ch.StartSec - 5 && ts <= ch.EndSec + 5);
            if (matched) continue;

            if (ch.EffectiveFullEndSec - ch.EffectiveFullStartSec >= minDuration)
            {
                missed.Add(ch);
            }
        }

        return missed;
    }
}
