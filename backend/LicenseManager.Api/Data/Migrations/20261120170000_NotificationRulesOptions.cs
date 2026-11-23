using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261120170000_NotificationRulesOptions")]
public sealed class NotificationRulesOptions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_notification_rules"
            ADD COLUMN "ConditionsJson" text NOT NULL DEFAULT '[]',
            ADD COLUMN "CriticalColor" varchar(7) NOT NULL DEFAULT '#dc3545',
            ADD COLUMN "WarningColor" varchar(7) NOT NULL DEFAULT '#e3a048';
        UPDATE "_lm_notification_rules"
        SET "ConditionsJson" = jsonb_build_array(jsonb_build_object(
            'ColumnName', "ConditionColumnName",
            'Operator', "ConditionOperator",
            'Value', "ConditionValue"))::text
        WHERE "ConditionOperator" <> 'none' AND "ConditionColumnName" IS NOT NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_notification_rules"
            DROP COLUMN "ConditionsJson",
            DROP COLUMN "CriticalColor",
            DROP COLUMN "WarningColor";
        """);
}
