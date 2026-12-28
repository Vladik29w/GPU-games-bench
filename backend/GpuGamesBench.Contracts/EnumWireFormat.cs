using System.Text.Json;
using System.Text.Json.Serialization;

namespace GpuGamesBench.Contracts;

public static class EnumWireFormat
{
    public static string ToWire(this GpuVendor value) => value switch
    {
        GpuVendor.Nvidia => "NVIDIA",
        GpuVendor.Amd => "AMD",
        GpuVendor.Intel => "Intel",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseGpuVendor(string? value, out GpuVendor result)
    {
        switch (value?.Trim().ToUpperInvariant())
        {
            case "NVIDIA": result = GpuVendor.Nvidia; return true;
            case "AMD": result = GpuVendor.Amd; return true;
            case "INTEL": result = GpuVendor.Intel; return true;
            default: result = default; return false;
        }
    }

    public static string ToWire(this MemoryType value) => value switch
    {
        MemoryType.Gddr5 => "GDDR5",
        MemoryType.Gddr5X => "GDDR5X",
        MemoryType.Gddr6 => "GDDR6",
        MemoryType.Gddr6X => "GDDR6X",
        MemoryType.Gddr7 => "GDDR7",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseMemoryType(string? value, out MemoryType result)
    {
        switch (value?.Trim().ToUpperInvariant())
        {
            case "GDDR5": result = MemoryType.Gddr5; return true;
            case "GDDR5X": result = MemoryType.Gddr5X; return true;
            case "GDDR6": result = MemoryType.Gddr6; return true;
            case "GDDR6X": result = MemoryType.Gddr6X; return true;
            case "GDDR7": result = MemoryType.Gddr7; return true;
            default: result = default; return false;
        }
    }

    public static string ToWire(this Resolution value) => value switch
    {
        Resolution.R1080p => "1080p",
        Resolution.R1440p => "1440p",
        Resolution.R4k => "4k",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseResolution(string? value, out Resolution result)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "1080p": result = Resolution.R1080p; return true;
            case "1440p": result = Resolution.R1440p; return true;
            case "4k": result = Resolution.R4k; return true;
            default: result = default; return false;
        }
    }

    public static string ToWire(this GraphicsPreset value) => value switch
    {
        GraphicsPreset.Low => "low",
        GraphicsPreset.Medium => "medium",
        GraphicsPreset.High => "high",
        GraphicsPreset.Ultra => "ultra",
        GraphicsPreset.Max => "max",
        GraphicsPreset.Custom => "custom",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseGraphicsPreset(string? value, out GraphicsPreset result)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "low": result = GraphicsPreset.Low; return true;
            case "medium": result = GraphicsPreset.Medium; return true;
            case "high": result = GraphicsPreset.High; return true;
            case "ultra": result = GraphicsPreset.Ultra; return true;
            case "max": result = GraphicsPreset.Max; return true;
            case "custom": result = GraphicsPreset.Custom; return true;
            default: result = default; return false;
        }
    }

    public static string ToWire(this UpscalerTech value) => value switch
    {
        UpscalerTech.Native => "native",
        UpscalerTech.Dlss => "dlss",
        UpscalerTech.Fsr => "fsr",
        UpscalerTech.Xess => "xess",
        UpscalerTech.Tsr => "tsr",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseUpscalerTech(string? value, out UpscalerTech result)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "native": result = UpscalerTech.Native; return true;
            case "dlss": result = UpscalerTech.Dlss; return true;
            case "fsr": result = UpscalerTech.Fsr; return true;
            case "xess": result = UpscalerTech.Xess; return true;
            case "tsr": result = UpscalerTech.Tsr; return true;
            default: result = default; return false;
        }
    }

    public static string ToWire(this UpscalerMode value) => value switch
    {
        UpscalerMode.Native => "native",
        UpscalerMode.UltraQuality => "ultra_quality",
        UpscalerMode.Quality => "quality",
        UpscalerMode.Balanced => "balanced",
        UpscalerMode.Performance => "performance",
        UpscalerMode.UltraPerformance => "ultra_performance",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseUpscalerMode(string? value, out UpscalerMode result)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "native": result = UpscalerMode.Native; return true;
            case "ultra_quality": result = UpscalerMode.UltraQuality; return true;
            case "quality": result = UpscalerMode.Quality; return true;
            case "balanced": result = UpscalerMode.Balanced; return true;
            case "performance": result = UpscalerMode.Performance; return true;
            case "ultra_performance": result = UpscalerMode.UltraPerformance; return true;
            default: result = default; return false;
        }
    }

    public static string ToWire(this FrameGenMode value) => value switch
    {
        FrameGenMode.Off => "off",
        FrameGenMode.X2 => "2x",
        FrameGenMode.X3 => "3x",
        FrameGenMode.X4 => "4x",
        FrameGenMode.X6 => "6x",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseFrameGenMode(string? value, out FrameGenMode result)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "off": result = FrameGenMode.Off; return true;
            case "2x": result = FrameGenMode.X2; return true;
            case "3x": result = FrameGenMode.X3; return true;
            case "4x": result = FrameGenMode.X4; return true;
            case "6x": result = FrameGenMode.X6; return true;
            default: result = default; return false;
        }
    }

    public static string ToWire(this RtLevel value) => value switch
    {
        RtLevel.Off => "off",
        RtLevel.Rt => "rt",
        RtLevel.PathTracing => "path_tracing",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseRtLevel(string? value, out RtLevel result)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "off": result = RtLevel.Off; return true;
            case "rt": result = RtLevel.Rt; return true;
            case "path_tracing": result = RtLevel.PathTracing; return true;
            default: result = default; return false;
        }
    }

    public static string ToWire(this BenchmarkSourceType value) => value switch
    {
        BenchmarkSourceType.Chart => "chart",
        BenchmarkSourceType.Overlay => "overlay",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseSourceType(string? value, out BenchmarkSourceType result)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "chart": result = BenchmarkSourceType.Chart; return true;
            case "overlay": result = BenchmarkSourceType.Overlay; return true;
            default: result = default; return false;
        }
    }
}

public abstract class MappedEnumJsonConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    protected abstract string ToWireValue(TEnum value);
    protected abstract bool TryParseWireValue(string? value, out TEnum result);

    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var raw = reader.GetString();
            if (TryParseWireValue(raw, out var parsed))
            {
                return parsed;
            }

            throw new JsonException($"Invalid value '{raw}' for enum {typeof(TEnum).Name}.");
        }

        if (reader.TokenType == JsonTokenType.Number && reader.TryGetByte(out var byteVal))
        {
            var candidate = (TEnum)Enum.ToObject(typeof(TEnum), byteVal);
            if (Enum.IsDefined(candidate))
            {
                return candidate;
            }
        }

        throw new JsonException($"Unable to convert token {reader.TokenType} to enum {typeof(TEnum).Name}.");
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) =>
        writer.WriteStringValue(ToWireValue(value));
}

public sealed class GpuVendorJsonConverter : MappedEnumJsonConverter<GpuVendor>
{
    protected override string ToWireValue(GpuVendor value) => value.ToWire();
    protected override bool TryParseWireValue(string? value, out GpuVendor result) => EnumWireFormat.TryParseGpuVendor(value, out result);
}

public sealed class MemoryTypeJsonConverter : MappedEnumJsonConverter<MemoryType>
{
    protected override string ToWireValue(MemoryType value) => value.ToWire();
    protected override bool TryParseWireValue(string? value, out MemoryType result) => EnumWireFormat.TryParseMemoryType(value, out result);
}

public sealed class ResolutionJsonConverter : MappedEnumJsonConverter<Resolution>
{
    protected override string ToWireValue(Resolution value) => value.ToWire();
    protected override bool TryParseWireValue(string? value, out Resolution result) => EnumWireFormat.TryParseResolution(value, out result);
}

public sealed class GraphicsPresetJsonConverter : MappedEnumJsonConverter<GraphicsPreset>
{
    protected override string ToWireValue(GraphicsPreset value) => value.ToWire();
    protected override bool TryParseWireValue(string? value, out GraphicsPreset result) => EnumWireFormat.TryParseGraphicsPreset(value, out result);
}

public sealed class UpscalerTechJsonConverter : MappedEnumJsonConverter<UpscalerTech>
{
    protected override string ToWireValue(UpscalerTech value) => value.ToWire();
    protected override bool TryParseWireValue(string? value, out UpscalerTech result) => EnumWireFormat.TryParseUpscalerTech(value, out result);
}

public sealed class UpscalerModeJsonConverter : MappedEnumJsonConverter<UpscalerMode>
{
    protected override string ToWireValue(UpscalerMode value) => value.ToWire();
    protected override bool TryParseWireValue(string? value, out UpscalerMode result) => EnumWireFormat.TryParseUpscalerMode(value, out result);
}

public sealed class FrameGenModeJsonConverter : MappedEnumJsonConverter<FrameGenMode>
{
    protected override string ToWireValue(FrameGenMode value) => value.ToWire();
    protected override bool TryParseWireValue(string? value, out FrameGenMode result) => EnumWireFormat.TryParseFrameGenMode(value, out result);
}

public sealed class RtLevelJsonConverter : MappedEnumJsonConverter<RtLevel>
{
    protected override string ToWireValue(RtLevel value) => value.ToWire();
    protected override bool TryParseWireValue(string? value, out RtLevel result) => EnumWireFormat.TryParseRtLevel(value, out result);
}

public sealed class BenchmarkSourceTypeJsonConverter : MappedEnumJsonConverter<BenchmarkSourceType>
{
    protected override string ToWireValue(BenchmarkSourceType value) => value.ToWire();
    protected override bool TryParseWireValue(string? value, out BenchmarkSourceType result) => EnumWireFormat.TryParseSourceType(value, out result);
}
