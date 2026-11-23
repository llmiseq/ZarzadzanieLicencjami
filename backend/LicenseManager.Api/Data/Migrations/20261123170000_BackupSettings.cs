using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261123170000_BackupSettings")]
public sealed class BackupSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("ALTER TABLE \"_lm_application_settings\" ADD COLUMN \"AutomaticBackupsEnabled\" boolean NOT NULL DEFAULT TRUE; ALTER TABLE \"_lm_application_settings\" ADD COLUMN \"BackupIntervalHours\" integer NOT NULL DEFAULT 24 CHECK (\"BackupIntervalHours\" BETWEEN 1 AND 168); ALTER TABLE \"_lm_application_settings\" ADD COLUMN \"BackupRetentionCount\" integer NOT NULL DEFAULT 7 CHECK (\"BackupRetentionCount\" BETWEEN 1 AND 100);");
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("ALTER TABLE \"_lm_application_settings\" DROP COLUMN \"BackupRetentionCount\"; ALTER TABLE \"_lm_application_settings\" DROP COLUMN \"BackupIntervalHours\"; ALTER TABLE \"_lm_application_settings\" DROP COLUMN \"AutomaticBackupsEnabled\";");
}
