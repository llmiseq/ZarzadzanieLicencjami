using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261125160000_SupportTopicsAndAccountLimit")]
public sealed class SupportTopicsAndAccountLimit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_application_settings"
            ADD COLUMN "SupportMaxAccounts" integer,
            ADD COLUMN "SupportTopicsJson" text NOT NULL DEFAULT '[{"Name":"Problem","Enabled":true},{"Name":"Pytanie","Enabled":true},{"Name":"Dostęp do konta","Enabled":true}]';
        ALTER TABLE "_zl_support_tickets" ADD COLUMN "Topic" varchar(80), ADD COLUMN "StateReason" varchar(500);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_zl_support_tickets" DROP COLUMN "StateReason", DROP COLUMN "Topic";
        ALTER TABLE "_lm_application_settings" DROP COLUMN "SupportTopicsJson", DROP COLUMN "SupportMaxAccounts";
        """);
}
