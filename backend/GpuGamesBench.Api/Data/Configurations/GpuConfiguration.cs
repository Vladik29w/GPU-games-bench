using GpuGamesBench.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GpuGamesBench.Api.Data.Configurations;

public sealed class GpuConfiguration : IEntityTypeConfiguration<Gpu>
{
    public void Configure(EntityTypeBuilder<Gpu> entity)
    {
        entity.ToTable("gpus");
        entity.HasKey(e => e.Id).HasName("pk_gpus");

        entity.Property(e => e.Id)
            .HasColumnName("id")
            .UseIdentityByDefaultColumn();

        entity.Property(e => e.Slug)
            .HasColumnName("slug")
            .HasMaxLength(80)
            .IsRequired();

        entity.Property(e => e.Name)
            .HasColumnName("name")
            .HasMaxLength(120)
            .IsRequired();

        entity.Property(e => e.Vendor)
            .HasColumnName("vendor")
            .IsRequired();

        entity.Property(e => e.VramGb)
            .HasColumnName("vram_gb")
            .IsRequired();

        entity.Property(e => e.MemoryType)
            .HasColumnName("memory_type");

        entity.Property(e => e.BusWidthBit)
            .HasColumnName("bus_width_bit");

        entity.Property(e => e.BoostClockMhz)
            .HasColumnName("boost_clock_mhz");

        entity.Property(e => e.TdpW)
            .HasColumnName("tdp_w");

        entity.HasIndex(e => e.Slug)
            .IsUnique()
            .HasDatabaseName("ix_gpus_slug");

        entity.HasIndex(e => new { e.Name, e.VramGb, e.MemoryType })
            .IsUnique()
            .HasDatabaseName("ix_gpus_name_vram_gb_memory_type");
    }
}
