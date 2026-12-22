using GpuGamesBench.Contracts;

namespace GpuGamesBench.Api.Validation;

public static class IngestRequestValidator
{
    public static Dictionary<string, string[]> Validate(IngestRequestDto request)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        ValidateVideo(request.Video, errors);

        if (request.Runs is null || request.Runs.Count == 0)
        {
            AddError(errors, "runs", "At least one benchmark run is required.");
        }
        else
        {
            for (var i = 0; i < request.Runs.Count; i++)
            {
                ValidateRun(request.Runs[i], $"runs[{i}]", errors);
            }
        }

        return errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray(), StringComparer.Ordinal);
    }

    private static void ValidateVideo(IngestVideoDto? video, Dictionary<string, List<string>> errors)
    {
        if (video is null)
        {
            AddError(errors, "video", "Video metadata is required.");
            return;
        }

        ValidateRequiredString(errors, "video.youtubeVideoId", video.YoutubeVideoId, 32, "YoutubeVideoId");
        ValidateRequiredString(errors, "video.channelName", video.ChannelName, 120, "ChannelName");
        ValidateRequiredString(errors, "video.title", video.Title, 300, "Title");

        if (video.TestCpu is not null && video.TestCpu.Trim().Length > 120)
        {
            AddError(errors, "video.testCpu", "TestCpu must be at most 120 characters.");
        }
    }

    private static void ValidateRun(IngestBenchmarkRunDto run, string prefix, Dictionary<string, List<string>> errors)
    {
        ValidateRequiredString(errors, $"{prefix}.gpuSlug", run.GpuSlug, 80, "GpuSlug");
        ValidateRequiredString(errors, $"{prefix}.gameSlug", run.GameSlug, 120, "GameSlug");
        ValidateRequiredString(errors, $"{prefix}.gameTitle", run.GameTitle, 160, "GameTitle");

        ValidateDefinedEnum(errors, $"{prefix}.resolution", run.Resolution);
        ValidateDefinedEnum(errors, $"{prefix}.preset", run.Preset);
        ValidateDefinedEnum(errors, $"{prefix}.upscalerTech", run.UpscalerTech);
        ValidateDefinedEnum(errors, $"{prefix}.upscalerMode", run.UpscalerMode);
        ValidateDefinedEnum(errors, $"{prefix}.frameGenMode", run.FrameGenMode);
        ValidateDefinedEnum(errors, $"{prefix}.rtLevel", run.RtLevel);
        ValidateDefinedEnum(errors, $"{prefix}.sourceType", run.SourceType);

        if (run.WarningFlag is not null && run.WarningFlag.Trim().Length > 48)
        {
            AddError(errors, $"{prefix}.warningFlag", "WarningFlag must be at most 48 characters.");
        }

        if (run.AvgFps <= 0)
        {
            AddError(errors, $"{prefix}.avgFps", "AvgFps must be greater than 0.");
        }

        if (run.Low1Pct is not null && (run.Low1Pct <= 0 || run.Low1Pct > run.AvgFps))
        {
            AddError(errors, $"{prefix}.low1Pct", "Low1Pct must be greater than 0 and less than or equal to AvgFps.");
        }

        if (run.TimestampSec < 0)
        {
            AddError(errors, $"{prefix}.timestampSec", "TimestampSec must be greater than or equal to 0.");
        }
    }

    private static void ValidateRequiredString(
        Dictionary<string, List<string>> errors,
        string field,
        string? value,
        int maxLength,
        string label)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > maxLength)
        {
            AddError(errors, field, $"{label} is required and must be at most {maxLength} characters.");
        }
    }

    private static void ValidateDefinedEnum<TEnum>(
        Dictionary<string, List<string>> errors,
        string field,
        TEnum value)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            AddError(errors, field, $"Value '{value}' is not a valid {typeof(TEnum).Name}.");
        }
    }

    private static void AddError(Dictionary<string, List<string>> errors, string key, string message)
    {
        if (!errors.TryGetValue(key, out var list))
        {
            list = [];
            errors[key] = list;
        }

        list.Add(message);
    }
}
