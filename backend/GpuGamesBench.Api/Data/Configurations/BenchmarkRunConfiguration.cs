using GpuGamesBench.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GpuGamesBench.Api.Data.Configurations;

public sealed class BenchmarkRunConfiguration : IEntityTypeConfiguration<BenchmarkRun>
{
    public void Configure(EntityTypeBuilder<BenchmarkRun> entity)
    {
        entity.ToTable("benchmark_runs");
        entity.HasKey(e => e.Id).HasName("pk_benchmark_runs");

        entity.Property(e => e.Id)
            .HasColumnName("id")
            .UseIdentityByDefaultColumn();

        entity.Property(e => e.GpuId)
            .HasColumnName("gpu_id")
            .IsRequired();

        entity.Property(e => e.GameId)
            .HasColumnName("game_id")
            .IsRequired();

        entity.Property(e => e.VideoId)
            .HasColumnName("video_id")
            .IsRequired();

        entity.Property(e => e.Resolution)
            .HasColumnName("resolution")
            .IsRequired();

        entity.Property(e => e.Preset)
            .HasColumnName("preset")
            .IsRequired();

        entity.Property(e => e.UpscalerTech)
            .HasColumnName("upscaler_tech")
            .IsRequired();

        entity.Property(e => e.UpscalerMode)
            .HasColumnName("upscaler_mode")
            .IsRequired();

        entity.Property(e => e.FrameGenMode)
            .HasColumnName("frame_gen_mode")
            .IsRequired();

        entity.Property(e => e.RtLevel)
            .HasColumnName("rt_level")
            .IsRequired();

        entity.Property(e => e.AvgFps)
            .HasColumnName("avg_fps")
            .IsRequired();

        entity.Property(e => e.Low1Pct)
            .HasColumnName("low_1pct");

        entity.Property(e => e.SourceType)
            .HasColumnName("source_type")
            .IsRequired();

        entity.Property(e => e.WarningFlag)
            .HasColumnName("warning_flag")
            .HasMaxLength(48);

        entity.Property(e => e.TimestampSec)
            .HasColumnName("timestamp_sec")
            .IsRequired();

        entity.HasOne(e => e.Gpu)
            .WithMany(g => g.BenchmarkRuns)
            .HasForeignKey(e => e.GpuId)
            .HasConstraintName("fk_benchmark_runs_gpus_gpu_id")
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.Game)
            .WithMany(g => g.BenchmarkRuns)
            .HasForeignKey(e => e.GameId)
            .HasConstraintName("fk_benchmark_runs_games_game_id")
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.Video)
            .WithMany(v => v.BenchmarkRuns)
            .HasForeignKey(e => e.VideoId)
            .HasConstraintName("fk_benchmark_runs_videos_video_id")
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasIndex(e => new
            {
                e.GpuId,
                e.GameId,
                e.Resolution,
                e.Preset,
                e.UpscalerMode,
                e.FrameGenMode,
                e.RtLevel
            })
            .HasDatabaseName("ix_benchmark_runs_lookup");

        entity.HasIndex(e => e.VideoId)
            .HasDatabaseName("ix_benchmark_runs_video_id");
    }
}
