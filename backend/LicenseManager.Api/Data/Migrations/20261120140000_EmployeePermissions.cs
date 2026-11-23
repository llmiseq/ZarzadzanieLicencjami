using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261120140000_EmployeePermissions")]
public sealed partial class EmployeePermissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("ALTER TABLE \"_lm_employees\" ADD COLUMN \"PermissionsJson\" text NOT NULL DEFAULT '[\"records.edit\",\"records.archive\"]'");
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("ALTER TABLE \"_lm_employees\" DROP COLUMN \"PermissionsJson\"");
}
