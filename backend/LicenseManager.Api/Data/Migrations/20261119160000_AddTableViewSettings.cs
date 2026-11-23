using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261119160000_AddTableViewSettings")]
public sealed class AddTableViewSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_archive_field_rules" ADD COLUMN "IsNewEditable" boolean NOT NULL DEFAULT FALSE;
        CREATE TABLE "_lm_table_view_settings" (
            "ManagedTableId" uuid PRIMARY KEY REFERENCES "_lm_tables"("Id") ON DELETE CASCADE,
            "ActiveColumnName" varchar(63),
            "ActiveOnlyByDefault" boolean NOT NULL DEFAULT FALSE,
            "VisibleColumnsJson" text NOT NULL DEFAULT '[]',
            "HistoryRelationsJson" text NOT NULL DEFAULT '[]'
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE "_lm_table_view_settings";
        ALTER TABLE "_lm_archive_field_rules" DROP COLUMN "IsNewEditable";
        """);
}
