using GpuGamesBench.Api.Common;
using GpuGamesBench.Api.Services;

namespace GpuGamesBench.Api.Endpoints;

public static class CompareEndpoints
{
    public static IEndpointRouteBuilder MapCompareEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/compare", CompareAsync)
            .WithName("CompareGpus")
            .WithTags("Compare")
            .CacheOutput(CacheTags.Compare);

        return app;
    }

    private static async Task<IResult> CompareAsync(
        [AsParameters] CompareQuery query,
        CompareService compareService,
        CancellationToken ct)
    {
        var result = await compareService.CompareAsync(query, ct);
        return result.ToHttpResult();
    }
}
