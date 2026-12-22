using GpuGamesBench.Contracts;

namespace GpuGamesBench.Api.Models;

public sealed class BenchmarkRun
{
    public int Id { get; set; }
    public short GpuId { get; set; }
    public short GameId { get; set; }
    public int VideoId { get; set; }

    public Resolution Resolution { get; set; }
    public GraphicsPreset Preset { get; set; }
    public UpscalerTech UpscalerTech { get; set; }
    public UpscalerMode UpscalerMode { get; set; }
    public FrameGenMode FrameGenMode { get; set; }
    public RtLevel RtLevel { get; set; }

    public short AvgFps { get; set; }
    public short? Low1Pct { get; set; }
    public BenchmarkSourceType SourceType { get; set; }
    public string? WarningFlag { get; set; }
    public int TimestampSec { get; set; }

    public Gpu Gpu { get; set; } = null!;
    public Game Game { get; set; } = null!;
    public Video Video { get; set; } = null!;
}
