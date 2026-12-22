namespace GpuGamesBench.Api.Models;

public class Game
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public int ReleaseYear { get; set; }
    public string? Engine { get; set; }

    public ICollection<BenchmarkResult> Benchmarks { get; set; } = [];
}
