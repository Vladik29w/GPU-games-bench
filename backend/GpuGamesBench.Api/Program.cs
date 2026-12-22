using GpuGamesBench.Api.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendDev", policy =>
    {
        policy.WithOrigins("http://localhost:4200", "https://localhost:4200", "http://localhost:4000")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseCors("FrontendDev");

app.MapGet("/api/health", async (AppDbContext db, CancellationToken ct) =>
{
    var dbConnected = await db.Database.CanConnectAsync(ct);
    return Results.Ok(new
    {
        status = "ok",
        database = dbConnected ? "connected" : "disconnected",
        timestampUtc = DateTime.UtcNow
    });
})
.WithName("HealthCheck");

app.Run();
