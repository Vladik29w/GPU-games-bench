using System.Text.RegularExpressions;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Api.Validation;

public static partial class GpuRequestValidator
{
    private const int SlugMaxLength = 80;
    private const int NameMaxLength = 120;

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();

    public static Dictionary<string, string[]> ValidateCreate(GpuDto? request)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (request is null)
        {
            AddError(errors, "body", "GPU payload is required.");
            return ToDictionary(errors);
        }

        ValidateSlug(request.Slug, errors);
        ValidateFields(
            request.Name,
            request.Vendor,
            request.VramGb,
            request.MemoryType,
            request.BusWidthBit,
            request.BoostClockMhz,
            request.TdpW,
            errors);

        return ToDictionary(errors);
    }

    public static Dictionary<string, string[]> ValidateUpsert(string? slug, UpsertGpuRequestDto? request)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        ValidateSlug(slug, errors);

        if (request is null)
        {
            AddError(errors, "body", "GPU payload is required.");
            return ToDictionary(errors);
        }

        ValidateFields(
            request.Name,
            request.Vendor,
            request.VramGb,
            request.MemoryType,
            request.BusWidthBit,
            request.BoostClockMhz,
            request.TdpW,
            errors);

        return ToDictionary(errors);
    }

    public static string NormalizeSlug(string slug) => slug.Trim().ToLowerInvariant();

    private static void ValidateSlug(string? slug, Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            AddError(errors, "slug", "Slug is required.");
            return;
        }

        var normalized = NormalizeSlug(slug);
        if (normalized.Length > SlugMaxLength)
        {
            AddError(errors, "slug", $"Slug must be at most {SlugMaxLength} characters.");
        }
        else if (!SlugPattern().IsMatch(normalized))
        {
            AddError(errors, "slug", "Slug must contain only lowercase letters, digits, and single hyphens.");
        }
    }

    private static void ValidateFields(
        string? name,
        GpuVendor vendor,
        short vramGb,
        MemoryType? memoryType,
        short? busWidthBit,
        short? boostClockMhz,
        short? tdpW,
        Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > NameMaxLength)
        {
            AddError(errors, "name", $"Name is required and must be at most {NameMaxLength} characters.");
        }

        if (!Enum.IsDefined(vendor))
        {
            AddError(errors, "vendor", $"Value '{vendor}' is not a valid {nameof(GpuVendor)}.");
        }

        if (vramGb <= 0)
        {
            AddError(errors, "vramGb", "VramGb must be greater than 0.");
        }

        if (memoryType is { } mem && !Enum.IsDefined(mem))
        {
            AddError(errors, "memoryType", $"Value '{mem}' is not a valid {nameof(MemoryType)}.");
        }

        if (busWidthBit is <= 0)
        {
            AddError(errors, "busWidthBit", "BusWidthBit must be greater than 0.");
        }

        if (boostClockMhz is <= 0)
        {
            AddError(errors, "boostClockMhz", "BoostClockMhz must be greater than 0.");
        }

        if (tdpW is <= 0)
        {
            AddError(errors, "tdpW", "TdpW must be greater than 0.");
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

    private static Dictionary<string, string[]> ToDictionary(Dictionary<string, List<string>> errors) =>
        errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray(), StringComparer.Ordinal);
}
