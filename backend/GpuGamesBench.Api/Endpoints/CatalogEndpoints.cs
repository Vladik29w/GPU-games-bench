using GpuGamesBench.Api.Common;
using GpuGamesBench.Api.Services;

namespace GpuGamesBench.Api.Endpoints;

public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api").WithTags("Catalog");

        group.MapGet("/gpus", GetGpusAsync)
            .WithName("GetGpus")
            .CacheOutput(CacheTags.Gpus);

        group.MapGet("/games", GetGamesAsync)
            .WithName("GetGames")
            .CacheOutput(CacheTags.Games);

        return app;
    }

    private static async Task<IResult> GetGpusAsync(CatalogService catalogService, CancellationToken ct) =>
        Results.Ok(await catalogService.GetGpusAsync(ct));

    private static async Task<IResult> GetGamesAsync(CatalogService catalogService, CancellationToken ct) =>
        Results.Ok(await catalogService.GetGamesAsync(ct));
}
