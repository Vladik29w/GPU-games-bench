using GpuGamesBench.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GpuGamesBench.Api.Data.Configurations;

public sealed class GameConfiguration : IEntityTypeConfiguration<Game>
{
    public void Configure(EntityTypeBuilder<Game> entity)
    {
        entity.ToTable("games");
        entity.HasKey(e => e.Id).HasName("pk_games");

        entity.Property(e => e.Id)
            .HasColumnName("id")
            .UseIdentityByDefaultColumn();

        entity.Property(e => e.Slug)
            .HasColumnName("slug")
            .HasMaxLength(120)
            .IsRequired();

        entity.Property(e => e.Title)
            .HasColumnName("title")
            .HasMaxLength(160)
            .IsRequired();

        entity.Property(e => e.ReleaseYear)
            .HasColumnName("release_year");

        entity.HasIndex(e => e.Slug)
            .IsUnique()
            .HasDatabaseName("ix_games_slug");
    }
}
