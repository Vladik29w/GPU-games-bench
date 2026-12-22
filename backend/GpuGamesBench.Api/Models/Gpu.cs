using GpuGamesBench.Contracts;

namespace GpuGamesBench.Api.Models;

public sealed class Gpu
{
    public short Id { get; set; }
    public required string Slug { get; set; }
    public required string Name { get; set; }
    public GpuVendor Vendor { get; set; }
    public short VramGb { get; set; }
    public MemoryType? MemoryType { get; set; }
    public short? BusWidthBit { get; set; }
    public short? BoostClockMhz { get; set; }
    public short? TdpW { get; set; }

    public ICollection<BenchmarkRun> BenchmarkRuns { get; set; } = [];
}
