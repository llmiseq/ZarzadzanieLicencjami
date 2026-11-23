using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261120180000_RecordAttachments")]
public sealed class RecordAttachments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "_lm_record_attachments" (
            "Id" uuid PRIMARY KEY,
            "ManagedTableId" uuid NOT NULL REFERENCES "_lm_tables"("Id") ON DELETE CASCADE,
            "RecordKey" varchar(500) NOT NULL,
            "FileName" varchar(255) NOT NULL,
            "ContentType" varchar(100) NOT NULL,
            "Length" bigint NOT NULL,
            "Content" bytea NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL,
            "UploadedBy" uuid NULL
        );
        CREATE INDEX ON "_lm_record_attachments" ("ManagedTableId", "RecordKey");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE IF EXISTS \"_lm_record_attachments\";");
}
