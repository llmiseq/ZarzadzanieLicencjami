using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261120120000_GeneralReportSettings")]
public sealed class GeneralReportSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "_lm_application_settings" (
            "Id" integer PRIMARY KEY CHECK ("Id" = 1),
            "LocationName" varchar(100) NOT NULL,
            "TimeZoneId" varchar(100) NOT NULL,
            "ReportRetentionDays" integer,
            "AuditRetentionDays" integer
        );
        INSERT INTO "_lm_application_settings" ("Id", "LocationName", "TimeZoneId", "ReportRetentionDays", "AuditRetentionDays")
        VALUES (1, 'Warszawa', 'Europe/Warsaw', 365, 180);
        CREATE TABLE "_lm_document_retention" (
            "ManagedTableId" uuid PRIMARY KEY REFERENCES "_lm_tables"("Id") ON DELETE CASCADE,
            "RetentionDays" integer CHECK ("RetentionDays" IS NULL OR "RetentionDays" BETWEEN 1 AND 36500)
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE \"_lm_document_retention\"; DROP TABLE \"_lm_application_settings\"");
}
