using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext)), Migration("20261120090000_AddReports")]
public sealed class AddReports : Migration
{
    protected override void Up(MigrationBuilder b) => b.Sql("""
        CREATE TABLE "_lm_reports" (
            id uuid PRIMARY KEY, created timestamptz NOT NULL, title text NOT NULL,
            sources uuid[] NOT NULL, employee uuid, pdf bytea NOT NULL);
        CREATE INDEX ON "_lm_reports"(created DESC);
        """);
    protected override void Down(MigrationBuilder b) => b.Sql("DROP TABLE \"_lm_reports\"");
}
