using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261126070000_Workgroups")]
public sealed class Workgroups : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "_zl_workgroups" (
            "Id" uuid PRIMARY KEY,
            "Name" varchar(100) NOT NULL,
            "Description" varchar(300) NOT NULL,
            "PermissionsJson" text NOT NULL,
            "HiddenModulesJson" text NOT NULL,
            "SupportEnabled" boolean NOT NULL,
            "SupportTopicsJson" text
        );
        CREATE UNIQUE INDEX "IX__zl_workgroups_Name" ON "_zl_workgroups" ("Name");
        CREATE TABLE "_zl_workgroup_tables" (
            "WorkgroupId" uuid NOT NULL REFERENCES "_zl_workgroups" ("Id") ON DELETE CASCADE,
            "ManagedTableId" uuid NOT NULL REFERENCES "_lm_tables" ("Id") ON DELETE CASCADE,
            PRIMARY KEY ("WorkgroupId", "ManagedTableId")
        );
        CREATE INDEX "IX__zl_workgroup_tables_ManagedTableId" ON "_zl_workgroup_tables" ("ManagedTableId");
        ALTER TABLE "_lm_employees" ADD COLUMN "WorkgroupId" uuid REFERENCES "_zl_workgroups" ("Id") ON DELETE RESTRICT;
        ALTER TABLE "_zl_support_tickets" ADD COLUMN "WorkgroupId" uuid REFERENCES "_zl_workgroups" ("Id") ON DELETE RESTRICT;
        CREATE INDEX "IX__lm_employees_WorkgroupId" ON "_lm_employees" ("WorkgroupId");
        CREATE INDEX "IX__zl_support_tickets_WorkgroupId" ON "_zl_support_tickets" ("WorkgroupId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_zl_support_tickets" DROP COLUMN "WorkgroupId";
        ALTER TABLE "_lm_employees" DROP COLUMN "WorkgroupId";
        DROP TABLE "_zl_workgroup_tables";
        DROP TABLE "_zl_workgroups";
        """);
}
