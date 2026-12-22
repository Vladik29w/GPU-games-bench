namespace GpuGamesBench.Api.Models;

public sealed class Game
{
    public short Id { get; set; }
    public required string Slug { get; set; }
    public required string Title { get; set; }
    public short? ReleaseYear { get; set; }

    public ICollection<BenchmarkRun> BenchmarkRuns { get; set; } = [];
}
