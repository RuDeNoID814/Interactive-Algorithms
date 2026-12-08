using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlgoLab.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddExperimentMetrics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CacheKey",
                table: "Experiments",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Metric",
                table: "Experiments",
                type: "TEXT",
                nullable: false,
                defaultValue: "time-ms");

            migrationBuilder.AddColumn<double>(
                name: "Mse",
                table: "Experiments",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            // Сохраняем старые записи и приводим только метаданные к общему формату.
            migrationBuilder.Sql("""
                UPDATE "Experiments"
                SET "Metric" = 'steps'
                WHERE "AlgorithmSlug" IN (
                    'pow-simple', 'pow-recursive', 'pow-fast',
                    'power-simple', 'power-recursive', 'power-fast');

                UPDATE "Experiments"
                SET "AlgorithmSlug" = 'pow-' || substr("AlgorithmSlug", 7)
                WHERE "AlgorithmSlug" IN ('power-simple', 'power-recursive', 'power-fast');

                UPDATE "Experiments"
                SET "Mse" = COALESCE((
                    SELECT AVG((p."TimeMs" - p."ApproximationTimeMs") *
                               (p."TimeMs" - p."ApproximationTimeMs"))
                    FROM "ExperimentPoints" p
                    WHERE p."ExperimentId" = "Experiments"."Id"
                      AND p."IsAverage" = 1 AND p."Is3D" = 0
                ), 0.0);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CacheKey",
                table: "Experiments");

            migrationBuilder.DropColumn(
                name: "Metric",
                table: "Experiments");

            migrationBuilder.DropColumn(
                name: "Mse",
                table: "Experiments");
        }
    }
}
