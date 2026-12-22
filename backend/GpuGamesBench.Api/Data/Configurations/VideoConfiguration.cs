using GpuGamesBench.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GpuGamesBench.Api.Data.Configurations;

public sealed class VideoConfiguration : IEntityTypeConfiguration<Video>
{
    public void Configure(EntityTypeBuilder<Video> entity)
    {
        entity.ToTable("videos");
        entity.HasKey(e => e.Id).HasName("pk_videos");

        entity.Property(e => e.Id)
            .HasColumnName("id")
            .UseIdentityByDefaultColumn();

        entity.Property(e => e.YoutubeVideoId)
            .HasColumnName("youtube_video_id")
            .HasMaxLength(32)
            .IsRequired();

        entity.Property(e => e.ChannelName)
            .HasColumnName("channel_name")
            .HasMaxLength(120)
            .IsRequired();

        entity.Property(e => e.Title)
            .HasColumnName("title")
            .HasMaxLength(300)
            .IsRequired();

        entity.Property(e => e.TestCpu)
            .HasColumnName("test_cpu")
            .HasMaxLength(120);

        entity.Property(e => e.PublishedAt)
            .HasColumnName("published_at")
            .IsRequired();

        entity.Property(e => e.ParsedAt)
            .HasColumnName("parsed_at")
            .IsRequired();

        entity.HasIndex(e => e.YoutubeVideoId)
            .IsUnique()
            .HasDatabaseName("ix_videos_youtube_video_id");
    }
}
