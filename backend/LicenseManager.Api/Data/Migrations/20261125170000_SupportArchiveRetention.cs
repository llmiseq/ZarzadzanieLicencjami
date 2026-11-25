using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261125170000_SupportArchiveRetention")]
public sealed class SupportArchiveRetention : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("PasswordResetRequestsEnabled", "_lm_application_settings", type: "boolean", nullable: false, defaultValue: true);
        migrationBuilder.AddColumn<bool>("EmployeeArchiveEnabled", "_lm_application_settings", type: "boolean", nullable: false, defaultValue: true);
        migrationBuilder.AddColumn<int>(
            name: "SupportArchiveRetentionDays",
            table: "_lm_application_settings",
            type: "integer",
            nullable: false,
            defaultValue: 180);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ArchivedAt",
            table: "_zl_support_tickets",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.Sql("UPDATE \"_zl_support_tickets\" SET \"ArchivedAt\" = \"UpdatedAt\" WHERE \"Status\" = 'archived';");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PasswordResetRequestsEnabled", "_lm_application_settings");
        migrationBuilder.DropColumn("EmployeeArchiveEnabled", "_lm_application_settings");
        migrationBuilder.DropColumn(name: "SupportArchiveRetentionDays", table: "_lm_application_settings");
        migrationBuilder.DropColumn(name: "ArchivedAt", table: "_zl_support_tickets");
    }
}
