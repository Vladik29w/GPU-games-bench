using System.Net;
using System.Text;
using System.Text.Json;
using GpuGamesBench.Cli;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Cli.Services;
using GpuGamesBench.Contracts;
using Xunit;

namespace GpuGamesBench.Cli.Tests;

public sealed class CostOptimizationTests
{
    [Fact]
    public void ChapterParser_SupportsCustomTailWindow_AndFiltersNewNonGameplayAndResolutions()
    {
        const string description = """
            0:00 Intro
            0:10 Graphics Settings
            0:20 Settings
            0:30 Cyberpunk 2077 1080p Max Settings
            1:10 Thermals
            1:30 Power Draw
            1:50 Alan Wake 2 1440p Ultra
            2:30 Starfield 480p
            2:50 Control 2560x1080
            3:10 Metro Exodus 3840x1600
            3:30 Doom Eternal 7680x4320
            3:50 Forza Horizon 5 UWQHD
            4:10 Overclocking
            4:30 Red Dead Redemption 2 4K
            """;

        var chapters = ChapterParser.Parse(description, videoDurationSec: 330, tailWindowSec: 6);

        Assert.Equal(
            [
                "Cyberpunk 2077 1080p Max Settings",
                "Alan Wake 2 1440p Ultra",
                "Red Dead Redemption 2 4K"
            ],
            chapters.Select(c => c.Title).ToArray());

        // 0:30 (30s) .. 1:10 (70s) -> end=67, start=61 (6s tail)
        Assert.Equal(61, chapters[0].StartSec);
        Assert.Equal(67, chapters[0].EndSec);

        // 1:50 (110s) .. 2:30 (150s) -> end=147, start=141 (6s tail)
        Assert.Equal(141, chapters[1].StartSec);
        Assert.Equal(147, chapters[1].EndSec);

        // 4:30 (270s) .. 330s -> end=327, start=321 (6s tail)
        Assert.Equal(321, chapters[2].StartSec);
        Assert.Equal(327, chapters[2].EndSec);
    }

    [Fact]
    public void CleanDescription_StripsUrlsAndTimestamps_AndTruncates()
    {
        const string desc = """
            Test PC: Ryzen 7 9800X3D | RTX 4070 12GB | 32GB DDR5
            Affiliate: https://example.com/buy-now
            0:00 Intro
            0:06 Cyberpunk 2077 1080p - https://example.com/cp2077
            Driver: 572.16 WHQL
            """;

        var cleaned = GeminiClient.CleanDescription(desc, maxChars: 500, stripTimestamps: true);

        Assert.DoesNotContain("https://", cleaned);
        Assert.DoesNotContain("0:00", cleaned);
        Assert.DoesNotContain("Cyberpunk 2077", cleaned);
        Assert.Contains("Ryzen 7 9800X3D", cleaned);
        Assert.Contains("Driver: 572.16 WHQL", cleaned);

        var truncated = GeminiClient.CleanDescription(desc, maxChars: 20, stripTimestamps: true);
        Assert.True(truncated.Length <= 20);
    }

    [Fact]
    public void ConsoleOutput_FormatUsage_FormatsTokenCountsCleanly()
    {
        var separateUsage = new GeminiUsageStats(
            PromptTokens: 10_000,
            CachedTokens: 2_000,
            CandidatesTokens: 1_000,
            ThoughtTokens: 1_000,
            TotalTokens: 12_000,
            FinishReason: "STOP",
            RequestCount: 1);

        Assert.Equal(8_000, separateUsage.UncachedInputTokens);
        Assert.Equal(2_000, separateUsage.BillableOutputTokens);

        var formatted = ConsoleOutput.FormatUsage(separateUsage);
        Assert.Equal("in=10,000 (cached=2,000) out=1,000 think=1,000 total=12,000 | finish=STOP", formatted);
    }

    [Fact]
    public void ParseBatchStatus_ExtractsUsageMetadataAndFinishReason()
    {
        const string json = """
            {
              "name": "batches/job-usage",
              "done": true,
              "metadata": {
                "state": "BATCH_STATE_SUCCEEDED",
                "output": {
                  "inlinedResponses": [
                    {
                      "metadata": { "key": "vid1__c0" },
                      "response": {
                        "usageMetadata": {
                          "promptTokenCount": 8000,
                          "cachedContentTokenCount": 1000,
                          "candidatesTokenCount": 500,
                          "thoughtsTokenCount": 300,
                          "totalTokenCount": 8800
                        },
                        "candidates": [
                          {
                            "finishReason": "STOP",
                            "content": {
                              "parts": [
                                { "text": "{\"is_valid_benchmark\":true,\"runs\":[]}" }
                              ]
                            }
                          }
                        ]
                      }
                    }
                  ]
                }
              }
            }
            """;

        using var doc = JsonDocument.Parse(json);
        var status = GeminiClient.ParseBatchStatus(doc.RootElement, "batches/fallback", ["vid1__c0"]);
        var item = Assert.Single(status.Results);

        Assert.NotNull(item.Usage);
        Assert.Equal(8000, item.Usage!.PromptTokens);
        Assert.Equal(1000, item.Usage.CachedTokens);
        Assert.Equal(500, item.Usage.CandidatesTokens);
        Assert.Equal(300, item.Usage.ThoughtTokens);
        Assert.Equal(8800, item.Usage.TotalTokens);
        Assert.Equal("STOP", item.Usage.FinishReason);
    }

    [Fact]
    public async Task AnalyzeVideoAsync_FullVideoFallback_SendsConfiguredFps_AndRecordsUsage()
    {
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(async req =>
        {
            capturedBody = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "usageMetadata": {
                        "promptTokenCount": 4000,
                        "candidatesTokenCount": 200,
                        "thoughtsTokenCount": 100,
                        "totalTokenCount": 4300
                      },
                      "candidates": [
                        {
                          "finishReason": "STOP",
                          "content": { "parts": [ { "text": "{\"is_valid_benchmark\":false,\"reject_reason\":\"no overlay\",\"runs\":[]}" } ] }
                        }
                      ]
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var client = new GeminiClient(http, new GeminiOptions
        {
            ApiKey = "test-key",
            Model = "gemini-3.8-flash",
            VideoFps = 0.4,
            MaxOutputTokens = 4096,
            RequestsPerMinute = 0
        });

        var video = new YouTubeVideoMetadata("dQw4w9WgXcQ", "Test Video", "Testing Games", new DateOnly(2026, 12, 1), "Desc https://foo.bar", 600);
        var result = await client.AnalyzeVideoAsync(video, [], [], []);

        Assert.NotNull(capturedBody);
        using var reqDoc = JsonDocument.Parse(capturedBody!);
        var fps = reqDoc.RootElement
            .GetProperty("contents")[0]
            .GetProperty("parts")[0]
            .GetProperty("videoMetadata")
            .GetProperty("fps")
            .GetDouble();
        Assert.Equal(0.4, fps);

        var maxOut = reqDoc.RootElement.GetProperty("generationConfig").GetProperty("maxOutputTokens").GetInt32();
        Assert.Equal(4096, maxOut);

        Assert.NotNull(result.Usage);
        Assert.Equal(4300, result.Usage!.TotalTokens);
        Assert.Equal(4300, client.SessionUsage.TotalTokens);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task AnalyzeVideoAsync_MaxTokensFinishReason_DoesNotRetry_AndTracksWastedUsage()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """
                {
                  "usageMetadata": {
                    "promptTokenCount": 5000,
                    "candidatesTokenCount": 6144,
                    "totalTokenCount": 11144
                  },
                  "candidates": [
                    {
                      "finishReason": "MAX_TOKENS",
                      "content": { "parts": [ { "text": "{\"is_valid_benchmark\":true,\"runs\":[" } ] }
                    }
                  ]
                }
                """,
                Encoding.UTF8,
                "application/json")
        }));

        using var http = new HttpClient(handler);
        var client = new GeminiClient(http, new GeminiOptions
        {
            ApiKey = "test-key",
            Model = "gemini-3.8-flash",
            MaxOutputTokens = 6144,
            RequestsPerMinute = 0
        });

        var video = new YouTubeVideoMetadata("dQw4w9WgXcQ", "Test Video", "Testing Games", new DateOnly(2026, 12, 1), "", 600);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.AnalyzeVideoAsync(video, [], [], []));

        Assert.Contains("MAX_TOKENS", ex.Message);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(11_144, client.SessionUsage.TotalTokens);
        Assert.Equal(1, client.SessionUsage.RequestCount);
    }

    [Fact]
    public void RejectedVideoStore_PersistsAndRemovesEntries()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"gpu-bench-rejected-{Guid.NewGuid():N}.json");
        try
        {
            var store = RejectedVideoStore.Load(tempPath);
            store.MarkRejected("abc12345678", "laptop GPU");

            var reloaded = RejectedVideoStore.Load(tempPath);
            Assert.True(reloaded.TryGet("abc12345678", out var entry));
            Assert.Equal("laptop GPU", entry!.Reason);

            reloaded.Remove("abc12345678");
            var afterRemove = RejectedVideoStore.Load(tempPath);
            Assert.False(afterRemove.TryGet("abc12345678", out _));
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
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
