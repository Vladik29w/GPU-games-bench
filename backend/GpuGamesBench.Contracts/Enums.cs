using System.Text.Json.Serialization;

namespace GpuGamesBench.Contracts;

[JsonConverter(typeof(GpuVendorJsonConverter))]
public enum GpuVendor : byte
{
    Nvidia = 1,
    Amd = 2,
    Intel = 3
}

[JsonConverter(typeof(MemoryTypeJsonConverter))]
public enum MemoryType : byte
{
    Gddr5 = 1,
    Gddr5X = 2,
    Gddr6 = 3,
    Gddr6X = 4,
    Gddr7 = 5
}

[JsonConverter(typeof(ResolutionJsonConverter))]
public enum Resolution : byte
{
    R1080p = 1,
    R1440p = 2,
    R4k = 3
}

[JsonConverter(typeof(GraphicsPresetJsonConverter))]
public enum GraphicsPreset : byte
{
    Low = 1,
    Medium = 2,
    High = 3,
    Ultra = 4,
    Max = 5,
    Custom = 6
}

[JsonConverter(typeof(UpscalerTechJsonConverter))]
public enum UpscalerTech : byte
{
    Native = 0,
    Dlss = 1,
    Fsr = 2,
    Xess = 3,
    Tsr = 4
}

[JsonConverter(typeof(UpscalerModeJsonConverter))]
public enum UpscalerMode : byte
{
    Native = 0,
    Quality = 2,
    Balanced = 3,
    Performance = 4,
    UltraPerformance = 5,
    UltraQuality = 6
}

[JsonConverter(typeof(FrameGenModeJsonConverter))]
public enum FrameGenMode : byte
{
    Off = 0,
    X2 = 2,
    X3 = 3,
    X4 = 4,
    X6 = 6
}

[JsonConverter(typeof(RtLevelJsonConverter))]
public enum RtLevel : byte
{
    Off = 0,
    Rt = 1,
    PathTracing = 2
}

[JsonConverter(typeof(BenchmarkSourceTypeJsonConverter))]
public enum BenchmarkSourceType : byte
{
    Chart = 1,
    Overlay = 2
}
