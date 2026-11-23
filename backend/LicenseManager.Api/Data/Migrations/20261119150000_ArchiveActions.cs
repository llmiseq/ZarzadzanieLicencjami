using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261119150000_ArchiveActions")]
public sealed class ArchiveActions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_archive_field_rules"
        ADD COLUMN "SourceColumnId" uuid,
        ADD COLUMN "NewRecordActionJson" text;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_archive_field_rules"
        DROP COLUMN "SourceColumnId", DROP COLUMN "NewRecordActionJson";
        """);
}
