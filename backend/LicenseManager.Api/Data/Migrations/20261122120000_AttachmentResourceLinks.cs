using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261122120000_AttachmentResourceLinks")]
public sealed class AttachmentResourceLinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        "ALTER TABLE \"_lm_record_attachments\" ADD COLUMN \"ResourceUrl\" varchar(2048) NULL;");

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        "ALTER TABLE \"_lm_record_attachments\" DROP COLUMN IF EXISTS \"ResourceUrl\";");
}
