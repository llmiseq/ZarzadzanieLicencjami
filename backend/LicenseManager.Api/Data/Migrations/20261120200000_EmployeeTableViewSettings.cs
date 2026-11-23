using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261120200000_EmployeeTableViewSettings")]
public sealed class EmployeeTableViewSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "_lm_employee_table_view_settings" (
            "EmployeeId" uuid NOT NULL,
            "ManagedTableId" uuid NOT NULL,
            "VisibleColumnsJson" text NOT NULL DEFAULT '[]',
            CONSTRAINT "PK__lm_employee_table_view_settings" PRIMARY KEY ("EmployeeId", "ManagedTableId"),
            CONSTRAINT "FK__lm_employee_table_view_settings__lm_employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "_lm_employees" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK__lm_employee_table_view_settings__lm_tables_ManagedTableId" FOREIGN KEY ("ManagedTableId") REFERENCES "_lm_tables" ("Id") ON DELETE CASCADE
        );
        CREATE INDEX "IX__lm_employee_table_view_settings_ManagedTableId" ON "_lm_employee_table_view_settings" ("ManagedTableId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE "_lm_employee_table_view_settings";
        """);
}
