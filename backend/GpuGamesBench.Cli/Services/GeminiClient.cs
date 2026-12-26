using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Services;

public sealed partial class GeminiClient(HttpClient httpClient, GeminiOptions options)
{
    private const string GeminiApiBase = "https://generativelanguage.googleapis.com/v1beta";
    private const int MaxRetries = 2;
    private const int MaxClipsPerRequestLimit = 10;
    private const int MaxInlineBatchPayloadBytes = 19 * 1024 * 1024;
    private const int MaxRetryDelaySeconds = 60;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private DateTimeOffset? _lastRequestAt;
    private GeminiUsageStats _sessionUsage = GeminiUsageStats.Empty;

    public GeminiUsageStats SessionUsage => _sessionUsage;

    public void ResetSessionUsage() => _sessionUsage = GeminiUsageStats.Empty;

    [GeneratedRegex(@"(\d+(?:\.\d+)?)s", RegexOptions.IgnoreCase)]
    private static partial Regex SecondsDurationRegex();

    [GeneratedRegex(@"https?://\S+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlRegex();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex MultiSpaceRegex();

    public IReadOnlyList<IReadOnlyList<VideoChapter>> ChunkChapters(IReadOnlyList<VideoChapter> chapters)
    {
        if (chapters.Count == 0) return [];

        var size = Math.Clamp(options.ClipsPerRequest, 1, MaxClipsPerRequestLimit);
        var chunks = new List<IReadOnlyList<VideoChapter>>((chapters.Count + size - 1) / size);
        for (var i = 0; i < chapters.Count; i += size)
        {
            chunks.Add(chapters.Skip(i).Take(size).ToList());
        }
        return chunks;
    }

    public async Task<GeminiExtractionDto> AnalyzeVideoAsync(
        YouTubeVideoMetadata video,
        IReadOnlyList<VideoChapter> chapters,
        IReadOnlyList<GpuDto> knownGpus,
        IReadOnlyList<GameDto> knownGames,
        string? gpuHintSlug = null,
        CancellationToken ct = default)
    {
        EnsureApiKey();

        var systemPrompt = BuildSystemPrompt(knownGpus, knownGames);

        if (chapters.Count == 0)
        {
            Console.WriteLine($"  -> Gemini ({options.Model}) analyzing full video in AUTO mode (fps={options.VideoFps.ToString("0.##", CultureInfo.InvariantCulture)}, maxOut={options.MaxOutputTokens})...");
            var payload = JsonSerializer.Serialize(BuildGenerateContentRequest(video, null, systemPrompt, gpuHintSlug));
            return await CallGeminiAsync(payload, ct);
        }

        var chunks = ChunkChapters(chapters);
        Console.WriteLine($"  -> Gemini ({options.Model}) analyzing {chapters.Count} chapter tail clip(s) in {chunks.Count} bundled request(s) (fps={options.VideoFps.ToString("0.##", CultureInfo.InvariantCulture)}, maxOut={options.MaxOutputTokens}, up to {Math.Clamp(options.ClipsPerRequest, 1, MaxClipsPerRequestLimit)} clips/req)...");

        return await AnalyzeChapterChunksAsync(video, chunks, systemPrompt, gpuHintSlug, ct);
    }

    public object BuildBatchRequestObject(
        YouTubeVideoMetadata video,
        IReadOnlyList<VideoChapter>? chaptersChunk,
        IReadOnlyList<GpuDto> knownGpus,
        IReadOnlyList<GameDto> knownGames,
        string? gpuHintSlug = null) =>
        BuildGenerateContentRequest(video, chaptersChunk, BuildSystemPrompt(knownGpus, knownGames), gpuHintSlug);

    public async Task<string> SubmitBatchJobAsync(
        string displayName,
        IReadOnlyList<GeminiBatchItem> items,
        CancellationToken ct = default)
    {
        EnsureApiKey();
        if (items.Count == 0)
        {
            throw new InvalidOperationException("Cannot submit an empty Gemini Batch API job.");
        }

        var endpoint = $"{GeminiApiBase}/models/{Uri.EscapeDataString(options.Model)}:batchGenerateContent";
        var jsonPayload = JsonSerializer.Serialize(new
        {
            batch = new
            {
                display_name = displayName,
                input_config = new
                {
                    requests = new
                    {
                        requests = items.Select(item => new
                        {
                            request = item.Request,
                            metadata = new { key = item.Key }
                        }).ToArray()
                    }
                }
            }
        });

        var payloadBytes = Encoding.UTF8.GetByteCount(jsonPayload);
        if (payloadBytes > MaxInlineBatchPayloadBytes)
        {
            throw new InvalidOperationException(
                $"Inline Batch API payload is {payloadBytes / (1024.0 * 1024.0):0.0} MB (limit ~20 MB). Split the URL file into smaller batches.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Add("x-goog-api-key", options.ApiKey);
        request.Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

        using var response = await httpClient.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            var excerpt = body.Length > 500 ? body[..500] : body;
            throw new InvalidOperationException($"Gemini Batch submit failed ({(int)response.StatusCode}): {excerpt}");
        }

        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("name", out var nameEl) || string.IsNullOrWhiteSpace(nameEl.GetString()))
        {
            throw new InvalidOperationException("Gemini Batch submit response did not include a job 'name'.");
        }

        return nameEl.GetString()!;
    }

    public async Task<GeminiBatchStatus> GetBatchJobAsync(
        string batchName,
        IReadOnlyList<string> expectedKeys,
        CancellationToken ct = default)
    {
        EnsureApiKey();

        var normalizedName = batchName.Trim().TrimStart('/');
        if (!normalizedName.StartsWith("batches/", StringComparison.OrdinalIgnoreCase))
        {
            normalizedName = $"batches/{normalizedName}";
        }

        var endpoint = $"{GeminiApiBase}/{normalizedName}";
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Add("x-goog-api-key", options.ApiKey);

        using var response = await httpClient.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            var excerpt = body.Length > 500 ? body[..500] : body;
            throw new InvalidOperationException($"Gemini Batch status failed ({(int)response.StatusCode}): {excerpt}");
        }

        using var doc = JsonDocument.Parse(body);
        return ParseBatchStatus(doc.RootElement, normalizedName, expectedKeys);
    }

    public static GeminiBatchStatus ParseBatchStatus(
        JsonElement root,
        string fallbackName,
        IReadOnlyList<string> expectedKeys)
    {
        var name = root.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
            ? nameEl.GetString() ?? fallbackName
            : fallbackName;

        var state = ExtractBatchState(root);
        var done = (root.TryGetProperty("done", out var doneEl) && doneEl.ValueKind == JsonValueKind.True) ||
                   IsTerminalState(state);

        string? errorMessage = null;
        if (root.TryGetProperty("error", out var errEl) && errEl.ValueKind == JsonValueKind.Object)
        {
            errorMessage = errEl.TryGetProperty("message", out var msgEl) ? msgEl.GetString() : errEl.GetRawText();
        }

        var results = new List<GeminiBatchItemResult>();
        if (TryFindInlinedResponsesArray(root, out var responsesArray))
        {
            var idx = 0;
            foreach (var item in responsesArray.EnumerateArray())
            {
                var key = idx < expectedKeys.Count ? expectedKeys[idx] : $"req-{idx}";
                if (item.TryGetProperty("metadata", out var metaEl) &&
                    metaEl.TryGetProperty("key", out var keyEl) &&
                    keyEl.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(keyEl.GetString()))
                {
                    key = keyEl.GetString()!;
                }

                if (item.TryGetProperty("error", out var itemErr) && itemErr.ValueKind == JsonValueKind.Object)
                {
                    var errText = itemErr.TryGetProperty("message", out var m) ? m.GetString() : itemErr.GetRawText();
                    results.Add(new GeminiBatchItemResult(key, null, errText ?? "Batch item error."));
                }
                else if (item.TryGetProperty("response", out var itemResp) && itemResp.ValueKind == JsonValueKind.Object)
                {
                    var usage = ExtractUsageMetadata(itemResp);
                    try
                    {
                        var extraction = ParseGenerateContentResponse(itemResp);
                        results.Add(new GeminiBatchItemResult(key, extraction, null, extraction.Usage ?? usage));
                    }
                    catch (Exception ex)
                    {
                        results.Add(new GeminiBatchItemResult(key, null, ex.Message, usage));
                    }
                }
                else
                {
                    results.Add(new GeminiBatchItemResult(key, null, "Batch item contained neither response nor error."));
                }

                idx++;
            }
        }

        return new GeminiBatchStatus(name, state, done, errorMessage, results);
    }

    public static bool IsSucceededState(string state) =>
        state.EndsWith("_SUCCEEDED", StringComparison.OrdinalIgnoreCase);

    public static bool IsFailedTerminalState(string state) =>
        state.EndsWith("_FAILED", StringComparison.OrdinalIgnoreCase) ||
        state.EndsWith("_CANCELLED", StringComparison.OrdinalIgnoreCase) ||
        state.EndsWith("_EXPIRED", StringComparison.OrdinalIgnoreCase);

    private static bool IsTerminalState(string state) =>
        IsSucceededState(state) || IsFailedTerminalState(state);

    public static int NormalizeTimestampForChapters(int reported, IReadOnlyList<VideoChapter> chapters)
    {
        if (chapters.Count == 0) return Math.Max(0, reported);
        if (chapters.Count == 1)
        {
            var ch = chapters[0];
            return AdjustSingleChapterTimestamp(reported, ch.StartSec, ch.EndSec - ch.StartSec);
        }

        if (reported < 0) return chapters[0].StartSec;
        return reported;
    }

    public static string CleanDescription(string? description, int maxChars, bool stripTimestamps)
    {
        if (string.IsNullOrWhiteSpace(description) || maxChars <= 0) return "";

        var lines = description.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var kept = new List<string>(lines.Length);

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (stripTimestamps && ChapterParser.IsTimestampLine(line)) continue;

            line = UrlRegex().Replace(line, "").Trim();
            line = MultiSpaceRegex().Replace(line, " ").Trim('-', '–', '—', '|', ':', ' ');
            if (line.Length == 0) continue;

            kept.Add(line);
        }

        var joined = string.Join('\n', kept);
        return joined.Length <= maxChars ? joined : joined[..maxChars].TrimEnd();
    }

    private async Task<GeminiExtractionDto> AnalyzeChapterChunksAsync(
        YouTubeVideoMetadata video,
        IReadOnlyList<IReadOnlyList<VideoChapter>> chunks,
        string systemPrompt,
        string? gpuHintSlug,
        CancellationToken ct)
    {
        var runs = new List<GeminiBenchmarkRunDto>();
        var totalUsage = GeminiUsageStats.Empty;
        string? testCpu = null;
        string? lastRejectReason = null;
        var anyValid = false;
        var succeeded = 0;

        for (var i = 0; i < chunks.Count; i++)
        {
            var chunk = chunks[i];
            var rangeLabel = chunk.Count == 1
                ? $"{chunk[0].StartSec}s-{chunk[0].EndSec}s: {chunk[0].Title}"
                : $"{chunk.Count} clips ({chunk[0].StartSec}s..{chunk[^1].EndSec}s)";
            Console.WriteLine($"     [{i + 1}/{chunks.Count}] {rangeLabel}");

            try
            {
                var payload = JsonSerializer.Serialize(BuildGenerateContentRequest(video, chunk, systemPrompt, gpuHintSlug));
                var result = await CallGeminiAsync(payload, ct);
                totalUsage = totalUsage.Add(result.Usage);
                succeeded++;
                testCpu ??= string.IsNullOrWhiteSpace(result.TestCpu) ? null : result.TestCpu;

                if (!result.IsValidBenchmark && result.Runs.Count == 0)
                {
                    lastRejectReason = result.RejectReason;
                    Console.WriteLine($"        skipped: {result.RejectReason ?? "not a valid benchmark batch"}");
                    continue;
                }

                anyValid = true;
                foreach (var run in result.Runs)
                {
                    var ts = NormalizeTimestampForChapters(run.TimestampSec, chunk);
                    runs.Add(run with { TimestampSec = ts });
                }

                Console.WriteLine($"        extracted {result.Runs.Count} run(s)");
            }
            catch (DailyQuotaExhaustedException)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Console.Error.WriteLine($"        warning: batch chunk failed: {ex.Message}");
            }
        }

        if (succeeded == 0)
        {
            throw new InvalidOperationException("All Gemini analysis requests failed.");
        }

        return anyValid || runs.Count > 0
            ? new GeminiExtractionDto { IsValidBenchmark = true, TestCpu = testCpu, Runs = runs, Usage = totalUsage }
            : new GeminiExtractionDto { IsValidBenchmark = false, RejectReason = lastRejectReason ?? "No valid benchmark runs found.", TestCpu = testCpu, Usage = totalUsage };
    }

    private object BuildGenerateContentRequest(
        YouTubeVideoMetadata video,
        IReadOnlyList<VideoChapter>? chaptersChunk,
        string systemPrompt,
        string? gpuHint)
    {
        var videoUrl = $"https://www.youtube.com/watch?v={video.VideoId}";
        var parts = new List<object>();

        if (chaptersChunk is null || chaptersChunk.Count == 0)
        {
            parts.Add(new
            {
                fileData = new { fileUri = videoUrl, mimeType = "video/mp4" },
                videoMetadata = new { fps = options.VideoFps }
            });
            parts.Add(new { text = BuildUserPrompt(video, gpuHint, null) });
        }
        else
        {
            for (var i = 0; i < chaptersChunk.Count; i++)
            {
                var ch = chaptersChunk[i];
                parts.Add(new { text = $"Clip {i + 1}: '{ch.Title}' ({ch.StartSec}s..{ch.EndSec}s)" });
                parts.Add(new
                {
                    fileData = new { fileUri = videoUrl, mimeType = "video/mp4" },
                    videoMetadata = new
                    {
                        startOffset = $"{ch.StartSec}s",
                        endOffset = $"{ch.EndSec}s",
                        fps = options.VideoFps
                    }
                });
            }

            parts.Add(new { text = BuildUserPrompt(video, gpuHint, chaptersChunk) });
        }

        return new
        {
            systemInstruction = new { parts = new[] { new { text = systemPrompt } } },
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = parts.ToArray()
                }
            },
            generationConfig = new
            {
                thinkingConfig = new { thinkingLevel = options.ThinkingLevel },
                maxOutputTokens = options.MaxOutputTokens,
                responseMimeType = "application/json",
                responseSchema = ResponseSchema
            }
        };
    }

    private async Task<GeminiExtractionDto> CallGeminiAsync(string jsonPayload, CancellationToken ct)
    {
        var endpoint = $"{GeminiApiBase}/models/{Uri.EscapeDataString(options.Model)}:generateContent";

        for (var attempt = 0; attempt <= MaxRetries; attempt++)
        {
            await WaitForRateLimitSlotAsync(ct);

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Add("x-goog-api-key", options.ApiKey);
            request.Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

            using var response = await httpClient.SendAsync(request, ct);
            _lastRequestAt = DateTimeOffset.UtcNow;
            var body = await response.Content.ReadAsStringAsync(ct);

            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(body);
                var usage = ExtractUsageMetadata(doc.RootElement);
                _sessionUsage = _sessionUsage.Add(usage);

                if (usage.HasTokens || !string.IsNullOrWhiteSpace(usage.FinishReason))
                {
                    Console.WriteLine($"        tokens: {ConsoleOutput.FormatUsage(usage)}");
                }

                if (string.Equals(usage.FinishReason, "MAX_TOKENS", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"Gemini hit maxOutputTokens ({options.MaxOutputTokens}) without retrying (finishReason=MAX_TOKENS). Increase Gemini__MaxOutputTokens or lower ClipsPerRequest.");
                }

                try
                {
                    return ParseGenerateContentResponse(doc.RootElement);
                }
                catch (JsonException ex) when (attempt < MaxRetries && !IsNonRetryableFinishReason(usage.FinishReason))
                {
                    var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
                    Console.Error.WriteLine($"        Gemini returned malformed JSON ({ex.Message}), retrying in {delay.TotalSeconds:0}s...");
                    await Task.Delay(delay, ct);
                    continue;
                }
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests && IsDailyQuotaExhausted(body, out var quotaMsg))
            {
                throw new DailyQuotaExhaustedException(quotaMsg);
            }

            if ((response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500) && attempt < MaxRetries)
            {
                var delay = GetRetryDelay(response, body, attempt);
                Console.Error.WriteLine($"        Gemini HTTP {(int)response.StatusCode}, retrying in {delay.TotalSeconds:0}s...");
                await Task.Delay(delay, ct);
                continue;
            }

            var excerpt = body.Length > 400 ? body[..400] : body;
            throw new InvalidOperationException($"Gemini API failed ({(int)response.StatusCode}): {excerpt}");
        }

        throw new InvalidOperationException("Gemini API request exhausted retries.");
    }

    private static bool IsNonRetryableFinishReason(string? finishReason) =>
        finishReason is not null && (
            finishReason.Equals("MAX_TOKENS", StringComparison.OrdinalIgnoreCase) ||
            finishReason.Equals("SAFETY", StringComparison.OrdinalIgnoreCase) ||
            finishReason.Equals("RECITATION", StringComparison.OrdinalIgnoreCase) ||
            finishReason.Equals("BLOCKLIST", StringComparison.OrdinalIgnoreCase) ||
            finishReason.Equals("PROHIBITED_CONTENT", StringComparison.OrdinalIgnoreCase) ||
            finishReason.Equals("SPII", StringComparison.OrdinalIgnoreCase));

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

    private static TimeSpan GetRetryDelay(HttpResponseMessage response, string body, int attempt)
    {
        if (response.Headers.RetryAfter?.Delta is { } headerDelay && headerDelay > TimeSpan.Zero)
        {
            return TimeSpan.FromSeconds(Math.Min(headerDelay.TotalSeconds, MaxRetryDelaySeconds));
        }

        if (TryExtractRetryDelaySeconds(body, out var bodySeconds) && bodySeconds > 0)
        {
            return TimeSpan.FromSeconds(Math.Min(Math.Ceiling(bodySeconds), MaxRetryDelaySeconds));
        }

        return TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
    }

    private static bool IsDailyQuotaExhausted(string body, out string message)
    {
        message = "";
        if (body.Contains("GenerateRequestsPerDay", StringComparison.OrdinalIgnoreCase) ||
            body.Contains("requests per day", StringComparison.OrdinalIgnoreCase))
        {
            message = $"Gemini daily quota exhausted: {(body.Length > 300 ? body[..300] : body)}";
            return true;
        }

        if (TryExtractRetryDelaySeconds(body, out var seconds) && seconds > 120)
        {
            message = $"Gemini quota exhausted (retry in {TimeSpan.FromSeconds(seconds):hh\\:mm\\:ss}).";
            return true;
        }

        return false;
    }

    private static bool TryExtractRetryDelaySeconds(string body, out double seconds)
    {
        seconds = 0;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("error", out var error) ||
                !error.TryGetProperty("details", out var details) ||
                details.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (var detail in details.EnumerateArray())
            {
                if (detail.TryGetProperty("retryDelay", out var delayEl) && delayEl.ValueKind == JsonValueKind.String)
                {
                    var match = SecondsDurationRegex().Match(delayEl.GetString() ?? "");
                    if (match.Success && double.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out seconds))
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
            // Ignore non-JSON error payloads
        }

        return false;
    }

    private static string ExtractBatchState(JsonElement root)
    {
        if (root.TryGetProperty("metadata", out var meta) && meta.TryGetProperty("state", out var metaState) && metaState.ValueKind == JsonValueKind.String)
        {
            return metaState.GetString() ?? "UNKNOWN";
        }

        if (root.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String)
        {
            return state.GetString() ?? "UNKNOWN";
        }

        return "UNKNOWN";
    }

    private static bool TryFindInlinedResponsesArray(JsonElement root, out JsonElement array)
    {
        if (root.TryGetProperty("response", out var resp))
        {
            if (TryReadInlinedArray(resp, out array)) return true;
            if (resp.TryGetProperty("output", out var respOut) && TryReadInlinedArray(respOut, out array)) return true;
        }

        if (root.TryGetProperty("metadata", out var meta) &&
            meta.TryGetProperty("output", out var metaOut) &&
            TryReadInlinedArray(metaOut, out array))
        {
            return true;
        }

        array = default;
        return false;
    }

    private static bool TryReadInlinedArray(JsonElement container, out JsonElement array)
    {
        if (container.TryGetProperty("inlinedResponses", out var inlined))
        {
            if (inlined.ValueKind == JsonValueKind.Array)
            {
                array = inlined;
                return true;
            }

            if (inlined.ValueKind == JsonValueKind.Object &&
                inlined.TryGetProperty("inlinedResponses", out var nested) &&
                nested.ValueKind == JsonValueKind.Array)
            {
                array = nested;
                return true;
            }
        }

        array = default;
        return false;
    }

    public static GeminiUsageStats ExtractUsageMetadata(JsonElement root)
    {
        string? finishReason = null;
        if (root.TryGetProperty("candidates", out var candidates) &&
            candidates.ValueKind == JsonValueKind.Array &&
            candidates.GetArrayLength() > 0 &&
            candidates[0].TryGetProperty("finishReason", out var finishEl) &&
            finishEl.ValueKind == JsonValueKind.String)
        {
            finishReason = finishEl.GetString();
        }

        if (!root.TryGetProperty("usageMetadata", out var usageEl) || usageEl.ValueKind != JsonValueKind.Object)
        {
            return new GeminiUsageStats(FinishReason: finishReason, RequestCount: 1);
        }

        static int ReadInt(JsonElement obj, string prop) =>
            obj.TryGetProperty(prop, out var el) && el.TryGetInt32(out var val) ? val : 0;

        return new GeminiUsageStats(
            PromptTokens: ReadInt(usageEl, "promptTokenCount"),
            CachedTokens: ReadInt(usageEl, "cachedContentTokenCount"),
            CandidatesTokens: ReadInt(usageEl, "candidatesTokenCount"),
            ThoughtTokens: ReadInt(usageEl, "thoughtsTokenCount"),
            ToolUsePromptTokens: ReadInt(usageEl, "toolUsePromptTokenCount"),
            TotalTokens: ReadInt(usageEl, "totalTokenCount"),
            FinishReason: finishReason,
            RequestCount: 1);
    }

    public static GeminiExtractionDto ParseGenerateContentResponse(JsonElement root)
    {
        var usage = ExtractUsageMetadata(root);

        if (root.TryGetProperty("promptFeedback", out var feedback) && feedback.TryGetProperty("blockReason", out var reason))
        {
            return new GeminiExtractionDto
            {
                IsValidBenchmark = false,
                RejectReason = $"Blocked by Gemini safety filter: {reason.GetString()}",
                Usage = usage
            };
        }

        if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("Gemini returned no candidates.");
        }

        if (!candidates[0].TryGetProperty("content", out var content) || !content.TryGetProperty("parts", out var parts))
        {
            throw new InvalidOperationException($"Gemini returned candidate without content parts (finishReason={usage.FinishReason ?? "unknown"}).");
        }

        string? jsonText = null;
        foreach (var part in parts.EnumerateArray())
        {
            if (part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True) continue;
            if (part.TryGetProperty("text", out var text) && !string.IsNullOrWhiteSpace(text.GetString()))
            {
                jsonText = text.GetString();
            }
        }

        if (string.IsNullOrWhiteSpace(jsonText))
        {
            throw new InvalidOperationException($"Gemini returned empty JSON text (finishReason={usage.FinishReason ?? "unknown"}).");
        }

        var trimmed = jsonText.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var nl = trimmed.IndexOf('\n');
            var end = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (nl >= 0 && end > nl) trimmed = trimmed[(nl + 1)..end].Trim();
        }

        var dto = JsonSerializer.Deserialize<GeminiExtractionDto>(trimmed, JsonOptions)
            ?? throw new JsonException("Failed to deserialize Gemini JSON.");
        return dto with { Usage = usage };
    }

    private static int AdjustSingleChapterTimestamp(int reported, int chapterStart, int chapterLength)
    {
        if (reported < 0) return chapterStart;
        if (chapterStart > 0 && reported < chapterStart && reported <= chapterLength + 5) return chapterStart + reported;
        return reported;
    }

    private void EnsureApiKey()
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new InvalidOperationException("Gemini API key is not set (set GEMINI_API_KEY, Gemini:ApiKey, or appsettings.Local.json).");
        }
    }

    private static string BuildSystemPrompt(IReadOnlyList<GpuDto> gpus, IReadOnlyList<GameDto> games)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""
            Strict PC desktop GPU benchmark extractor. Output JSON only matching schema.
            Rules:
            1. Read avg_fps & low_1pct directly from overlay (Afterburner/RTSS/MangoHud/PresentMon) or bar chart.
            2. Never estimate low_1pct from live FPS; if missing, set null.
            3. Multi-GPU videos: output runs for all desktop GPUs shown.
            4. Ignore menus, loading, cutscenes, 30fps-locked UI (set scene_type accurately).
            5. Reject laptop/mobile GPUs; set is_valid_benchmark=false if no real desktop benchmark.
            6. Extract test_cpu if visible; set is_cpu_bottlenecked=true if clearly CPU-limited.
            7. timestamp_sec = absolute seconds from start of full video.
            8. warning_flag (<=48 chars) only for caveats like 'vram_limit' or 'preset_mismatch', else null.
            9. Standard 16:9 1080p/1440p/4k only. Never map 8K/720p/900p/5K/6K/ultrawide (21:9, 32:9); omit unsupported runs.
            10. DLAA or native-res AA -> upscaler_tech="native", upscaler_mode="native".
            11. Map Frame Gen accurately to off/2x/3x/4x/6x (never map 6x to 4x).
            12. Multi-clip request: at most 1 stabilized run per GPU per valid clip (prefer latest clear gameplay/chart frame).
            13. Preset mapping: map top presets (Extreme/Max/Insane/Nightmare) to "max" (Cyberpunk 2077 RT Overdrive -> "ultra" with rt_level="path_tracing"). If only 1-2 minor VRAM tweaks differ from the base preset (e.g. "Extreme / Ultra Textures", "Extreme / High Textures & Geometry"), keep preset="max" and set a short warning_flag (e.g. "textures_ultra", "tex_geom_high") instead of "custom". Use "custom" only for heavily mixed settings.
            14. Map XeSS UQ -> upscaler_mode="ultra_quality" and UQP/UP -> "ultra_performance".
            15. Omit runs with an artificial FPS cap / FPS lock (e.g., "60 FPS Lock", "70 FPS Lock", "FPS Cap") so uncapped GPU performance is not polluted.

            GPU SLUGS (exact):
            """);

        foreach (var gpu in gpus)
        {
            var mem = gpu.MemoryType.HasValue ? $" {gpu.MemoryType.Value.ToWire()}" : "";
            sb.AppendLine($"- {gpu.Slug} ({gpu.Vendor.ToWire()} {gpu.Name}, {gpu.VramGb}GB{mem})");
        }

        sb.AppendLine("\nGAME SLUGS (reuse if matching, else kebab-case):");
        foreach (var game in games)
        {
            sb.AppendLine($"- {game.Slug} | {game.Title}");
        }

        return sb.ToString();
    }

    private string BuildUserPrompt(YouTubeVideoMetadata video, string? gpuHint, IReadOnlyList<VideoChapter>? chaptersChunk)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Title: {video.Title}");
        sb.AppendLine($"Channel: {video.ChannelName} | Published: {video.PublishedAt:yyyy-MM-dd}");
        if (!string.IsNullOrWhiteSpace(gpuHint)) sb.AppendLine($"GPU hint (single-GPU): {gpuHint}");

        var isChapterMode = chaptersChunk is { Count: > 0 };
        var maxDesc = isChapterMode
            ? options.MaxDescriptionChars
            : Math.Max(options.MaxDescriptionChars, 1000);
        var cleanedDesc = CleanDescription(video.Description, maxDesc, stripTimestamps: isChapterMode);
        if (!string.IsNullOrWhiteSpace(cleanedDesc))
        {
            sb.AppendLine($"Description:\n{cleanedDesc}");
        }

        if (!isChapterMode)
        {
            sb.AppendLine("\nAnalyze the full video and extract all valid desktop GPU benchmark runs.");
        }
        else if (chaptersChunk!.Count == 1)
        {
            var ch = chaptersChunk[0];
            sb.AppendLine($"\nInspect ONLY Clip 1 ('{ch.Title}', {ch.StartSec}s..{ch.EndSec}s). Report absolute timestamp_sec.");
        }
        else
        {
            sb.AppendLine($"\nExtract runs for ALL {chaptersChunk.Count} clip(s) above. Report absolute timestamp_sec. is_valid_benchmark=true if >=1 valid run.");
        }

        return sb.ToString();
    }

    private static readonly object ResponseSchema = new
    {
        type = "OBJECT",
        required = new[] { "is_valid_benchmark", "runs" },
        properties = new
        {
            is_valid_benchmark = new { type = "BOOLEAN" },
            reject_reason = new { type = "STRING", nullable = true },
            test_cpu = new { type = "STRING", nullable = true },
            runs = new
            {
                type = "ARRAY",
                items = new
                {
                    type = "OBJECT",
                    required = new[]
                    {
                        "gpu_slug", "game_slug", "game_title", "resolution", "preset",
                        "upscaler_tech", "upscaler_mode", "frame_gen_mode", "rt_level",
                        "avg_fps", "source_type", "scene_type", "is_cpu_bottlenecked", "timestamp_sec"
                    },
                    properties = new
                    {
                        gpu_slug = new { type = "STRING" },
                        game_slug = new { type = "STRING" },
                        game_title = new { type = "STRING" },
                        game_release_year = new { type = "INTEGER", nullable = true },
                        resolution = new { type = "STRING", @enum = new[] { "1080p", "1440p", "4k" } },
                        preset = new { type = "STRING", @enum = new[] { "low", "medium", "high", "ultra", "max", "custom" } },
                        upscaler_tech = new { type = "STRING", @enum = new[] { "native", "dlss", "fsr", "xess" } },
                        upscaler_mode = new { type = "STRING", @enum = new[] { "native", "ultra_quality", "quality", "balanced", "performance", "ultra_performance" } },
                        frame_gen_mode = new { type = "STRING", @enum = new[] { "off", "2x", "3x", "4x", "6x" } },
                        rt_level = new { type = "STRING", @enum = new[] { "off", "rt", "path_tracing" } },
                        avg_fps = new { type = "INTEGER" },
                        low_1pct = new { type = "INTEGER", nullable = true },
                        source_type = new { type = "STRING", @enum = new[] { "chart", "overlay" } },
                        scene_type = new { type = "STRING", @enum = new[] { "gameplay", "chart", "menu", "cutscene", "other" } },
                        is_cpu_bottlenecked = new { type = "BOOLEAN" },
                        warning_flag = new { type = "STRING", nullable = true },
                        timestamp_sec = new { type = "INTEGER" }
                    }
                }
            }
        }
    };
}

public sealed class DailyQuotaExhaustedException(string message) : InvalidOperationException(message);
