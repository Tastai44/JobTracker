using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobTracker.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "job_applications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    job_title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    job_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    work_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    employment_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    salary_min = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    salary_max = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    salary_currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: true),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    applied_on = table.Column<DateOnly>(type: "date", nullable: true),
                    closed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_applications", x => x.id);
                    table.CheckConstraint("ck_job_applications_closed_at_matches_status", "(status IN ('Accepted','Declined','Rejected','Withdrawn')) = (closed_at_utc IS NOT NULL)");
                    table.CheckConstraint("ck_job_applications_employment_type", "employment_type IN ('Unspecified', 'FullTime', 'PartTime', 'Contract', 'Casual', 'Internship', 'Graduate')");
                    table.CheckConstraint("ck_job_applications_salary_currency_iso", "salary_currency IS NULL OR salary_currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_job_applications_salary_max_non_negative", "salary_max IS NULL OR salary_max >= 0");
                    table.CheckConstraint("ck_job_applications_salary_min_lte_max", "salary_min IS NULL OR salary_max IS NULL OR salary_min <= salary_max");
                    table.CheckConstraint("ck_job_applications_salary_min_non_negative", "salary_min IS NULL OR salary_min >= 0");
                    table.CheckConstraint("ck_job_applications_status", "status IN ('Wishlist', 'Applied', 'Interviewing', 'Offer', 'Accepted', 'Declined', 'Rejected', 'Withdrawn')");
                    table.CheckConstraint("ck_job_applications_work_mode", "work_mode IN ('Unspecified', 'OnSite', 'Hybrid', 'Remote')");
                });

            migrationBuilder.CreateTable(
                name: "interviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    scheduled_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    location = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interviews", x => x.id);
                    table.CheckConstraint("ck_interviews_outcome", "outcome IN ('Pending', 'Passed', 'Failed', 'Cancelled')");
                    table.CheckConstraint("ck_interviews_type", "type IN ('PhoneScreen', 'Video', 'OnSite', 'Technical', 'Behavioural', 'Panel', 'Final')");
                    table.ForeignKey(
                        name: "fk_interviews_job_applications_job_application_id",
                        column: x => x.job_application_id,
                        principalTable: "job_applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "status_changes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    to_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    changed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_status_changes", x => x.id);
                    table.CheckConstraint("ck_status_changes_from_differs_from_to", "from_status IS NULL OR from_status <> to_status");
                    table.CheckConstraint("ck_status_changes_from_status", "from_status IS NULL OR from_status IN ('Wishlist', 'Applied', 'Interviewing', 'Offer', 'Accepted', 'Declined', 'Rejected', 'Withdrawn')");
                    table.CheckConstraint("ck_status_changes_to_status", "to_status IN ('Wishlist', 'Applied', 'Interviewing', 'Offer', 'Accepted', 'Declined', 'Rejected', 'Withdrawn')");
                    table.ForeignKey(
                        name: "fk_status_changes_job_applications_job_application_id",
                        column: x => x.job_application_id,
                        principalTable: "job_applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_interviews_job_application_id_scheduled_at_utc",
                table: "interviews",
                columns: new[] { "job_application_id", "scheduled_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_interviews_pending_scheduled_at_utc",
                table: "interviews",
                column: "scheduled_at_utc",
                filter: "outcome = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_applied_on",
                table: "job_applications",
                column: "applied_on");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_company",
                table: "job_applications",
                column: "company");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_created_at_utc",
                table: "job_applications",
                column: "created_at_utc");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_status",
                table: "job_applications",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_status_changes_job_application_id_changed_at_utc",
                table: "status_changes",
                columns: new[] { "job_application_id", "changed_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "interviews");

            migrationBuilder.DropTable(
                name: "status_changes");

            migrationBuilder.DropTable(
                name: "job_applications");
        }
    }
}
