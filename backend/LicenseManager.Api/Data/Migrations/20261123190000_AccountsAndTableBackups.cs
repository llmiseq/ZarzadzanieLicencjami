using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261123190000_AccountsAndTableBackups")]
public sealed class AccountsAndTableBackups : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE IF NOT EXISTS public."_zl_accounts" (
            "Id" uuid PRIMARY KEY, "EmployeeId" uuid UNIQUE, "Login" varchar(80) UNIQUE NOT NULL,
            "PasswordHash" text NOT NULL, "TemporaryUntil" timestamptz, "RecoveryHashes" text NOT NULL,
            "IssueRecoveryCodes" boolean NOT NULL, "SessionVersion" uuid NOT NULL,
            "Failures" integer NOT NULL, "LockedUntil" timestamptz
        );
        ALTER TABLE public."_zl_accounts" ADD COLUMN IF NOT EXISTS "OtpProtectedKey" text;
        ALTER TABLE public."_zl_accounts" ADD COLUMN IF NOT EXISTS "LastOtpStep" bigint NOT NULL DEFAULT -1;
        CREATE TABLE IF NOT EXISTS public."_lm_table_backup_settings" (
            "ManagedTableId" uuid PRIMARY KEY REFERENCES public."_lm_tables"("Id") ON DELETE CASCADE,
            "Enabled" boolean NOT NULL, "IntervalHours" integer NOT NULL CHECK ("IntervalHours" BETWEEN 1 AND 168),
            "RetentionCount" integer NOT NULL CHECK ("RetentionCount" BETWEEN 1 AND 30)
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE public."_lm_table_backup_settings";
        DROP TABLE public."_zl_accounts";
        """);
}
