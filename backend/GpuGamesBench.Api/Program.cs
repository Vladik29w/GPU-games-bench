using GpuGamesBench.Api.Common;
using GpuGamesBench.Api.Data;
using GpuGamesBench.Api.Endpoints;
using GpuGamesBench.Api.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<CompareService>();
builder.Services.AddScoped<VideoIngestService>();
builder.Services.AddScoped<AdminGpuService>();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

const string FrontendCorsPolicy = "Frontend";

var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
if (builder.Environment.IsDevelopment() && (corsOrigins is null || corsOrigins.Length == 0))
{
    corsOrigins = ["http://localhost:4200", "https://localhost:4200", "http://localhost:4000"];
}

if (corsOrigins is { Length: > 0 })
{
    builder.Services.AddCors(options =>
    {
        options.AddPolicy(FrontendCorsPolicy, policy =>
        {
            policy.WithOrigins(corsOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        });
    });
}

builder.Services.AddOutputCache(options =>
{
    options.AddPolicy(CacheTags.Gpus, policy =>
        policy.Tag(CacheTags.Gpus)
            .Expire(TimeSpan.FromMinutes(10)));

    options.AddPolicy(CacheTags.Games, policy =>
        policy.Tag(CacheTags.Games)
            .Expire(TimeSpan.FromMinutes(10)));

    options.AddPolicy(CacheTags.Compare, policy =>
        policy.Tag(CacheTags.Compare)
            .Expire(TimeSpan.FromMinutes(5))
            .SetVaryByQuery("gpus", "res", "preset", "upscalerMode", "rt", "fg", "game"));
});

var app = builder.Build();

await DatabaseMigrator.MigrateAsync(
    app.Services,
    app.Logger,
    tolerateConnectionErrors: app.Environment.IsDevelopment());

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHttpsRedirection();
}

if (corsOrigins is { Length: > 0 })
{
    app.UseCors(FrontendCorsPolicy);
}
app.UseOutputCache();

app.MapHealthEndpoints();
app.MapCatalogEndpoints();
app.MapCompareEndpoints();
app.MapAdminVideoEndpoints();
app.MapAdminGpuEndpoints();

app.Run();
