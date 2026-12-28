using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GpuGamesBench.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveDlaaUpscalerMode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE benchmark_runs
                SET upscaler_mode = 0,
                    upscaler_tech = 0
                WHERE upscaler_mode = 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Irreversible data migration: former DLAA rows cannot be distinguished from Native rows.
        }
    }
}
