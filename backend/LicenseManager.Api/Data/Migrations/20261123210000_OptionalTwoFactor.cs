using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261123210000_OptionalTwoFactor")]
public sealed class OptionalTwoFactor : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_application_settings" ADD COLUMN IF NOT EXISTS "RequireOtp" boolean NOT NULL DEFAULT FALSE;
        ALTER TABLE "_zl_accounts" ADD COLUMN IF NOT EXISTS "PendingOtpKey" text;
        ALTER TABLE "_zl_accounts" ADD COLUMN IF NOT EXISTS "PendingOtpUntil" timestamptz;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_application_settings" DROP COLUMN "RequireOtp";
        ALTER TABLE "_zl_accounts" DROP COLUMN "PendingOtpKey", DROP COLUMN "PendingOtpUntil";
        """);
}
