using GpuGamesBench.Api.Filters;
using GpuGamesBench.Api.Services;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Api.Endpoints;

public static class AdminGpuEndpoints
{
    public static IEndpointRouteBuilder MapAdminGpuEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/gpus")
            .WithTags("Admin")
            .AddEndpointFilter<AdminAuthFilter>();

        admin.MapPost("/", CreateGpuAsync)
            .WithName("AdminCreateGpu");

        admin.MapPut("/{slug}", UpsertGpuAsync)
            .WithName("AdminUpsertGpu");

        admin.MapDelete("/{slug}", DeleteGpuAsync)
            .WithName("AdminDeleteGpu");

        return app;
    }

    private static async Task<IResult> CreateGpuAsync(
        GpuDto request,
        AdminGpuService gpuService,
        CancellationToken ct)
    {
        var result = await gpuService.CreateAsync(request, ct);
        return result.ToHttpResult(gpu => Results.Created($"/api/admin/gpus/{gpu.Slug}", gpu));
    }

    private static async Task<IResult> UpsertGpuAsync(
        string slug,
        UpsertGpuRequestDto request,
        AdminGpuService gpuService,
        CancellationToken ct)
    {
        var result = await gpuService.UpsertAsync(slug, request, ct);
        return result.ToHttpResult(outcome => outcome.Created
            ? Results.Created($"/api/admin/gpus/{outcome.Gpu.Slug}", outcome.Gpu)
            : Results.Ok(outcome.Gpu));
    }

    private static async Task<IResult> DeleteGpuAsync(
        string slug,
        AdminGpuService gpuService,
        CancellationToken ct)
    {
        var result = await gpuService.DeleteAsync(slug, ct);
        return result.ToHttpResult(_ => Results.NoContent());
    }
}
