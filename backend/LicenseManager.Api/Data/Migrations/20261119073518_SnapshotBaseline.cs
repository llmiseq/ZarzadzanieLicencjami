using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

/// <summary>
/// Baseline marker for the EF model snapshot. The original schema is created by InitialSystemSchema;
/// this migration intentionally has no DDL and makes subsequent EF migrations diff from the full model.
/// </summary>
public partial class SnapshotBaseline : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) { }
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
