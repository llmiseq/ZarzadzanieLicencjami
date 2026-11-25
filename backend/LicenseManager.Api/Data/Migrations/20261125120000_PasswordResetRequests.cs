using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261125120000_PasswordResetRequests")]
public sealed class PasswordResetRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "_zl_password_reset_requests" (
            "Id" uuid PRIMARY KEY,
            "AccountId" uuid NOT NULL REFERENCES "_zl_accounts"("Id") ON DELETE CASCADE,
            "Login" varchar(80) NOT NULL,
            "CreatedAt" timestamptz NOT NULL,
            "ResolvedAt" timestamptz,
            "ResolvedBy" varchar(80)
        );
        CREATE INDEX "IX__zl_password_reset_requests_AccountId_CreatedAt"
            ON "_zl_password_reset_requests" ("AccountId", "CreatedAt");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE \"_zl_password_reset_requests\";");
}
