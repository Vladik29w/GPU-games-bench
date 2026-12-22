using GpuGamesBench.Api.Data;

namespace GpuGamesBench.Api.Endpoints;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/health", CheckHealthAsync)
            .WithName("HealthCheck")
            .WithTags("Health");

        return app;
    }

    private static async Task<IResult> CheckHealthAsync(AppDbContext db, CancellationToken ct)
    {
        bool dbConnected;
        try
        {
            dbConnected = await db.Database.CanConnectAsync(ct);
        }
        catch
        {
            dbConnected = false;
        }

        var payload = new
        {
            status = dbConnected ? "ok" : "unhealthy",
            database = dbConnected ? "connected" : "disconnected",
            timestampUtc = DateTime.UtcNow
        };

        return dbConnected
            ? Results.Ok(payload)
            : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
