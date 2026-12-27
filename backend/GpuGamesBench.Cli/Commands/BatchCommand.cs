using System.Globalization;
using System.Text.Json;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Cli.Services;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Commands;

public sealed class BatchCommand(VideoProcessingPipeline pipeline)
{
    private static readonly JsonSerializerOptions ManifestJsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public async Task<int> ExecuteAsync(Dictionary<string, string?> opts, CancellationToken ct = default)
    {
        var filePath = opts.GetValueOrDefault("file");
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return ConsoleOutput.Fail("Command 'batch' requires an existing --file <path-to-urls-file>.");
        }

        var mode = (opts.GetValueOrDefault("mode") ?? "sync").Trim().ToLowerInvariant();
        if (mode is not ("sync" or "api"))
        {
            return ConsoleOutput.Fail("Option '--mode' must be 'sync' or 'api'.");
        }

        var listResult = BatchListParser.Parse(await File.ReadAllTextAsync(filePath, ct));
        foreach (var w in listResult.Warnings) Console.WriteLine($"  [warn] {w}");
        if (listResult.Entries.Count == 0)
        {
            return ConsoleOutput.Fail($"No valid YouTube URLs found in '{filePath}'.");
        }

        var processOptions = VideoProcessOptions.FromCli(opts, pipeline.Analyzer);
        var catalog = await pipeline.LoadCatalogAsync(ct);

        if (mode == "api")
        {
            if (pipeline.Gemini is null || pipeline.GeminiOptions is null)
            {
                return ConsoleOutput.Fail("Option '--mode api' (async Batch API) is only supported with '--provider gemini'. Use '--mode sync' for Azure OpenAI.");
            }

            return await SubmitApiBatchAsync(listResult.Entries, opts.GetValueOrDefault("out"), opts.ContainsKey("wait"), processOptions, catalog, ct);
        }

        return await RunSyncBatchAsync(listResult.Entries, processOptions, catalog, ct);
    }

    public async Task<int> ExecuteCollectAsync(Dictionary<string, string?> opts, CancellationToken ct = default)
    {
        if (pipeline.Gemini is null || pipeline.GeminiOptions is null)
        {
            return ConsoleOutput.Fail("Command 'batch-collect' requires a Gemini API client (pass '--provider gemini').");
        }

        var jobFile = opts.GetValueOrDefault("job");
        if (string.IsNullOrWhiteSpace(jobFile) || !File.Exists(jobFile))
        {
            return ConsoleOutput.Fail("Command 'batch-collect' requires an existing --job <manifest-json-path>.");
        }

        var manifest = JsonSerializer.Deserialize<BatchJobManifest>(
            await File.ReadAllTextAsync(jobFile, ct),
            ManifestJsonOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize batch manifest '{jobFile}'.");

        return await CollectManifestAsync(manifest, opts.ContainsKey("dry-run"), opts.ContainsKey("wait"), ct);
    }

    private async Task<int> RunSyncBatchAsync(
        IReadOnlyList<BatchVideoEntry> entries,
        VideoProcessOptions options,
        CatalogSnapshot catalog,
        CancellationToken ct)
    {
        var analyzer = pipeline.Analyzer;
        Console.WriteLine($"Batch processing {entries.Count} video(s) in sync mode (provider={analyzer.ProviderName}, model={analyzer.ModelName}, tail={analyzer.TailWindowSec}s)...");

        int ingested = 0, skipped = 0, rejected = 0, failed = 0;

        try
        {
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var hintSuffix = entry.GpuHintSlug is null ? "" : $" (hint: {entry.GpuHintSlug})";
                Console.WriteLine($"\n=== [{i + 1}/{entries.Count}] {entry.VideoId}{hintSuffix} ===");

                try
                {
                    var outcome = await pipeline.ProcessVideoAsync(entry.VideoId, entry.GpuHintSlug, options, catalog, ct);
                    switch (outcome)
                    {
                        case VideoProcessOutcome.Ingested: ingested++; break;
                        case VideoProcessOutcome.Skipped: skipped++; break;
                        case VideoProcessOutcome.Rejected: rejected++; break;
                    }
                }
                catch (DailyQuotaExhaustedException ex)
                {
                    Console.Error.WriteLine($"  STOPPED: {ex.Message}");
                    failed += entries.Count - i;
                    break;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"  Error processing '{entry.VideoId}': {ex.Message}");
                    failed++;
                }
            }
        }
        finally
        {
            ConsoleOutput.PrintSessionSummary(analyzer.ModelName, analyzer.SessionUsage, isBatch: false);
        }

        Console.WriteLine($"\nBatch done: {ingested} ingested, {skipped} skipped, {rejected} rejected, {failed} failed (of {entries.Count}).");
        return failed == 0 ? 0 : 1;
    }

    private async Task<int> SubmitApiBatchAsync(
        IReadOnlyList<BatchVideoEntry> entries,
        string? outPath,
        bool wait,
        VideoProcessOptions options,
        CatalogSnapshot catalog,
        CancellationToken ct)
    {
        var geminiOpts = pipeline.GeminiOptions!;
        var gemini = pipeline.Gemini!;
        var videos = new List<BatchManifestVideo>();
        var manifestRequests = new List<BatchManifestRequest>();
        var batchItems = new List<GeminiBatchItem>();

        foreach (var entry in entries)
        {
            var prepared = await pipeline.TryPrepareVideoAsync(entry.VideoId, options, logMetadataSummary: false, ct);
            if (prepared is null) continue;

            var meta = prepared.Metadata;
            Console.WriteLine($"  Prepared {meta.VideoId}: {meta.Title} ({prepared.Chapters.Count} chapter tail clip(s))");

            videos.Add(new BatchManifestVideo(
                meta.VideoId,
                BenchmarkValidator.Truncate(meta.ChannelName, 120),
                BenchmarkValidator.Truncate(meta.Title, 300),
                meta.PublishedAt,
                entry.GpuHintSlug));

            var chunks = prepared.Chapters.Count == 0
                ? [Array.Empty<VideoChapter>()]
                : gemini.ChunkChapters(prepared.Chapters);

            for (var i = 0; i < chunks.Count; i++)
            {
                var chunk = chunks[i];
                var key = $"{meta.VideoId}__c{i}";
                var reqObj = gemini.BuildBatchRequestObject(meta, chunk.Count == 0 ? null : chunk, catalog.Gpus, catalog.Games, entry.GpuHintSlug);
                batchItems.Add(new GeminiBatchItem(key, reqObj));
                manifestRequests.Add(new BatchManifestRequest(key, meta.VideoId, chunk.ToList()));
            }
        }

        if (batchItems.Count == 0)
        {
            Console.WriteLine("Nothing to submit.");
            return 0;
        }

        var totalClips = manifestRequests.Sum(r => r.Chapters.Count);
        var fpsText = geminiOpts.VideoFps.ToString("0.##", CultureInfo.InvariantCulture);
        Console.WriteLine($"\nBatch API plan: {videos.Count} video(s), {totalClips} tail clip(s) -> {batchItems.Count} inline request(s) (model={geminiOpts.Model}, tail={geminiOpts.TailWindowSec}s, fps={fpsText}, maxOut={geminiOpts.MaxOutputTokens}).");

        if (options.DryRun)
        {
            Console.WriteLine("[DRY RUN] Skipping Gemini Batch API submission.");
            return 0;
        }

        var displayName = $"gpu-bench-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}";
        var batchName = await gemini.SubmitBatchJobAsync(displayName, batchItems, ct);
        var manifestPath = string.IsNullOrWhiteSpace(outPath)
            ? Path.Combine(Directory.GetCurrentDirectory(), $"{displayName}.json")
            : outPath.Trim();

        var manifest = new BatchJobManifest(batchName, geminiOpts.Model, options.Force, DateTimeOffset.UtcNow, videos, manifestRequests);
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, ManifestJsonOptions), ct);

        Console.WriteLine($"Submitted Batch API job: {batchName}");
        Console.WriteLine($"Saved manifest:          {manifestPath}");

        if (!wait)
        {
            Console.WriteLine($"Collect later with:      batch-collect --job \"{manifestPath}\"");
            return 0;
        }

        return await CollectManifestAsync(manifest, dryRun: false, wait: true, ct);
    }

    private async Task<int> CollectManifestAsync(BatchJobManifest manifest, bool dryRun, bool wait, CancellationToken ct)
    {
        var expectedKeys = manifest.Requests.Select(r => r.Key).ToList();
        var pollInterval = TimeSpan.FromSeconds(Math.Max(5, pipeline.GeminiOptions!.BatchPollIntervalSeconds));

        var status = await PollBatchStatusAsync(manifest.BatchName, expectedKeys, wait, pollInterval, ct);
        if (!status.Done)
        {
            Console.WriteLine("Job is still running. Re-run batch-collect later (or add --wait).");
            return 0;
        }

        if (!GeminiClient.IsSucceededState(status.State))
        {
            return ConsoleOutput.Fail($"Batch job ended with state '{status.State}': {status.ErrorMessage ?? "no details"}");
        }

        var catalog = await pipeline.LoadCatalogAsync(ct);
        var resultsByKey = status.Results.ToDictionary(r => r.Key, StringComparer.Ordinal);
        var reqsByVideo = manifest.Requests.GroupBy(r => r.VideoId).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var totalBatchUsage = GeminiUsageStats.Empty;
        int ingested = 0, rejected = 0, failed = 0;

        foreach (var video in manifest.Videos)
        {
            Console.WriteLine($"\n=== {video.VideoId} ({video.Title}) ===");
            if (!reqsByVideo.TryGetValue(video.VideoId, out var videoReqs))
            {
                Console.WriteLine("  No requests recorded for video.");
                failed++;
                continue;
            }

            var (combined, videoUsage, anySucceeded) = MergeVideoBatchResults(videoReqs, resultsByKey);
            totalBatchUsage = totalBatchUsage.Add(videoUsage);

            if (videoUsage.RequestCount > 1 && videoUsage.HasTokens)
            {
                Console.WriteLine($"  Video usage: {ConsoleOutput.FormatUsage(videoUsage, includeFinishReason: false)}");
            }

            if (!anySucceeded)
            {
                Console.Error.WriteLine($"  Failed '{video.VideoId}': no batch items succeeded.");
                failed++;
                continue;
            }

            var videoInfo = new IngestVideoDto(video.VideoId, video.ChannelName, video.Title, null, video.PublishedAt);
            var processOptions = new VideoProcessOptions(manifest.Force, dryRun, AllowFullVideo: false);
            var outcome = await pipeline.ValidateAndIngestAsync(videoInfo, combined, catalog, video.GpuHintSlug, processOptions, ct);

            if (outcome == VideoProcessOutcome.Ingested) ingested++;
            else if (outcome == VideoProcessOutcome.Rejected) rejected++;
        }

        ConsoleOutput.PrintSessionSummary(manifest.Model, totalBatchUsage, isBatch: true);
        Console.WriteLine($"\nCollect done: {ingested} ingested/previewed, {rejected} rejected, {failed} failed (of {manifest.Videos.Count}).");
        return failed == 0 ? 0 : 1;
    }

    private async Task<GeminiBatchStatus> PollBatchStatusAsync(
        string batchName,
        IReadOnlyList<string> expectedKeys,
        bool wait,
        TimeSpan pollInterval,
        CancellationToken ct)
    {
        while (true)
        {
            var status = await pipeline.Gemini!.GetBatchJobAsync(batchName, expectedKeys, ct);
            Console.WriteLine($"Batch '{status.Name}' state: {status.State}");

            if (status.Done || !wait) return status;
            await Task.Delay(pollInterval, ct);
        }
    }

    private static (GeminiExtractionDto Extraction, GeminiUsageStats Usage, bool AnySucceeded) MergeVideoBatchResults(
        IReadOnlyList<BatchManifestRequest> videoReqs,
        Dictionary<string, GeminiBatchItemResult> resultsByKey)
    {
        var mergedRuns = new List<GeminiBenchmarkRunDto>();
        var videoUsage = GeminiUsageStats.Empty;
        string? testCpu = null;
        string? lastRejectReason = null;
        var anySucceeded = false;

        foreach (var req in videoReqs)
        {
            if (!resultsByKey.TryGetValue(req.Key, out var item))
            {
                Console.Error.WriteLine($"  [warn] Missing batch result for key '{req.Key}'.");
                continue;
            }

            var itemUsage = item.Usage ?? item.Extraction?.Usage;
            if (itemUsage is not null)
            {
                videoUsage = videoUsage.Add(itemUsage);
                if (itemUsage.HasTokens || !string.IsNullOrWhiteSpace(itemUsage.FinishReason))
                {
                    Console.WriteLine($"  [{req.Key}] tokens: {ConsoleOutput.FormatUsage(itemUsage)}");
                }
            }

            if (item.Extraction is null)
            {
                Console.Error.WriteLine($"  [warn] Batch item '{req.Key}' failed: {item.Error}");
                continue;
            }

            anySucceeded = true;
            testCpu ??= string.IsNullOrWhiteSpace(item.Extraction.TestCpu) ? null : item.Extraction.TestCpu;
            if (!item.Extraction.IsValidBenchmark && item.Extraction.Runs.Count == 0)
            {
                lastRejectReason = item.Extraction.RejectReason;
                continue;
            }

            foreach (var run in item.Extraction.Runs)
            {
                var ts = GeminiClient.NormalizeTimestampForChapters(run.TimestampSec, req.Chapters);
                mergedRuns.Add(run with { TimestampSec = ts });
            }
        }

        var combined = mergedRuns.Count > 0
            ? new GeminiExtractionDto { IsValidBenchmark = true, TestCpu = testCpu, Runs = mergedRuns }
            : new GeminiExtractionDto { IsValidBenchmark = false, RejectReason = lastRejectReason ?? "No valid benchmark runs found.", TestCpu = testCpu };

        return (combined, videoUsage, anySucceeded);
    }
}
