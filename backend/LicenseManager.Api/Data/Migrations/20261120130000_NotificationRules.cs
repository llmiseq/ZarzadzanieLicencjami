using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261120130000_NotificationRules")]
public sealed class NotificationRules : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "_lm_notification_rules" (
            "Id" uuid PRIMARY KEY,
            "ManagedTableId" uuid NOT NULL REFERENCES "_lm_tables"("Id") ON DELETE CASCADE,
            "DateColumnName" varchar(63) NOT NULL,
            "Label" varchar(100) NOT NULL,
            "ConditionColumnName" varchar(63),
            "ConditionOperator" varchar(20) NOT NULL,
            "ConditionValue" varchar(200),
            "CriticalDays" integer NOT NULL CHECK ("CriticalDays" BETWEEN 0 AND 3650),
            "WarningDays" integer NOT NULL CHECK ("WarningDays" BETWEEN 1 AND 3650),
            "Enabled" boolean NOT NULL,
            CONSTRAINT "CK_notification_thresholds" CHECK ("CriticalDays" < "WarningDays")
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE \"_lm_notification_rules\"");
}
