using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using GpuGamesBench.Cli.Models;

namespace GpuGamesBench.Cli.Services;

public sealed record ProcessRunSpec(
    string FileName,
    IReadOnlyList<string> Arguments,
    TimeSpan Timeout);

public sealed record ProcessRunResult(
    int ExitCode,
    string StdOut,
    string StdErr);

public interface IProcessRunner
{
    Task<ProcessRunResult> RunAsync(ProcessRunSpec spec, CancellationToken ct = default);
}

public sealed class DefaultProcessRunner : IProcessRunner
{
    public async Task<ProcessRunResult> RunAsync(ProcessRunSpec spec, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = spec.FileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in spec.Arguments)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException($"Failed to start process '{spec.FileName}'.");
            }
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException(
                $"Executable '{spec.FileName}' not found. Install yt-dlp and ffmpeg (e.g. 'winget install yt-dlp.yt-dlp Gyan.FFmpeg') or configure YTDLP_PATH / FFMPEG_PATH.",
                ex);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(spec.Timeout);

        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            return new ProcessRunResult(process.ExitCode, stdout, stderr);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            TryKillTree(process);
            throw new TimeoutException($"Process '{spec.FileName}' timed out after {spec.Timeout.TotalSeconds:0}s.");
        }
        catch
        {
            TryKillTree(process);
            throw;
        }
    }

    private static void TryKillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore cleanup failure when terminating child process.
        }
    }
}

public sealed record VideoStreamInfo(
    int DurationSec,
    IReadOnlyList<VideoChapter> EmbeddedChapters);

public sealed record FrameSectionRequest(
    VideoChapter Chapter,
    IReadOnlyList<int> Timestamps,
    int SectionStartSec,
    int SectionEndSec);

public sealed record ExtractedFrame(
    int TimestampSec,
    string FilePath);

public sealed record ExtractedChapterFrames(
    VideoChapter Chapter,
    IReadOnlyList<ExtractedFrame> Frames);

public sealed class ExtractedVideoFrames(
    string tempDirectory,
    IReadOnlyList<ExtractedChapterFrames> chapters,
    bool isFullVideoMode,
    bool keepTempFrames) : IDisposable
{
    public string TempDirectory => tempDirectory;
    public IReadOnlyList<ExtractedChapterFrames> Chapters => chapters;
    public bool IsFullVideoMode => isFullVideoMode;
    public int TotalFrameCount => chapters.Sum(c => c.Frames.Count);

    public void Dispose()
    {
        if (keepTempFrames || string.IsNullOrWhiteSpace(tempDirectory)) return;

        try
        {
            if (Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"  [warn] Failed to delete temp frames directory '{tempDirectory}': {ex.Message}");
        }
    }
}

public sealed class VideoFrameExtractor(FrameExtractionOptions options, IProcessRunner? processRunner = null)
{
    private readonly IProcessRunner _runner = processRunner ?? new DefaultProcessRunner();

    public FrameExtractionOptions Options => options;

    public async Task<ExtractedVideoFrames> ExtractFramesAsync(
        YouTubeVideoMetadata video,
        IReadOnlyList<VideoChapter> chapters,
        CancellationToken ct = default)
    {
        var baseDir = string.IsNullOrWhiteSpace(options.TempDirectory)
            ? Path.Combine(Path.GetTempPath(), "gpu-games-bench-frames")
            : options.TempDirectory.Trim();
        var runDir = Path.Combine(baseDir, $"{video.VideoId}-{Guid.NewGuid():N}"[..Math.Min(video.VideoId.Length + 9, 32)]);
        Directory.CreateDirectory(runDir);

        var success = false;
        try
        {
            var isFullVideo = false;
            IReadOnlyList<FrameSectionRequest> sections;

            if (chapters.Count > 0)
            {
                sections = BuildChapterSections(chapters, options.FramesPerChapter, options.FrameIntervalSec, video.DurationSec);
            }
            else
            {
                // Probe once to reuse embedded YouTube chapters if present before falling back to uniform sampling.
                var streamInfo = await ProbeMetadataAsync(video.VideoId, ct);
                var effectiveDuration = video.DurationSec > 0 ? video.DurationSec : streamInfo.DurationSec;

                if (streamInfo.EmbeddedChapters.Count > 0)
                {
                    Console.WriteLine($"  -> Using {streamInfo.EmbeddedChapters.Count} embedded YouTube chapter(s) from yt-dlp metadata.");
                    sections = BuildChapterSections(streamInfo.EmbeddedChapters, options.FramesPerChapter, options.FrameIntervalSec, effectiveDuration);
                }
                else
                {
                    isFullVideo = true;
                    var sampleTimestamps = ComputeFullVideoSampleTimestamps(effectiveDuration, options.MaxFullVideoFrames);
                    Console.WriteLine($"  -> Sampling {sampleTimestamps.Count} evenly spaced frame(s) across {effectiveDuration}s video...");
                    sections = sampleTimestamps
                        .Select(ts => new FrameSectionRequest(
                            new VideoChapter("Full video sample", ts, effectiveDuration > 0 ? Math.Min(ts + 1, effectiveDuration) : ts + 1),
                            [ts],
                            ts,
                            effectiveDuration > 0 ? Math.Min(ts + 1, effectiveDuration) : ts + 1))
                        .ToList();
                }
            }

            if (sections.Count == 0)
            {
                throw new InvalidOperationException($"No target sections could be determined for YouTube video '{video.VideoId}'.");
            }

            await DownloadSectionsAsync(video.VideoId, sections, runDir, ct);
            var extracted = await ExtractFramesFromSectionsAsync(sections, isFullVideo, runDir, ct);

            if (extracted.Count == 0)
            {
                throw new InvalidOperationException($"No frames could be extracted from YouTube video '{video.VideoId}'.");
            }

            success = true;
            return new ExtractedVideoFrames(runDir, extracted, isFullVideo, options.KeepTempFrames);
        }
        finally
        {
            if (!success && !options.KeepTempFrames && Directory.Exists(runDir))
            {
                try { Directory.Delete(runDir, recursive: true); } catch { /* ignore */ }
            }
        }
    }

    public async Task<ExtractedVideoFrames> ExtractMidpointFallbackFramesAsync(
        YouTubeVideoMetadata video,
        IReadOnlyList<VideoChapter> missedChapters,
        CancellationToken ct = default)
    {
        var baseDir = string.IsNullOrWhiteSpace(options.TempDirectory)
            ? Path.Combine(Path.GetTempPath(), "gpu-games-bench-frames")
            : options.TempDirectory.Trim();
        var runDir = Path.Combine(baseDir, $"{video.VideoId}-fb-{Guid.NewGuid():N}"[..Math.Min(video.VideoId.Length + 12, 36)]);
        Directory.CreateDirectory(runDir);

        var success = false;
        try
        {
            var sections = BuildMidpointFallbackSections(
                missedChapters,
                options.FallbackFramesPerChapter,
                options.MinFallbackChapterDurationSec,
                video.DurationSec);

            if (sections.Count == 0)
            {
                return new ExtractedVideoFrames(runDir, [], isFullVideoMode: false, options.KeepTempFrames);
            }

            await DownloadSectionsAsync(video.VideoId, sections, runDir, ct);
            var rawExtracted = await ExtractFramesFromSectionsAsync(sections, isFullVideoMode: false, runDir, ct);

            // Group multiple fallback sample slices belonging to the same chapter back together.
            var grouped = rawExtracted
                .GroupBy(e => (e.Chapter.Title, e.Chapter.EffectiveFullStartSec, e.Chapter.EffectiveFullEndSec))
                .Select(g =>
                {
                    var first = g.First().Chapter;
                    var orderedFrames = g.SelectMany(x => x.Frames).OrderBy(f => f.TimestampSec).ToList();
                    return new ExtractedChapterFrames(first, orderedFrames);
                })
                .OrderBy(c => c.Chapter.EffectiveFullStartSec)
                .ToList();

            success = true;
            return new ExtractedVideoFrames(runDir, grouped, isFullVideoMode: false, options.KeepTempFrames);
        }
        finally
        {
            if (!success && !options.KeepTempFrames && Directory.Exists(runDir))
            {
                try { Directory.Delete(runDir, recursive: true); } catch { /* ignore */ }
            }
        }
    }

    public static IReadOnlyList<int> ComputeMidpointFallbackTimestamps(
        VideoChapter chapter,
        int framesPerChapter,
        int minChapterDurationSec)
    {
        var fullStart = chapter.EffectiveFullStartSec;
        var fullEnd = chapter.EffectiveFullEndSec;
        var duration = fullEnd - fullStart;
        if (duration < Math.Max(5, minChapterDurationSec)) return [];

        var count = Math.Clamp(framesPerChapter, 1, 5);
        // Sample inside the middle-to-late gameplay zone (skip intro settings and end pause menus).
        double[] fractions = count switch
        {
            1 => [0.60],
            2 => [0.50, 0.72],
            3 => [0.40, 0.60, 0.78],
            4 => [0.35, 0.50, 0.65, 0.80],
            _ => Enumerable.Range(0, count).Select(i => 0.30 + (0.50 * i / (count - 1))).ToArray()
        };

        var tailLimit = chapter.StartSec - 2;
        var timestamps = new List<int>(count);
        foreach (var frac in fractions)
        {
            var ts = fullStart + (int)Math.Round(duration * frac);
            if (ts <= fullStart || ts >= fullEnd) continue;
            if (tailLimit > fullStart && ts >= tailLimit) continue;
            if (timestamps.Count == 0 || ts > timestamps[^1] + 1)
            {
                timestamps.Add(ts);
            }
        }

        return timestamps;
    }

    public static IReadOnlyList<FrameSectionRequest> BuildMidpointFallbackSections(
        IReadOnlyList<VideoChapter> missedChapters,
        int framesPerChapter,
        int minChapterDurationSec,
        int videoDurationSec = 0)
    {
        var sections = new List<FrameSectionRequest>();
        var seenStarts = new HashSet<int>();

        foreach (var chapter in missedChapters)
        {
            var timestamps = ComputeMidpointFallbackTimestamps(chapter, framesPerChapter, minChapterDurationSec);
            foreach (var ts in timestamps)
            {
                if (!seenStarts.Add(ts)) continue;
                var end = videoDurationSec > 0 ? Math.Min(ts + 1, videoDurationSec) : ts + 1;
                if (end <= ts) end = ts + 1;
                sections.Add(new FrameSectionRequest(chapter, [ts], ts, end));
            }
        }

        return sections;
    }

    public async Task<VideoStreamInfo> ProbeMetadataAsync(string videoId, CancellationToken ct = default)
    {
        var args = BuildYtDlpProbeArguments(videoId, options);
        var result = await _runner.RunAsync(
            new ProcessRunSpec(options.YtDlpPath, args, TimeSpan.FromSeconds(options.ProcessTimeoutSeconds)),
            ct);

        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StdOut))
        {
            throw new InvalidOperationException(
                $"yt-dlp metadata probe failed for '{videoId}' (exit={result.ExitCode}): {TruncateError(result.StdErr)}");
        }

        return ParseYtDlpProbeJson(result.StdOut, options);
    }

    public static IReadOnlyList<FrameSectionRequest> BuildChapterSections(
        IReadOnlyList<VideoChapter> chapters,
        int framesPerChapter,
        int frameIntervalSec,
        int videoDurationSec = 0)
    {
        var interval = Math.Clamp(frameIntervalSec, 1, 10);
        var sections = new List<FrameSectionRequest>(chapters.Count);
        var seenStarts = new HashSet<int>();

        foreach (var chapter in chapters)
        {
            var timestamps = ComputeChapterSampleTimestamps(chapter, framesPerChapter, interval);
            if (timestamps.Count == 0) continue;

            var start = timestamps[0];
            if (!seenStarts.Add(start)) continue;

            var end = timestamps[^1] + interval;
            if (videoDurationSec > 0)
            {
                end = Math.Min(end, videoDurationSec);
            }

            if (end <= start) end = start + 1;
            sections.Add(new FrameSectionRequest(chapter, timestamps, start, end));
        }

        return sections;
    }

    public static IReadOnlyList<string> BuildYtDlpProbeArguments(string videoId, FrameExtractionOptions options)
    {
        var args = new List<string>
        {
            "--no-playlist",
            "--no-warnings",
            "--skip-download",
            "-J"
        };

        AppendCommonYtDlpOptions(args, options);
        args.Add($"https://www.youtube.com/watch?v={videoId}");
        return args;
    }

    public static IReadOnlyList<string> BuildYtDlpDownloadSectionsArguments(
        string videoId,
        IReadOnlyList<FrameSectionRequest> sections,
        string outputTemplate,
        FrameExtractionOptions options)
    {
        var args = new List<string>
        {
            "--no-playlist",
            "--no-warnings",
            "--format", BuildFormatSelector(options.MaxFrameHeight)
        };

        foreach (var section in sections)
        {
            args.Add("--download-sections");
            args.Add($"*{section.SectionStartSec}-{section.SectionEndSec}");
        }

        args.Add("-o");
        args.Add(outputTemplate);

        AppendCommonYtDlpOptions(args, options);
        args.Add($"https://www.youtube.com/watch?v={videoId}");
        return args;
    }

    public static string BuildFormatSelector(int maxFrameHeight)
    {
        var h = Math.Clamp(maxFrameHeight, 360, 2160);
        return $"bv*[height<={h}][fps<=30][vcodec^=avc1][ext=mp4]/bv*[height<={h}][fps<=30][ext=mp4]/bv*[height<={h}][fps<=30]/bv*[height<={h}][vcodec^=avc1][ext=mp4]/bv*[height<={h}][ext=mp4]/bv*[height<={h}]/b[height<={h}]/best";
    }

    public static VideoStreamInfo ParseYtDlpProbeJson(string json, FrameExtractionOptions options)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var durationSec = ReadInt(root, "duration");
        var embeddedChapters = ParseEmbeddedChapters(root, durationSec, options);
        return new VideoStreamInfo(durationSec, embeddedChapters);
    }

    public static IReadOnlyList<int> ComputeChapterSampleTimestamps(
        VideoChapter chapter,
        int framesPerChapter,
        int frameIntervalSec)
    {
        var count = Math.Clamp(framesPerChapter, 1, 15);
        var interval = Math.Clamp(frameIntervalSec, 1, 10);

        if (chapter.EndSec <= chapter.StartSec)
        {
            return [Math.Max(0, chapter.StartSec)];
        }

        var lastTs = Math.Max(chapter.StartSec, chapter.EndSec - 1);
        var timestamps = new List<int>(count);
        for (var i = 0; i < count; i++)
        {
            var ts = lastTs - (i * interval);
            if (ts < chapter.StartSec) break;
            timestamps.Add(ts);
        }

        if (timestamps.Count == 0)
        {
            timestamps.Add(chapter.StartSec);
        }

        timestamps.Reverse();
        return timestamps;
    }

    public static IReadOnlyList<int> ComputeFullVideoSampleTimestamps(int durationSec, int maxFrames)
    {
        var cap = Math.Clamp(maxFrames, 1, 100);
        if (durationSec <= 0) return [0];

        var start = durationSec > 60 ? (int)Math.Round(durationSec * 0.05) : 0;
        var end = durationSec > 60 ? (int)Math.Round(durationSec * 0.95) : Math.Max(0, durationSec - 1);
        if (end <= start) return [start];

        if (cap == 1) return [start + (end - start) / 2];

        var step = (double)(end - start) / (cap - 1);
        var result = new List<int>(cap);
        for (var i = 0; i < cap; i++)
        {
            var ts = (int)Math.Round(start + i * step);
            if (result.Count == 0 || ts > result[^1])
            {
                result.Add(Math.Clamp(ts, 0, Math.Max(0, durationSec - 1)));
            }
        }

        return result;
    }

    public static IReadOnlyList<string> BuildFfmpegLocalExtractArguments(
        string inputFile,
        double? seekFromEndSec,
        int frameCount,
        int frameIntervalSec,
        int maxFrameHeight,
        int jpegQuality,
        string outputPattern)
    {
        var args = new List<string>
        {
            "-hide_banner",
            "-loglevel", "error",
            "-y"
        };

        // Stream-copied sections from yt-dlp start at the preceding keyframe, so seeking
        // backward from EOF aligns the extracted frames with the requested tail timestamps.
        if (seekFromEndSec is > 0)
        {
            args.Add("-sseof");
            args.Add((-seekFromEndSec.Value).ToString("0.###", CultureInfo.InvariantCulture));
        }

        args.Add("-i");
        args.Add(inputFile);
        args.Add("-map");
        args.Add("0:v:0");
        args.Add("-an");

        var fpsFilter = frameIntervalSec <= 1 ? "1" : $"1/{frameIntervalSec}";
        var maxH = Math.Clamp(maxFrameHeight, 360, 2160);
        args.Add("-vf");
        args.Add($"fps={fpsFilter},scale=-2:'min({maxH},ih)'");
        args.Add("-frames:v");
        args.Add(frameCount.ToString(CultureInfo.InvariantCulture));
        args.Add("-q:v");
        args.Add(Math.Clamp(jpegQuality, 2, 31).ToString(CultureInfo.InvariantCulture));
        args.Add("-f");
        args.Add("image2");
        args.Add(outputPattern);

        return args;
    }

    public static string? FindSectionFile(string runDir, int sectionStartSec)
    {
        if (!Directory.Exists(runDir)) return null;

        var intPrefix = $"s_{sectionStartSec}.";
        var floatPrefix = $"s_{sectionStartSec}.0.";

        return Directory.EnumerateFiles(runDir)
            .FirstOrDefault(path =>
            {
                var name = Path.GetFileName(path);
                if (name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".ytdl", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return name.StartsWith(intPrefix, StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith(floatPrefix, StringComparison.OrdinalIgnoreCase);
            });
    }

    private async Task DownloadSectionsAsync(
        string videoId,
        IReadOnlyList<FrameSectionRequest> sections,
        string runDir,
        CancellationToken ct)
    {
        var outputTemplate = Path.Combine(runDir, "s_%(section_start)s.%(ext)s");
        var args = BuildYtDlpDownloadSectionsArguments(videoId, sections, outputTemplate, options);
        var timeoutSec = Math.Max(options.ProcessTimeoutSeconds, sections.Count * 15 + 30);

        Console.WriteLine($"     downloading {sections.Count} section(s) via single yt-dlp stream-copy call (max {options.MaxFrameHeight}p)...");
        var result = await _runner.RunAsync(
            new ProcessRunSpec(options.YtDlpPath, args, TimeSpan.FromSeconds(timeoutSec)),
            ct);

        if (result.ExitCode != 0)
        {
            var anyDownloaded = sections.Any(s => FindSectionFile(runDir, s.SectionStartSec) is not null);
            if (!anyDownloaded)
            {
                throw new InvalidOperationException(
                    $"yt-dlp --download-sections failed for '{videoId}' (exit={result.ExitCode}): {TruncateError(result.StdErr)}");
            }

            Console.Error.WriteLine(
                $"  [warn] yt-dlp exited {result.ExitCode} with partial sections: {TruncateError(result.StdErr)}");
        }
    }

    private async Task<IReadOnlyList<ExtractedChapterFrames>> ExtractFramesFromSectionsAsync(
        IReadOnlyList<FrameSectionRequest> sections,
        bool isFullVideoMode,
        string runDir,
        CancellationToken ct)
    {
        var results = new ExtractedChapterFrames?[sections.Count];
        var parallelism = Math.Clamp(options.MaxParallelChapters, 1, 8);
        using var gate = new SemaphoreSlim(parallelism, parallelism);

        var tasks = sections.Select(async (section, index) =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var sectionFile = FindSectionFile(runDir, section.SectionStartSec);
                if (sectionFile is null)
                {
                    Console.Error.WriteLine(
                        $"  [warn] Missing downloaded section for '{section.Chapter.Title}' ({section.SectionStartSec}s..{section.SectionEndSec}s).");
                    return;
                }

                try
                {
                    var frames = await ExtractFramesFromLocalSectionAsync(section, index, sectionFile, runDir, ct);
                    if (frames.Count > 0)
                    {
                        results[index] = new ExtractedChapterFrames(section.Chapter, frames);
                    }
                    else
                    {
                        Console.Error.WriteLine(
                            $"  [warn] ffmpeg extracted 0 frames for '{section.Chapter.Title}' ({section.SectionStartSec}s..{section.SectionEndSec}s).");
                    }
                }
                finally
                {
                    if (!options.KeepTempFrames)
                    {
                        try { File.Delete(sectionFile); } catch { /* ignore */ }
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);

        var valid = results.Where(r => r is not null).Cast<ExtractedChapterFrames>().ToList();
        if (!isFullVideoMode || valid.Count <= 1)
        {
            return valid;
        }

        // Collapse uniform full-video samples into one logical chapter group for prompt framing.
        var allFrames = valid.SelectMany(v => v.Frames).OrderBy(f => f.TimestampSec).ToList();
        var endSec = valid.Max(v => v.Chapter.EndSec);
        return [new ExtractedChapterFrames(new VideoChapter("Full video sample", 0, Math.Max(1, endSec)), allFrames)];
    }

    private async Task<IReadOnlyList<ExtractedFrame>> ExtractFramesFromLocalSectionAsync(
        FrameSectionRequest section,
        int chapterIndex,
        string sectionFile,
        string runDir,
        CancellationToken ct)
    {
        var chapterDir = Path.Combine(runDir, $"ch{chapterIndex:D3}");
        Directory.CreateDirectory(chapterDir);
        var pattern = Path.Combine(chapterDir, "f_%03d.jpg");

        var spanSec = Math.Max(1.0, section.SectionEndSec - section.SectionStartSec);
        var args = BuildFfmpegLocalExtractArguments(
            sectionFile,
            seekFromEndSec: spanSec,
            frameCount: section.Timestamps.Count,
            frameIntervalSec: options.FrameIntervalSec,
            maxFrameHeight: options.MaxFrameHeight,
            jpegQuality: options.JpegQuality,
            outputPattern: pattern);

        await _runner.RunAsync(
            new ProcessRunSpec(options.FfmpegPath, args, TimeSpan.FromSeconds(options.ProcessTimeoutSeconds)),
            ct);

        var frames = CollectExtractedFrames(chapterDir, section.Timestamps);
        if (frames.Count > 0)
        {
            return frames;
        }

        // Fallback: if -sseof produced no output on a very short clip, decode from the start of the clip.
        CleanChapterImages(chapterDir);
        var fallbackArgs = BuildFfmpegLocalExtractArguments(
            sectionFile,
            seekFromEndSec: null,
            frameCount: section.Timestamps.Count,
            frameIntervalSec: options.FrameIntervalSec,
            maxFrameHeight: options.MaxFrameHeight,
            jpegQuality: options.JpegQuality,
            outputPattern: pattern);

        await _runner.RunAsync(
            new ProcessRunSpec(options.FfmpegPath, fallbackArgs, TimeSpan.FromSeconds(options.ProcessTimeoutSeconds)),
            ct);

        return CollectExtractedFrames(chapterDir, section.Timestamps);
    }

    private static void AppendCommonYtDlpOptions(List<string> args, FrameExtractionOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.JsRuntime))
        {
            args.Add("--js-runtimes");
            args.Add(options.JsRuntime.Trim());
        }

        if (!string.IsNullOrWhiteSpace(options.CookiesFromBrowser))
        {
            args.Add("--cookies-from-browser");
            args.Add(options.CookiesFromBrowser.Trim());
        }
    }

    private static IReadOnlyList<ExtractedFrame> CollectExtractedFrames(string chapterDir, IReadOnlyList<int> timestamps)
    {
        if (!Directory.Exists(chapterDir)) return [];

        var files = Directory.EnumerateFiles(chapterDir, "f_*.jpg")
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var count = Math.Min(files.Count, timestamps.Count);
        var frames = new List<ExtractedFrame>(count);
        for (var i = 0; i < count; i++)
        {
            frames.Add(new ExtractedFrame(timestamps[i], files[i]));
        }

        return frames;
    }

    private static void CleanChapterImages(string chapterDir)
    {
        if (!Directory.Exists(chapterDir)) return;
        foreach (var file in Directory.EnumerateFiles(chapterDir, "f_*.jpg"))
        {
            try { File.Delete(file); } catch { /* ignore */ }
        }
    }

    private static IReadOnlyList<VideoChapter> ParseEmbeddedChapters(
        JsonElement root,
        int videoDurationSec,
        FrameExtractionOptions options)
    {
        if (!root.TryGetProperty("chapters", out var chaptersEl) || chaptersEl.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var raw = new List<(int StartSec, int EndSec, string Title)>();
        foreach (var ch in chaptersEl.EnumerateArray())
        {
            var title = ReadString(ch, "title");
            if (string.IsNullOrWhiteSpace(title)) continue;
            var start = (int)Math.Floor(ReadDouble(ch, "start_time"));
            var end = (int)Math.Floor(ReadDouble(ch, "end_time"));
            if (end > start)
            {
                raw.Add((start, end, title.Trim()));
            }
        }

        if (raw.Count < 2) return [];

        var tailSec = Math.Max(1, options.FramesPerChapter * options.FrameIntervalSec + 1);
        return ChapterParser.FromRanges(raw, videoDurationSec, tailSec);
    }

    private static string? ReadString(JsonElement obj, string prop) =>
        obj.ValueKind == JsonValueKind.Object &&
        obj.TryGetProperty(prop, out var el) &&
        el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    private static int ReadInt(JsonElement obj, string prop)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(prop, out var el)) return 0;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var i)) return i;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out var d)) return (int)Math.Round(d);
        return 0;
    }

    private static double ReadDouble(JsonElement obj, string prop) =>
        obj.ValueKind == JsonValueKind.Object &&
        obj.TryGetProperty(prop, out var el) &&
        el.ValueKind == JsonValueKind.Number &&
        el.TryGetDouble(out var d)
            ? d
            : 0;

    private static string TruncateError(string? stderr)
    {
        if (string.IsNullOrWhiteSpace(stderr)) return "no error output";
        var trimmed = stderr.Trim();
        return trimmed.Length > 400 ? trimmed[..400] : trimmed;
    }
}
