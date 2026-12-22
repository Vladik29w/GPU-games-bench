namespace GpuGamesBench.Api.Models;

public class BenchmarkResult
{
    public int Id { get; set; }
    public int GpuId { get; set; }
    public Gpu? Gpu { get; set; }

    public int GameId { get; set; }
    public Game? Game { get; set; }

    public required string Resolution { get; set; }
    public required string QualityPreset { get; set; }
    public double AvgFps { get; set; }
    public double? OnePercentLowFps { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
