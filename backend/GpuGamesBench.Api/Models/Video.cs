namespace GpuGamesBench.Api.Models;

public sealed class Video
{
    public int Id { get; set; }
    public required string YoutubeVideoId { get; set; }
    public required string ChannelName { get; set; }
    public required string Title { get; set; }
    public string? TestCpu { get; set; }
    public DateOnly PublishedAt { get; set; }
    public DateTimeOffset ParsedAt { get; set; }

    public ICollection<BenchmarkRun> BenchmarkRuns { get; set; } = [];
}
