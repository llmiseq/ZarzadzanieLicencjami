using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261125150000_UserArchiveAndResetDecisions")]
public sealed class UserArchiveAndResetDecisions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_employees"
            ADD COLUMN "IsArchived" boolean NOT NULL DEFAULT false,
            ADD COLUMN "ArchivedAt" timestamptz,
            ADD COLUMN "ArchivedBy" varchar(80);

        ALTER TABLE "_zl_password_reset_requests"
            ADD COLUMN "Outcome" varchar(20),
            ADD COLUMN "ResolutionReason" varchar(1000);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_zl_password_reset_requests"
            DROP COLUMN "ResolutionReason", DROP COLUMN "Outcome";
        ALTER TABLE "_lm_employees"
            DROP COLUMN "ArchivedBy", DROP COLUMN "ArchivedAt", DROP COLUMN "IsArchived";
        """);
}
