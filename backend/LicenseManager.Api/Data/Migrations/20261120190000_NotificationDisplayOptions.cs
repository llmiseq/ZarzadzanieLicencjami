using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261120190000_NotificationDisplayOptions")]
public sealed class NotificationDisplayOptions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_notification_rules"
            ADD COLUMN "Icon" varchar(24) NOT NULL DEFAULT 'bell',
            ADD COLUMN "Priority" integer NOT NULL DEFAULT 3;
        ALTER TABLE "_lm_application_settings"
            ADD COLUMN "NotificationSortMode" varchar(20) NOT NULL DEFAULT 'algorithm';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_notification_rules"
            DROP COLUMN "Icon",
            DROP COLUMN "Priority";
        ALTER TABLE "_lm_application_settings"
            DROP COLUMN "NotificationSortMode";
        """);
}
