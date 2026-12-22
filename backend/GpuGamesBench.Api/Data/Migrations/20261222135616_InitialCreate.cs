using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GpuGamesBench.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "games",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    release_year = table.Column<short>(type: "smallint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_games", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "gpus",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    vendor = table.Column<byte>(type: "smallint", nullable: false),
                    vram_gb = table.Column<short>(type: "smallint", nullable: false),
                    memory_type = table.Column<byte>(type: "smallint", nullable: true),
                    bus_width_bit = table.Column<short>(type: "smallint", nullable: true),
                    boost_clock_mhz = table.Column<short>(type: "smallint", nullable: true),
                    tdp_w = table.Column<short>(type: "smallint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gpus", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "videos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    youtube_video_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    channel_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    test_cpu = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    published_at = table.Column<DateOnly>(type: "date", nullable: false),
                    parsed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_videos", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "benchmark_runs",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    gpu_id = table.Column<short>(type: "smallint", nullable: false),
                    game_id = table.Column<short>(type: "smallint", nullable: false),
                    video_id = table.Column<int>(type: "integer", nullable: false),
                    resolution = table.Column<byte>(type: "smallint", nullable: false),
                    preset = table.Column<byte>(type: "smallint", nullable: false),
                    upscaler_tech = table.Column<byte>(type: "smallint", nullable: false),
                    upscaler_mode = table.Column<byte>(type: "smallint", nullable: false),
                    frame_gen_mode = table.Column<byte>(type: "smallint", nullable: false),
                    rt_level = table.Column<byte>(type: "smallint", nullable: false),
                    avg_fps = table.Column<short>(type: "smallint", nullable: false),
                    low_1pct = table.Column<short>(type: "smallint", nullable: true),
                    source_type = table.Column<byte>(type: "smallint", nullable: false),
                    warning_flag = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    timestamp_sec = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_benchmark_runs", x => x.id);
                    table.ForeignKey(
                        name: "fk_benchmark_runs_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_benchmark_runs_gpus_gpu_id",
                        column: x => x.gpu_id,
                        principalTable: "gpus",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_benchmark_runs_videos_video_id",
                        column: x => x.video_id,
                        principalTable: "videos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_benchmark_runs_game_id",
                table: "benchmark_runs",
                column: "game_id");

            migrationBuilder.CreateIndex(
                name: "ix_benchmark_runs_lookup",
                table: "benchmark_runs",
                columns: new[] { "gpu_id", "game_id", "resolution", "preset", "upscaler_mode", "frame_gen_mode", "rt_level" });

            migrationBuilder.CreateIndex(
                name: "ix_benchmark_runs_video_id",
                table: "benchmark_runs",
                column: "video_id");

            migrationBuilder.CreateIndex(
                name: "ix_games_slug",
                table: "games",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gpus_name_vram_gb_memory_type",
                table: "gpus",
                columns: new[] { "name", "vram_gb", "memory_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gpus_slug",
                table: "gpus",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_videos_youtube_video_id",
                table: "videos",
                column: "youtube_video_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "benchmark_runs");

            migrationBuilder.DropTable(
                name: "games");

            migrationBuilder.DropTable(
                name: "gpus");

            migrationBuilder.DropTable(
                name: "videos");
        }
    }
}
