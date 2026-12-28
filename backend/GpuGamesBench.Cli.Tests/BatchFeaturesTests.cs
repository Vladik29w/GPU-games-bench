using System.Text.Json;
using GpuGamesBench.Cli;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Cli.Services;
using Xunit;

namespace GpuGamesBench.Cli.Tests;

public sealed class BatchFeaturesTests
{
    [Fact]
    public void BatchListParser_ParsesCsvWhitespaceCommentsHeadersAndDuplicates()
    {
        const string input = """
            # Curated benchmark list
            url,gpu_slug
            https://youtu.be/RxaLjSw4-wM, rtx-3080-ti-12gb
            https://www.youtube.com/watch?v=XEFzFdSqQuc rtx-4070-12gb
            o5a9t2WvBRc
            // duplicate should be skipped
            https://youtu.be/o5a9t2WvBRc, rtx-5060-8gb
            https://example.com/bad-link, rtx-4070-12gb
            https://youtu.be/uMcPtv-FmWg; rx-9060-xt-16gb
            """;

        var result = BatchListParser.Parse(input);

        Assert.Equal(4, result.Entries.Count);
        Assert.Equal(new BatchVideoEntry("RxaLjSw4-wM", "rtx-3080-ti-12gb"), result.Entries[0]);
        Assert.Equal(new BatchVideoEntry("XEFzFdSqQuc", "rtx-4070-12gb"), result.Entries[1]);
        Assert.Equal(new BatchVideoEntry("o5a9t2WvBRc", null), result.Entries[2]);
        Assert.Equal(new BatchVideoEntry("uMcPtv-FmWg", "rx-9060-xt-16gb"), result.Entries[3]);
        Assert.Equal(2, result.Warnings.Count);
    }

    [Fact]
    public void ChunkChapters_SplitsIntoChunksOfTen()
    {
        var client = new GeminiClient(new HttpClient(), new GeminiOptions { ClipsPerRequest = 10 });
        var chapters = Enumerable.Range(0, 37)
            .Select(i => new VideoChapter($"Ch {i}", i * 20, i * 20 + 10))
            .ToList();

        var chunks = client.ChunkChapters(chapters);

        Assert.Equal([10, 10, 10, 7], chunks.Select(c => c.Count).ToArray());
    }

    [Fact]
    public void NormalizeTimestampForChapters_HandlesSingleAndMultiClipChunks()
    {
        var single = new List<VideoChapter> { new("Test", 100, 110) };
        Assert.Equal(108, GeminiClient.NormalizeTimestampForChapters(8, single));
        Assert.Equal(109, GeminiClient.NormalizeTimestampForChapters(109, single));

        var multi = new List<VideoChapter> { new("A", 100, 110), new("B", 200, 210) };
        Assert.Equal(207, GeminiClient.NormalizeTimestampForChapters(207, multi));
        Assert.Equal(100, GeminiClient.NormalizeTimestampForChapters(-5, multi));
    }

    [Fact]
    public void ParseBatchStatus_ReadsNestedInlinedResponsesAndItemErrors()
    {
        const string json = """
            {
              "name": "batches/job-123",
              "done": true,
              "metadata": {
                "state": "BATCH_STATE_SUCCEEDED",
                "output": {
                  "inlinedResponses": {
                    "inlinedResponses": [
                      {
                        "metadata": { "key": "vid1__c0" },
                        "response": {
                          "candidates": [
                            {
                              "content": {
                                "parts": [
                                  { "text": "{\"is_valid_benchmark\":true,\"test_cpu\":\"Ryzen 7 9800X3D\",\"runs\":[]}" }
                                ]
                              }
                            }
                          ]
                        }
                      },
                      {
                        "metadata": { "key": "vid2__c0" },
                        "error": { "message": "temporary failure" }
                      }
                    ]
                  }
                }
              }
            }
            """;

        using var doc = JsonDocument.Parse(json);
        var status = GeminiClient.ParseBatchStatus(doc.RootElement, "batches/fallback", ["vid1__c0", "vid2__c0"]);

        Assert.True(status.Done);
        Assert.True(GeminiClient.IsSucceededState(status.State));
        Assert.Equal(2, status.Results.Count);

        Assert.Equal("vid1__c0", status.Results[0].Key);
        Assert.NotNull(status.Results[0].Extraction);
        Assert.Equal("Ryzen 7 9800X3D", status.Results[0].Extraction!.TestCpu);

        Assert.Equal("vid2__c0", status.Results[1].Key);
        Assert.Null(status.Results[1].Extraction);
        Assert.Equal("temporary failure", status.Results[1].Error);
    }
}
