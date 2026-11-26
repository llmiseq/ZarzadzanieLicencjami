using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261126080000_WorkgroupAccessTemplate")]
public sealed class WorkgroupAccessTemplate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("AccessTemplateJson", "_zl_workgroups", type: "text", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("AccessTemplateJson", "_zl_workgroups");
}
