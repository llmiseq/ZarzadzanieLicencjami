using LicenseManager.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext)), Migration("20261123100000_NotificationLevels")]
public sealed class NotificationLevels : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<string>(
        name: "LevelsJson",
        table: "_lm_notification_rules",
        type: "text",
        nullable: false,
        defaultValue: "[]");

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(
        name: "LevelsJson",
        table: "_lm_notification_rules");
}
