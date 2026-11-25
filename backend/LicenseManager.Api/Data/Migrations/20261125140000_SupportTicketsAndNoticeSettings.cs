using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261125140000_SupportTicketsAndNoticeSettings")]
public sealed class SupportTicketsAndNoticeSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "_lm_application_settings"
            ADD COLUMN "PasswordResetNoticeColor" varchar(7) NOT NULL DEFAULT '#d83b4b',
            ADD COLUMN "SupportEnabled" boolean NOT NULL DEFAULT true;

        CREATE TABLE "_zl_support_tickets" (
            "Id" uuid PRIMARY KEY,
            "CreatedByAccountId" uuid NOT NULL REFERENCES "_zl_accounts"("Id") ON DELETE CASCADE,
            "Subject" varchar(160) NOT NULL,
            "Status" varchar(20) NOT NULL DEFAULT 'open',
            "IsFlagged" boolean NOT NULL DEFAULT false,
            "CreatedAt" timestamptz NOT NULL,
            "UpdatedAt" timestamptz NOT NULL
        );
        CREATE INDEX "IX__zl_support_tickets_CreatedByAccountId_UpdatedAt"
            ON "_zl_support_tickets" ("CreatedByAccountId", "UpdatedAt");

        CREATE TABLE "_zl_support_messages" (
            "Id" uuid PRIMARY KEY,
            "TicketId" uuid NOT NULL REFERENCES "_zl_support_tickets"("Id") ON DELETE CASCADE,
            "AuthorAccountId" uuid NOT NULL REFERENCES "_zl_accounts"("Id") ON DELETE CASCADE,
            "Body" varchar(10000) NOT NULL,
            "CreatedAt" timestamptz NOT NULL
        );
        CREATE INDEX "IX__zl_support_messages_TicketId_CreatedAt"
            ON "_zl_support_messages" ("TicketId", "CreatedAt");
        CREATE INDEX "IX__zl_support_messages_AuthorAccountId"
            ON "_zl_support_messages" ("AuthorAccountId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE "_zl_support_messages";
        DROP TABLE "_zl_support_tickets";
        ALTER TABLE "_lm_application_settings" DROP COLUMN "PasswordResetNoticeColor", DROP COLUMN "SupportEnabled";
        """);
}
