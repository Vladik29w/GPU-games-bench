using GpuGamesBench.Api.Filters;
using GpuGamesBench.Api.Services;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Api.Endpoints;

public static class AdminVideoEndpoints
{
    public static IEndpointRouteBuilder MapAdminVideoEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin")
            .WithTags("Admin")
            .AddEndpointFilter<AdminAuthFilter>();

        admin.MapGet("/videos/exists", CheckVideoExistsAsync)
            .WithName("AdminVideoExists");

        admin.MapPost("/ingest", IngestVideoAsync)
            .WithName("AdminIngestVideo");

        admin.MapDelete("/videos/{youtubeId}", DeleteVideoAsync)
            .WithName("AdminDeleteVideo");

        return app;
    }

    private static async Task<IResult> CheckVideoExistsAsync(
        string? youtubeId,
        VideoIngestService ingestService,
        CancellationToken ct)
    {
        var result = await ingestService.ExistsAsync(youtubeId, ct);
        return result.ToHttpResult();
    }

    private static async Task<IResult> IngestVideoAsync(
        IngestRequestDto request,
        VideoIngestService ingestService,
        CancellationToken ct)
    {
        var result = await ingestService.IngestAsync(request, ct);
        return result.ToHttpResult(res => Results.Created($"/api/admin/videos/{res.YoutubeVideoId}", res));
    }

    private static async Task<IResult> DeleteVideoAsync(
        string youtubeId,
        VideoIngestService ingestService,
        CancellationToken ct)
    {
        var result = await ingestService.DeleteAsync(youtubeId, ct);
        return result.ToHttpResult(_ => Results.NoContent());
    }
}
