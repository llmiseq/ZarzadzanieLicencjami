using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261123200000_AccountSessions")]
public sealed class AccountSessions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_application_settings" ADD COLUMN IF NOT EXISTS "SessionIdleMinutes" integer NOT NULL DEFAULT 10
            CHECK ("SessionIdleMinutes" BETWEEN 1 AND 60);
        CREATE TABLE IF NOT EXISTS "_zl_account_sessions" (
            "Id" uuid PRIMARY KEY,
            "AccountId" uuid NOT NULL REFERENCES "_zl_accounts"("Id") ON DELETE CASCADE,
            "LastActiveAt" timestamptz NOT NULL,
            "IdleExpiresAt" timestamptz NOT NULL,
            "ExpiresAt" timestamptz NOT NULL
        );
        CREATE INDEX IF NOT EXISTS "_zl_account_sessions_expires" ON "_zl_account_sessions" ("ExpiresAt");
        CREATE INDEX IF NOT EXISTS "_zl_account_sessions_account" ON "_zl_account_sessions" ("AccountId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE "_zl_account_sessions";
        ALTER TABLE "_lm_application_settings" DROP COLUMN "SessionIdleMinutes";
        """);
}
