using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobTracker.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQueryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_job_applications_applied_on",
                table: "job_applications");

            migrationBuilder.DropIndex(
                name: "ix_job_applications_created_at_utc",
                table: "job_applications");

            migrationBuilder.DropIndex(
                name: "ix_job_applications_owner_id",
                table: "job_applications");

            migrationBuilder.DropIndex(
                name: "ix_job_applications_status",
                table: "job_applications");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_owner_id_applied_on",
                table: "job_applications",
                columns: new[] { "owner_id", "applied_on" });

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_owner_id_created_at_utc",
                table: "job_applications",
                columns: new[] { "owner_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_owner_id_status",
                table: "job_applications",
                columns: new[] { "owner_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_companies_normalized_name_trgm",
                table: "companies",
                column: "normalized_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            // Expression indexes, not part of the EF model. Each expression matches the SQL EF Core generates.
            // The "Recent" sort: ORDER BY COALESCE(updated_at_utc, created_at_utc), id within one owner.
            migrationBuilder.Sql(
                "CREATE INDEX ix_job_applications_owner_last_activity " +
                "ON job_applications (owner_id, COALESCE(updated_at_utc, created_at_utc), id);");
            // Search: upper(job_title) LIKE '%TERM%'.
            migrationBuilder.Sql(
                "CREATE INDEX ix_job_applications_job_title_trgm " +
                "ON job_applications USING gin (upper(job_title) gin_trgm_ops);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_job_applications_job_title_trgm;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_job_applications_owner_last_activity;");
            migrationBuilder.DropIndex(
                name: "ix_job_applications_owner_id_applied_on",
                table: "job_applications");

            migrationBuilder.DropIndex(
                name: "ix_job_applications_owner_id_created_at_utc",
                table: "job_applications");

            migrationBuilder.DropIndex(
                name: "ix_job_applications_owner_id_status",
                table: "job_applications");

            migrationBuilder.DropIndex(
                name: "ix_companies_normalized_name_trgm",
                table: "companies");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_applied_on",
                table: "job_applications",
                column: "applied_on");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_created_at_utc",
                table: "job_applications",
                column: "created_at_utc");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_owner_id",
                table: "job_applications",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_status",
                table: "job_applications",
                column: "status");
        }
    }
}
