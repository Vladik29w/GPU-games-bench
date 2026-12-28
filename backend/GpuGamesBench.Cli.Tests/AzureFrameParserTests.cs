using System.Net;
using System.Text;
using System.Text.Json;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Cli.Services;
using GpuGamesBench.Contracts;
using Xunit;

namespace GpuGamesBench.Cli.Tests;

public sealed class AzureFrameParserTests
{
    [Theory]
    [InlineData("https://my-res.openai.azure.com", "https://my-res.openai.azure.com/openai/v1/responses")]
    [InlineData("https://my-res.openai.azure.com/", "https://my-res.openai.azure.com/openai/v1/responses")]
    [InlineData("https://my-res.openai.azure.com/openai", "https://my-res.openai.azure.com/openai/v1/responses")]
    [InlineData("https://my-res.openai.azure.com/openai/v1", "https://my-res.openai.azure.com/openai/v1/responses")]
    [InlineData("https://my-res.openai.azure.com/openai/v1/", "https://my-res.openai.azure.com/openai/v1/responses")]
    [InlineData("https://my-res.services.ai.azure.com/openai/v1/responses", "https://my-res.services.ai.azure.com/openai/v1/responses")]
    [InlineData("https://my-res.openai.azure.com/openai/v1/responses?api-version=2025-04-01-preview", "https://my-res.openai.azure.com/openai/v1/responses?api-version=2025-04-01-preview")]
    public void ResolveResponsesEndpoint_NormalizesAllSupportedFormats(string input, string expected)
    {
        Assert.Equal(expected, AzureOpenAiClient.ResolveResponsesEndpoint(input));
    }

    [Fact]
    public void StrictResponseSchema_MeetsOpenAiStrictModeRules()
    {
        var json = JsonSerializer.Serialize(AzureOpenAiClient.StrictResponseSchema);
        using var doc = JsonDocument.Parse(json);

        ValidateStrictObject(doc.RootElement, "$");

        static void ValidateStrictObject(JsonElement el, string path)
        {
            if (el.TryGetProperty("type", out var typeEl))
            {
                if (typeEl.ValueKind == JsonValueKind.String)
                {
                    var t = typeEl.GetString()!;
                    Assert.Equal(t.ToLowerInvariant(), t);
                    if (t == "object")
                    {
                        Assert.True(
                            el.TryGetProperty("additionalProperties", out var addProps) && addProps.ValueKind == JsonValueKind.False,
                            $"{path} must set additionalProperties=false");

                        var props = el.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
                        var req = el.GetProperty("required").EnumerateArray().Select(r => r.GetString()!).ToHashSet(StringComparer.Ordinal);
                        Assert.True(props.SetEquals(req), $"{path} required keys must match properties exactly");

                        foreach (var prop in el.GetProperty("properties").EnumerateObject())
                        {
                            Assert.False(prop.Value.TryGetProperty("nullable", out _), $"{path}.{prop.Name} must not use Gemini nullable property");
                            ValidateStrictObject(prop.Value, $"{path}.{prop.Name}");
                        }
                    }
                    else if (t == "array")
                    {
                        ValidateStrictObject(el.GetProperty("items"), $"{path}[]");
                    }
                }
                else if (typeEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in typeEl.EnumerateArray())
                    {
                        var t = item.GetString()!;
                        Assert.Equal(t.ToLowerInvariant(), t);
                    }
                }
            }
        }
    }

    [Fact]
    public void ComputeChapterSampleTimestamps_ReturnsTailFramesInChronologicalOrder()
    {
        var normal = new VideoChapter("Cyberpunk 1080p", 61, 67);
        Assert.Equal([64, 65, 66], VideoFrameExtractor.ComputeChapterSampleTimestamps(normal, framesPerChapter: 3, frameIntervalSec: 1));
        Assert.Equal([62, 64, 66], VideoFrameExtractor.ComputeChapterSampleTimestamps(normal, framesPerChapter: 3, frameIntervalSec: 2));

        var shortChapter = new VideoChapter("Short", 18, 20);
        Assert.Equal([18, 19], VideoFrameExtractor.ComputeChapterSampleTimestamps(shortChapter, framesPerChapter: 5, frameIntervalSec: 1));
    }

    [Fact]
    public void ComputeFullVideoSampleTimestamps_SkipsEdgesAndCapsCount()
    {
        var samples = VideoFrameExtractor.ComputeFullVideoSampleTimestamps(durationSec: 600, maxFrames: 5);
        Assert.Equal(5, samples.Count);
        Assert.Equal(30, samples[0]);
        Assert.Equal(570, samples[^1]);
        Assert.True(samples.SequenceEqual(samples.OrderBy(x => x)));
    }

    [Fact]
    public void ParseYtDlpProbeJson_FiltersEmbeddedChapters()
    {
        const string json = """
            {
              "duration": 300,
              "chapters": [
                { "start_time": 0, "end_time": 15, "title": "Intro" },
                { "start_time": 15, "end_time": 90, "title": "Cyberpunk 2077 1080p Ultra" },
                { "start_time": 90, "end_time": 180, "title": "Cyberpunk 2077 8K Native" },
                { "start_time": 180, "end_time": 300, "title": "Alan Wake 2 1440p Max" }
              ]
            }
            """;

        var opts = new FrameExtractionOptions { FramesPerChapter = 3, FrameIntervalSec = 1, MaxFrameHeight = 720 };
        var info = VideoFrameExtractor.ParseYtDlpProbeJson(json, opts);

        Assert.Equal(300, info.DurationSec);
        Assert.Equal(["Cyberpunk 2077 1080p Ultra", "Alan Wake 2 1440p Max"], info.EmbeddedChapters.Select(c => c.Title).ToArray());
        // 15..90 -> windowEnd=87, tail=max(1,3*1+1)=4 -> windowStart=83
        Assert.Equal(83, info.EmbeddedChapters[0].StartSec);
        Assert.Equal(87, info.EmbeddedChapters[0].EndSec);
    }

    [Fact]
    public void BuildYtDlpAndFfmpegArguments_MatchExpectedFlags()
    {
        var opts = new FrameExtractionOptions { MaxFrameHeight = 720, JsRuntime = "node", CookiesFromBrowser = "chrome" };
        var probeArgs = VideoFrameExtractor.BuildYtDlpProbeArguments("zLF-lQUtGIc", opts);
        Assert.Contains("--skip-download", probeArgs);
        Assert.Contains("--js-runtimes", probeArgs);
        Assert.Contains("node", probeArgs);
        Assert.Contains("--cookies-from-browser", probeArgs);
        Assert.Contains("chrome", probeArgs);

        var sections = VideoFrameExtractor.BuildChapterSections(
            [new VideoChapter("Ch1", 41, 47), new VideoChapter("Ch2", 68, 74)],
            framesPerChapter: 3,
            frameIntervalSec: 1,
            videoDurationSec: 300);

        Assert.Equal(2, sections.Count);
        Assert.Equal(44, sections[0].SectionStartSec);
        Assert.Equal(47, sections[0].SectionEndSec);
        Assert.Equal([44, 45, 46], sections[0].Timestamps);

        var dlArgs = VideoFrameExtractor.BuildYtDlpDownloadSectionsArguments("zLF-lQUtGIc", sections, "out/s_%(section_start)s.%(ext)s", opts);
        Assert.Contains("*44-47", dlArgs);
        Assert.Contains("*71-74", dlArgs);
        Assert.Contains("bv*[height<=720][fps<=30][vcodec^=avc1][ext=mp4]/bv*[height<=720][fps<=30][ext=mp4]/bv*[height<=720][fps<=30]/bv*[height<=720][vcodec^=avc1][ext=mp4]/bv*[height<=720][ext=mp4]/bv*[height<=720]/b[height<=720]/best", dlArgs);
        Assert.DoesNotContain("--force-keyframes-at-cuts", dlArgs);

        var eofArgs = VideoFrameExtractor.BuildFfmpegLocalExtractArguments(
            "out/s_44.mp4",
            seekFromEndSec: 3.0,
            frameCount: 3,
            frameIntervalSec: 1,
            maxFrameHeight: 720,
            jpegQuality: 4,
            outputPattern: "out/f_%03d.jpg");

        Assert.Contains("-sseof", eofArgs);
        Assert.Contains("-3", eofArgs);
        Assert.Contains("fps=1,scale=-2:'min(720,ih)'", eofArgs);
        Assert.Contains("-frames:v", eofArgs);
        Assert.Contains("3", eofArgs);

        var startArgs = VideoFrameExtractor.BuildFfmpegLocalExtractArguments(
            "out/s_44.mp4",
            seekFromEndSec: null,
            frameCount: 3,
            frameIntervalSec: 2,
            maxFrameHeight: 720,
            jpegQuality: 4,
            outputPattern: "out/f_%03d.jpg");

        Assert.DoesNotContain("-sseof", startArgs);
        Assert.Contains("fps=1/2,scale=-2:'min(720,ih)'", startArgs);
    }

    [Fact]
    public async Task ExtractFramesAsync_UsesSingleYtDlpCallAndFallsBackFromSseofAndCleansUp()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"gpu-bench-test-{Guid.NewGuid():N}");
        var calls = new List<ProcessRunSpec>();

        var runner = new FakeProcessRunner(spec =>
        {
            calls.Add(spec);
            if (spec.FileName == "yt-dlp" && spec.Arguments.Contains("--download-sections"))
            {
                var outIdx = spec.Arguments.ToList().IndexOf("-o") + 1;
                var template = spec.Arguments[outIdx];
                var target = template.Replace("%(section_start)s", "64").Replace("%(ext)s", "mp4");
                File.WriteAllBytes(target, [1, 2, 3]);
                return new ProcessRunResult(0, "", "");
            }

            // Simulate -sseof returning 0 frames on a very short clip
            if (spec.FileName == "ffmpeg" && spec.Arguments.Contains("-sseof"))
            {
                return new ProcessRunResult(0, "", "");
            }

            // Fallback decode from clip start writes 3 frame files
            if (spec.FileName == "ffmpeg" && !spec.Arguments.Contains("-sseof"))
            {
                var pattern = spec.Arguments[^1];
                for (var i = 1; i <= 3; i++)
                {
                    File.WriteAllBytes(pattern.Replace("%03d", i.ToString("D3")), [0xFF, 0xD8, 0xFF]);
                }
                return new ProcessRunResult(0, "", "");
            }

            throw new InvalidOperationException($"Unexpected call: {spec.FileName} {string.Join(' ', spec.Arguments)}");
        });

        try
        {
            var extractor = new VideoFrameExtractor(
                new FrameExtractionOptions
                {
                    TempDirectory = tempRoot,
                    FramesPerChapter = 3,
                    FrameIntervalSec = 1,
                    KeepTempFrames = false,
                    MaxParallelChapters = 1
                },
                runner);

            var video = new YouTubeVideoMetadata("zLF-lQUtGIc", "Test", "Testing Games", new DateOnly(2026, 12, 1), "", 120);
            var chapters = new List<VideoChapter> { new("Cyberpunk 1080p", 61, 67) };

            string capturedDir;
            using (var extracted = await extractor.ExtractFramesAsync(video, chapters))
            {
                capturedDir = extracted.TempDirectory;
                Assert.True(Directory.Exists(capturedDir));
                var ch = Assert.Single(extracted.Chapters);
                Assert.Equal([64, 65, 66], ch.Frames.Select(f => f.TimestampSec).ToArray());
                Assert.All(ch.Frames, f => Assert.True(File.Exists(f.FilePath)));
            }

            Assert.False(Directory.Exists(capturedDir));
            Assert.Equal(3, calls.Count);
            Assert.Single(calls, c => c.FileName == "yt-dlp");
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task AnalyzeExtractedFramesAsync_SendsStrictResponsesPayloadAndParsesUsage()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"gpu-bench-azure-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var frame1 = Path.Combine(tempDir, "f_001.jpg");
        var frame2 = Path.Combine(tempDir, "f_002.jpg");
        await File.WriteAllBytesAsync(frame1, [0xFF, 0xD8, 0xFF, 0xD9]);
        await File.WriteAllBytesAsync(frame2, [0xFF, 0xD8, 0xFF, 0xD9]);

        string? capturedBody = null;
        string? capturedApiKey = null;
        string? capturedUri = null;

        var handler = new StubHttpMessageHandler(async req =>
        {
            capturedUri = req.RequestUri?.ToString();
            capturedApiKey = req.Headers.GetValues("api-key").Single();
            capturedBody = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "status": "completed",
                      "usage": {
                        "input_tokens": 2500,
                        "input_tokens_details": {
                          "cached_tokens": 500,
                          "image_tokens": 1800
                        },
                        "output_tokens": 220,
                        "output_tokens_details": {
                          "reasoning_tokens": 40
                        },
                        "total_tokens": 2720
                      },
                      "output": [
                        { "type": "reasoning", "summary": [] },
                        {
                          "type": "message",
                          "content": [
                            {
                              "type": "output_text",
                              "text": "{\"is_valid_benchmark\":true,\"reject_reason\":null,\"test_cpu\":\"Ryzen 7 9800X3D\",\"runs\":[{\"gpu_slug\":\"rtx-4070-12gb\",\"game_slug\":\"cyberpunk-2077\",\"game_title\":\"Cyberpunk 2077\",\"game_release_year\":2020,\"resolution\":\"1080p\",\"preset\":\"ultra\",\"upscaler_tech\":\"native\",\"upscaler_mode\":\"native\",\"frame_gen_mode\":\"off\",\"rt_level\":\"off\",\"avg_fps\":95,\"low_1pct\":74,\"live_fps\":93,\"source_type\":\"overlay\",\"is_menu_or_settings_visible\":false,\"scene_type\":\"gameplay\",\"is_cpu_bottlenecked\":false,\"warning_flag\":null,\"timestamp_sec\":66},{\"gpu_slug\":\"rtx-4070-12gb\",\"game_slug\":\"cyberpunk-2077\",\"game_title\":\"Cyberpunk 2077\",\"game_release_year\":2020,\"resolution\":\"4k\",\"preset\":\"ultra\",\"upscaler_tech\":\"fsr\",\"upscaler_mode\":\"quality\",\"frame_gen_mode\":\"off\",\"rt_level\":\"off\",\"avg_fps\":185,\"low_1pct\":25,\"live_fps\":46,\"source_type\":\"overlay\",\"is_menu_or_settings_visible\":false,\"scene_type\":\"gameplay\",\"is_cpu_bottlenecked\":false,\"warning_flag\":null,\"timestamp_sec\":1229},{\"gpu_slug\":\"rtx-4070-12gb\",\"game_slug\":\"cyberpunk-2077\",\"game_title\":\"Cyberpunk 2077\",\"game_release_year\":2020,\"resolution\":\"1440p\",\"preset\":\"custom\",\"upscaler_tech\":\"fsr\",\"upscaler_mode\":\"balanced\",\"frame_gen_mode\":\"off\",\"rt_level\":\"rt\",\"avg_fps\":84,\"low_1pct\":32,\"live_fps\":null,\"source_type\":\"overlay\",\"is_menu_or_settings_visible\":true,\"scene_type\":\"gameplay\",\"is_cpu_bottlenecked\":false,\"warning_flag\":null,\"timestamp_sec\":1059}]}"
                            }
                          ]
                        }
                      ]
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            };
        });

        try
        {
            using var http = new HttpClient(handler);
            var client = new AzureOpenAiClient(http, new AzureOpenAiOptions
            {
                Endpoint = "https://demo-foundry.openai.azure.com",
                ApiKey = "test-azure-key",
                Deployment = "gpt-6-luna",
                ReasoningEffort = "low",
                ImageDetail = "high",
                MaxOutputTokens = 4096,
                RequestsPerMinute = 0
            });

            var video = new YouTubeVideoMetadata("zLF-lQUtGIc", "RTX 4070 Test", "Testing Games", new DateOnly(2026, 12, 1), "", 600);
            using var extracted = new ExtractedVideoFrames(
                tempDir,
                [new ExtractedChapterFrames(new VideoChapter("Cyberpunk 1080p", 61, 67), [new ExtractedFrame(65, frame1), new ExtractedFrame(66, frame2)])],
                isFullVideoMode: false,
                keepTempFrames: true);

            var result = await client.AnalyzeExtractedFramesAsync(
                video,
                extracted,
                [new GpuDto("rtx-4070-12gb", "GeForce RTX 4070", GpuVendor.Nvidia, 12, MemoryType.Gddr6X, 192, 2475, 200)],
                [new GameDto("cyberpunk-2077", "Cyberpunk 2077", 2020)],
                "rtx-4070-12gb");

            Assert.Equal("https://demo-foundry.openai.azure.com/openai/v1/responses", capturedUri);
            Assert.Equal("test-azure-key", capturedApiKey);

            using var reqDoc = JsonDocument.Parse(capturedBody!);
            Assert.Equal("gpt-6-luna", reqDoc.RootElement.GetProperty("model").GetString());
            Assert.Equal("low", reqDoc.RootElement.GetProperty("reasoning").GetProperty("effort").GetString());
            Assert.True(reqDoc.RootElement.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean());

            var content = reqDoc.RootElement.GetProperty("input")[0].GetProperty("content");
            Assert.Contains("@65s", content[0].GetProperty("text").GetString());
            Assert.Equal("input_image", content[1].GetProperty("type").GetString());
            Assert.Equal("high", content[1].GetProperty("detail").GetString());
            Assert.StartsWith("data:image/jpeg;base64,", content[1].GetProperty("image_url").GetString());

            Assert.True(result.IsValidBenchmark);
            Assert.Equal("Ryzen 7 9800X3D", result.TestCpu);
            var run = Assert.Single(result.Runs);
            Assert.Equal(95, run.AvgFps);
            Assert.Equal(74, run.Low1Pct);
            Assert.Equal(66, run.TimestampSec);

            Assert.NotNull(result.Usage);
            Assert.Equal(2500, result.Usage!.PromptTokens);
            Assert.Equal(500, result.Usage.CachedTokens);
            Assert.Equal(1800, result.Usage.ImageTokens);
            Assert.Equal(220, result.Usage.BillableOutputTokens);
            Assert.Equal("in=2,500 (cached=500, img=1,800) out=220 think=40 total=2,720 | finish=completed", ConsoleOutput.FormatUsage(result.Usage));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task AnalyzeExtractedFramesAsync_MaxOutputTokens_DoesNotRetry()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"gpu-bench-azure-max-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var frame = Path.Combine(tempDir, "f_001.jpg");
        await File.WriteAllBytesAsync(frame, [0xFF, 0xD8, 0xFF, 0xD9]);

        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """
                {
                  "status": "incomplete",
                  "incomplete_details": { "reason": "max_output_tokens" },
                  "usage": { "input_tokens": 1000, "output_tokens": 4096, "total_tokens": 5096 },
                  "output": []
                }
                """,
                Encoding.UTF8,
                "application/json")
        }));

        try
        {
            using var http = new HttpClient(handler);
            var client = new AzureOpenAiClient(http, new AzureOpenAiOptions
            {
                Endpoint = "https://demo-foundry.openai.azure.com",
                ApiKey = "test-azure-key",
                Deployment = "gpt-6-luna",
                RequestsPerMinute = 0
            });

            var video = new YouTubeVideoMetadata("zLF-lQUtGIc", "Test", "Testing Games", new DateOnly(2026, 12, 1), "", 600);
            using var extracted = new ExtractedVideoFrames(
                tempDir,
                [new ExtractedChapterFrames(new VideoChapter("Ch1", 10, 16), [new ExtractedFrame(15, frame)])],
                isFullVideoMode: false,
                keepTempFrames: true);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                client.AnalyzeExtractedFramesAsync(video, extracted, [], []));

            Assert.Contains("max_output_tokens", ex.Message);
            Assert.Equal(1, handler.CallCount);
            Assert.Equal(5096, client.SessionUsage.TotalTokens);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ParseResponsesPayload_HandlesRefusalAndMarkdownFences()
    {
        const string refusalJson = """
            {
              "status": "completed",
              "output": [
                {
                  "type": "message",
                  "content": [{ "type": "refusal", "refusal": "cannot read image" }]
                }
              ]
            }
            """;

        using var refusalDoc = JsonDocument.Parse(refusalJson);
        var refusalDto = AzureOpenAiClient.ParseResponsesPayload(refusalDoc.RootElement);
        Assert.False(refusalDto.IsValidBenchmark);
        Assert.Contains("cannot read image", refusalDto.RejectReason);

        const string fencedJson = """
            {
              "status": "completed",
              "output": [
                {
                  "type": "message",
                  "content": [{ "type": "output_text", "text": "```json\n{\"is_valid_benchmark\":false,\"reject_reason\":\"menu only\",\"runs\":[]}\n```" }]
                }
              ]
            }
            """;

        using var fencedDoc = JsonDocument.Parse(fencedJson);
        var fencedDto = AzureOpenAiClient.ParseResponsesPayload(fencedDoc.RootElement);
        Assert.False(fencedDto.IsValidBenchmark);
        Assert.Equal("menu only", fencedDto.RejectReason);
    }

    [Fact]
    public void ComputeMidpointFallbackTimestamps_AndFindMissedChapters_WorkAsExpected()
    {
        var chLong = new VideoChapter("Cyberpunk 1440p", 91, 97, FullStartSec: 30, FullEndSec: 100);
        var chShort = new VideoChapter("Tiny", 10, 14, FullStartSec: 10, FullEndSec: 14);
        var chHit = new VideoChapter("Cyberpunk 4K", 191, 197, FullStartSec: 100, FullEndSec: 200);

        var fbTimestamps = VideoFrameExtractor.ComputeMidpointFallbackTimestamps(chLong, framesPerChapter: 2, minChapterDurationSec: 15);
        Assert.Equal([65, 80], fbTimestamps);
        Assert.Empty(VideoFrameExtractor.ComputeMidpointFallbackTimestamps(chShort, framesPerChapter: 2, minChapterDurationSec: 15));

        var fbSections = VideoFrameExtractor.BuildMidpointFallbackSections([chLong, chShort], framesPerChapter: 2, minChapterDurationSec: 15, videoDurationSec: 200);
        Assert.Equal(2, fbSections.Count);
        Assert.Equal(65, fbSections[0].SectionStartSec);
        Assert.Equal(66, fbSections[0].SectionEndSec);
        Assert.Equal(80, fbSections[1].SectionStartSec);
        Assert.Equal(81, fbSections[1].SectionEndSec);

        var runs = new List<GeminiBenchmarkRunDto>
        {
            // Menu run must NOT mark chLong as satisfied
            new() { SceneType = "menu", TimestampSec = 96 },
            // Valid gameplay run marks chHit as satisfied
            new() { SceneType = "gameplay", TimestampSec = 195 }
        };

        var missed = AzureFrameBenchmarkAnalyzer.FindMissedChapters([chLong, chShort, chHit], runs, minFallbackChapterDurationSec: 15);
        var only = Assert.Single(missed);
        Assert.Equal("Cyberpunk 1440p", only.Title);
    }

    [Fact]
    public void ChapterParser_PopulatesFullChapterRange_AndPromptEnforcesMenuRule()
    {
        const string desc = """
            0:00 Intro
            0:30 Cyberpunk 2077 1080p
            1:40 Cyberpunk 2077 1440p
            """;

        var chapters = ChapterParser.Parse(desc, videoDurationSec: 180, tailWindowSec: 6);
        Assert.Equal(2, chapters.Count);
        Assert.Equal(30, chapters[0].FullStartSec);
        Assert.Equal(100, chapters[0].FullEndSec);
        Assert.Equal(91, chapters[0].StartSec);
        Assert.Equal(97, chapters[0].EndSec);

        var prompt = BenchmarkPromptBuilder.BuildSystemPrompt([], [], isFrameMode: true);
        Assert.Contains("ALWAYS set scene_type=\"menu\"", prompt);
        Assert.Contains("even when a live FPS overlay", prompt);
        Assert.Contains("is_menu_or_settings_visible", prompt);

        // Verify schema places is_menu_or_settings_visible before scene_type
        var schemaJson = JsonSerializer.Serialize(AzureOpenAiClient.StrictResponseSchema);
        var menuIdx = schemaJson.IndexOf("\"is_menu_or_settings_visible\"", StringComparison.Ordinal);
        var sceneIdx = schemaJson.IndexOf("\"scene_type\"", StringComparison.Ordinal);
        Assert.True(menuIdx > 0 && sceneIdx > menuIdx);

        // Defense-in-depth in BenchmarkValidator
        var validation = BenchmarkValidator.Validate(
            new GeminiExtractionDto
            {
                IsValidBenchmark = true,
                Runs =
                [
                    new GeminiBenchmarkRunDto
                    {
                        GpuSlug = "rtx-4070-12gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                        Resolution = "4k", Preset = "ultra", UpscalerTech = "fsr", UpscalerMode = "quality",
                        FrameGenMode = "off", RtLevel = "off", AvgFps = 185, Low1Pct = 25,
                        SourceType = "overlay", IsMenuOrSettingsVisible = true, SceneType = "gameplay", TimestampSec = 1229
                    }
                ]
            },
            [new GpuDto("rtx-4070-12gb", "GeForce RTX 4070", GpuVendor.Nvidia, 12, MemoryType.Gddr6X, 192, 2475, 200)],
            [new GameDto("cyberpunk-2077", "Cyberpunk 2077", 2020)]);
        Assert.False(validation.IsValid);
        Assert.Contains(validation.Warnings, w => w.Contains("menu/settings"));
    }

    [Theory]
    [InlineData(185, 46, "overlay", true)]   // ch014 stale menu spike (4.02x, diff 139)
    [InlineData(84, 50, "overlay", true)]    // ch011 stale menu spike (1.68x, diff 34)
    [InlineData(35, 95, "overlay", true)]    // reverse stale counter (2.71x, diff 60)
    [InlineData(53, 51, "overlay", false)]   // clean ch020 gameplay (1.04x)
    [InlineData(100, 70, "overlay", false)]  // normal gameplay dip (1.43x)
    [InlineData(30, 18, "overlay", false)]   // small absolute diff (12 < 20)
    [InlineData(185, null, "overlay", false)]
    [InlineData(185, 46, "chart", false)]
    public void IsStaleOverlayCounter_FlagsPollutedCountersOnly(int avgFps, int? liveFps, string sourceType, bool expectedStale)
    {
        Assert.Equal(expectedStale, BenchmarkValidator.IsStaleOverlayCounter(avgFps, liveFps, sourceType));
    }

    [Fact]
    public void Validate_DropsStaleOverlayCounterRun()
    {
        var validation = BenchmarkValidator.Validate(
            new GeminiExtractionDto
            {
                IsValidBenchmark = true,
                Runs =
                [
                    new GeminiBenchmarkRunDto
                    {
                        GpuSlug = "rx-7800-xt-16gb", GameSlug = "cyberpunk-2077", GameTitle = "Cyberpunk 2077",
                        Resolution = "4k", Preset = "ultra", UpscalerTech = "fsr", UpscalerMode = "quality",
                        FrameGenMode = "off", RtLevel = "off", AvgFps = 185, Low1Pct = 25, LiveFps = 46,
                        SourceType = "overlay", IsMenuOrSettingsVisible = false, SceneType = "gameplay", TimestampSec = 1229
                    }
                ]
            },
            [new GpuDto("rx-7800-xt-16gb", "Radeon RX 7800 XT", GpuVendor.Amd, 16, MemoryType.Gddr6, 256, 2430, 263)],
            [new GameDto("cyberpunk-2077", "Cyberpunk 2077", 2020)]);

        Assert.False(validation.IsValid);
        Assert.Contains(validation.Warnings, w => w.Contains("stale/polluted overlay counter"));
    }

    private sealed class FakeProcessRunner(Func<ProcessRunSpec, ProcessRunResult> handler) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunSpec spec, CancellationToken ct = default) =>
            Task.FromResult(handler(spec));
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return responder(request);
        }
    }
}
