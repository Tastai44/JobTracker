using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobTracker.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Introduces the companies table and replaces job_applications.company (free text) with a company_id foreign key.
    /// Existing company names are turned into company rows (one per case-insensitive name) before the text column is dropped.
    /// </summary>
    public partial class AddCompanies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "companies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    website = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    industry = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_companies", x => x.id);
                    table.CheckConstraint("ck_companies_normalized_name_matches_name", "normalized_name = upper(btrim(name))");
                });

            migrationBuilder.CreateIndex(
                name: "ix_companies_normalized_name",
                table: "companies",
                column: "normalized_name",
                unique: true);

            // Backfill: one company per distinct (case-insensitive) name already used by applications.
            migrationBuilder.Sql("""
                INSERT INTO companies (id, name, normalized_name, created_at_utc)
                SELECT gen_random_uuid(), min(btrim(company)), upper(btrim(company)), min(created_at_utc)
                FROM job_applications
                GROUP BY upper(btrim(company));
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "company_id",
                table: "job_applications",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE job_applications a
                SET company_id = c.id
                FROM companies c
                WHERE c.normalized_name = upper(btrim(a.company));
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "company_id",
                table: "job_applications",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropIndex(
                name: "ix_job_applications_company",
                table: "job_applications");

            migrationBuilder.DropColumn(
                name: "company",
                table: "job_applications");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_company_id",
                table: "job_applications",
                column: "company_id");

            migrationBuilder.AddForeignKey(
                name: "fk_job_applications_companies_company_id",
                table: "job_applications",
                column: "company_id",
                principalTable: "companies",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_job_applications_companies_company_id",
                table: "job_applications");

            migrationBuilder.DropIndex(
                name: "ix_job_applications_company_id",
                table: "job_applications");

            migrationBuilder.AddColumn<string>(
                name: "company",
                table: "job_applications",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            // Restore the company name text from the referenced company.
            migrationBuilder.Sql("""
                UPDATE job_applications a
                SET company = c.name
                FROM companies c
                WHERE c.id = a.company_id;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "company",
                table: "job_applications",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "company_id",
                table: "job_applications");

            migrationBuilder.DropTable(
                name: "companies");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_company",
                table: "job_applications",
                column: "company");
        }
    }
}
