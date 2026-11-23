using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261120160000_EmployeeColumnAccess")]
public sealed partial class EmployeeColumnAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("ALTER TABLE \"_lm_table_grants\" ADD COLUMN \"ColumnsJson\" text NULL");

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("ALTER TABLE \"_lm_table_grants\" DROP COLUMN \"ColumnsJson\"");
}
