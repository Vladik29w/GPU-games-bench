namespace GpuGamesBench.Api.Models;

public class Gpu
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Manufacturer { get; set; }
    public int VramGb { get; set; }
    public int ReleaseYear { get; set; }

    public ICollection<BenchmarkResult> Benchmarks { get; set; } = [];
}
