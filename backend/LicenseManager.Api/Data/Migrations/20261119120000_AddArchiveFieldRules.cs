using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261119120000_AddArchiveFieldRules")]
public sealed class AddArchiveFieldRules : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "_lm_archive_field_rules" (
            "ManagedTableId" uuid NOT NULL REFERENCES "_lm_tables"("Id") ON DELETE CASCADE,
            "ColumnName" character varying(63) NOT NULL,
            "IsEditable" boolean NOT NULL,
            "IsAutomated" boolean NOT NULL,
            "DefaultValueJson" text,
            PRIMARY KEY ("ManagedTableId", "ColumnName"));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE IF EXISTS \"_lm_archive_field_rules\";");
}
