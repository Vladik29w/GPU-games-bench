using GpuGamesBench.Api.Models;
using GpuGamesBench.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GpuGamesBench.Api.Data;

public static class DatabaseSeeder
{
    public static async Task SeedAsync(
        IServiceProvider services,
        ILogger logger,
        CancellationToken ct = default)
    {
        try
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await db.Database.MigrateAsync(ct);

            var seededGpusCount = await SeedGpusAsync(db, ct);
            if (seededGpusCount > 0)
            {
                logger.LogInformation("Seeded {Count} desktop GPUs.", seededGpusCount);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "Database migration/seeding skipped because PostgreSQL is unavailable or failed to initialize.");
        }
    }

    private static async Task<int> SeedGpusAsync(AppDbContext db, CancellationToken ct)
    {
        var existingSlugs = (await db.Gpus
            .AsNoTracking()
            .Select(g => g.Slug)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var toAdd = GetCatalogGpus()
            .Where(g => !existingSlugs.Contains(g.Slug))
            .ToList();

        if (toAdd.Count == 0)
        {
            return 0;
        }

        db.Gpus.AddRange(toAdd);
        await db.SaveChangesAsync(ct);
        return toAdd.Count;
    }

    private static IReadOnlyList<Gpu> GetCatalogGpus() =>
    [
        // NVIDIA RTX 50 Series
        new() { Slug = "rtx-5060-8gb", Name = "GeForce RTX 5060", Vendor = GpuVendor.Nvidia, VramGb = 8, MemoryType = MemoryType.Gddr7, BusWidthBit = 128, BoostClockMhz = 2497, TdpW = 145 },
        new() { Slug = "rtx-5070-12gb", Name = "GeForce RTX 5070", Vendor = GpuVendor.Nvidia, VramGb = 12, MemoryType = MemoryType.Gddr7, BusWidthBit = 192, BoostClockMhz = 2512, TdpW = 250 },
        new() { Slug = "rtx-5070-ti-16gb", Name = "GeForce RTX 5070 Ti", Vendor = GpuVendor.Nvidia, VramGb = 16, MemoryType = MemoryType.Gddr7, BusWidthBit = 256, BoostClockMhz = 2452, TdpW = 300 },
        new() { Slug = "rtx-5080-16gb", Name = "GeForce RTX 5080", Vendor = GpuVendor.Nvidia, VramGb = 16, MemoryType = MemoryType.Gddr7, BusWidthBit = 256, BoostClockMhz = 2617, TdpW = 360 },
        new() { Slug = "rtx-5090-32gb", Name = "GeForce RTX 5090", Vendor = GpuVendor.Nvidia, VramGb = 32, MemoryType = MemoryType.Gddr7, BusWidthBit = 512, BoostClockMhz = 2407, TdpW = 575 },

        // NVIDIA RTX 40 Series
        new() { Slug = "rtx-4060-8gb", Name = "GeForce RTX 4060", Vendor = GpuVendor.Nvidia, VramGb = 8, MemoryType = MemoryType.Gddr6, BusWidthBit = 128, BoostClockMhz = 2460, TdpW = 115 },
        new() { Slug = "rtx-4060-ti-8gb", Name = "GeForce RTX 4060 Ti 8GB", Vendor = GpuVendor.Nvidia, VramGb = 8, MemoryType = MemoryType.Gddr6, BusWidthBit = 128, BoostClockMhz = 2535, TdpW = 160 },
        new() { Slug = "rtx-4060-ti-16gb", Name = "GeForce RTX 4060 Ti 16GB", Vendor = GpuVendor.Nvidia, VramGb = 16, MemoryType = MemoryType.Gddr6, BusWidthBit = 128, BoostClockMhz = 2535, TdpW = 165 },
        new() { Slug = "rtx-4070-12gb", Name = "GeForce RTX 4070", Vendor = GpuVendor.Nvidia, VramGb = 12, MemoryType = MemoryType.Gddr6X, BusWidthBit = 192, BoostClockMhz = 2475, TdpW = 200 },
        new() { Slug = "rtx-4070-super-12gb", Name = "GeForce RTX 4070 SUPER", Vendor = GpuVendor.Nvidia, VramGb = 12, MemoryType = MemoryType.Gddr6X, BusWidthBit = 192, BoostClockMhz = 2475, TdpW = 220 },
        new() { Slug = "rtx-4070-ti-super-16gb", Name = "GeForce RTX 4070 Ti SUPER", Vendor = GpuVendor.Nvidia, VramGb = 16, MemoryType = MemoryType.Gddr6X, BusWidthBit = 256, BoostClockMhz = 2610, TdpW = 285 },
        new() { Slug = "rtx-4080-super-16gb", Name = "GeForce RTX 4080 SUPER", Vendor = GpuVendor.Nvidia, VramGb = 16, MemoryType = MemoryType.Gddr6X, BusWidthBit = 256, BoostClockMhz = 2550, TdpW = 320 },
        new() { Slug = "rtx-4090-24gb", Name = "GeForce RTX 4090", Vendor = GpuVendor.Nvidia, VramGb = 24, MemoryType = MemoryType.Gddr6X, BusWidthBit = 384, BoostClockMhz = 2520, TdpW = 450 },

        // NVIDIA RTX 30 Series
        new() { Slug = "rtx-3060-12gb", Name = "GeForce RTX 3060 12GB", Vendor = GpuVendor.Nvidia, VramGb = 12, MemoryType = MemoryType.Gddr6, BusWidthBit = 192, BoostClockMhz = 1777, TdpW = 170 },
        new() { Slug = "rtx-3060-ti-8gb-gddr6", Name = "GeForce RTX 3060 Ti GDDR6", Vendor = GpuVendor.Nvidia, VramGb = 8, MemoryType = MemoryType.Gddr6, BusWidthBit = 256, BoostClockMhz = 1665, TdpW = 200 },
        new() { Slug = "rtx-3060-ti-8gb-gddr6x", Name = "GeForce RTX 3060 Ti GDDR6X", Vendor = GpuVendor.Nvidia, VramGb = 8, MemoryType = MemoryType.Gddr6X, BusWidthBit = 256, BoostClockMhz = 1665, TdpW = 225 },
        new() { Slug = "rtx-3070-8gb", Name = "GeForce RTX 3070", Vendor = GpuVendor.Nvidia, VramGb = 8, MemoryType = MemoryType.Gddr6, BusWidthBit = 256, BoostClockMhz = 1725, TdpW = 220 },
        new() { Slug = "rtx-3080-10gb", Name = "GeForce RTX 3080 10GB", Vendor = GpuVendor.Nvidia, VramGb = 10, MemoryType = MemoryType.Gddr6X, BusWidthBit = 320, BoostClockMhz = 1710, TdpW = 320 },

        // AMD Radeon RX 6000 / 7000 / 9000 Series
        new() { Slug = "rx-6600-8gb", Name = "Radeon RX 6600", Vendor = GpuVendor.Amd, VramGb = 8, MemoryType = MemoryType.Gddr6, BusWidthBit = 128, BoostClockMhz = 2491, TdpW = 132 },
        new() { Slug = "rx-6700-xt-12gb", Name = "Radeon RX 6700 XT", Vendor = GpuVendor.Amd, VramGb = 12, MemoryType = MemoryType.Gddr6, BusWidthBit = 192, BoostClockMhz = 2581, TdpW = 230 },
        new() { Slug = "rx-7600-8gb", Name = "Radeon RX 7600", Vendor = GpuVendor.Amd, VramGb = 8, MemoryType = MemoryType.Gddr6, BusWidthBit = 128, BoostClockMhz = 2655, TdpW = 165 },
        new() { Slug = "rx-7700-xt-12gb", Name = "Radeon RX 7700 XT", Vendor = GpuVendor.Amd, VramGb = 12, MemoryType = MemoryType.Gddr6, BusWidthBit = 192, BoostClockMhz = 2544, TdpW = 245 },
        new() { Slug = "rx-7800-xt-16gb", Name = "Radeon RX 7800 XT", Vendor = GpuVendor.Amd, VramGb = 16, MemoryType = MemoryType.Gddr6, BusWidthBit = 256, BoostClockMhz = 2430, TdpW = 263 },
        new() { Slug = "rx-7900-gre-16gb", Name = "Radeon RX 7900 GRE", Vendor = GpuVendor.Amd, VramGb = 16, MemoryType = MemoryType.Gddr6, BusWidthBit = 256, BoostClockMhz = 2245, TdpW = 260 },
        new() { Slug = "rx-7900-xt-20gb", Name = "Radeon RX 7900 XT", Vendor = GpuVendor.Amd, VramGb = 20, MemoryType = MemoryType.Gddr6, BusWidthBit = 320, BoostClockMhz = 2400, TdpW = 315 },
        new() { Slug = "rx-7900-xtx-24gb", Name = "Radeon RX 7900 XTX", Vendor = GpuVendor.Amd, VramGb = 24, MemoryType = MemoryType.Gddr6, BusWidthBit = 384, BoostClockMhz = 2500, TdpW = 355 },
        new() { Slug = "rx-9070-16gb", Name = "Radeon RX 9070", Vendor = GpuVendor.Amd, VramGb = 16, MemoryType = MemoryType.Gddr6, BusWidthBit = 256, BoostClockMhz = 2520, TdpW = 220 },
        new() { Slug = "rx-9070-xt-16gb", Name = "Radeon RX 9070 XT", Vendor = GpuVendor.Amd, VramGb = 16, MemoryType = MemoryType.Gddr6, BusWidthBit = 256, BoostClockMhz = 2970, TdpW = 304 },

        // Intel Arc B-Series
        new() { Slug = "arc-b570-10gb", Name = "Arc B570", Vendor = GpuVendor.Intel, VramGb = 10, MemoryType = MemoryType.Gddr6, BusWidthBit = 160, BoostClockMhz = 2500, TdpW = 150 },
        new() { Slug = "arc-b580-12gb", Name = "Arc B580", Vendor = GpuVendor.Intel, VramGb = 12, MemoryType = MemoryType.Gddr6, BusWidthBit = 192, BoostClockMhz = 2670, TdpW = 190 }
    ];
}
