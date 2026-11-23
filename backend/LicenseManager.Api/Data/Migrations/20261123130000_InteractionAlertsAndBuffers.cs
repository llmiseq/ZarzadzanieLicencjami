using LicenseManager.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LicenseManager.Api.Data.Migrations;

[DbContext(typeof(AppDbContext)), Migration("20261123130000_InteractionAlertsAndBuffers")]
public sealed class InteractionAlertsAndBuffers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "DataBufferDays", table: "_lm_application_settings", type: "integer", nullable: false, defaultValue: 3);
        migrationBuilder.AddColumn<int>(name: "ModificationBufferDays", table: "_lm_application_settings", type: "integer", nullable: false, defaultValue: 3);
        migrationBuilder.CreateTable(name: "_lm_interaction_notification_rules", columns: table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            Category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
            Operation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
            Label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
            MinimumOccurrences = table.Column<int>(type: "integer", nullable: false),
            MinimumRecords = table.Column<int>(type: "integer", nullable: false),
            WindowMinutes = table.Column<int>(type: "integer", nullable: false),
            Color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
            Icon = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
            Enabled = table.Column<bool>(type: "boolean", nullable: false)
        }, constraints: table => table.PrimaryKey("PK__lm_interaction_notification_rules", x => x.Id));
        migrationBuilder.CreateTable(name: "_lm_record_change_snapshots", columns: table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            ManagedTableId = table.Column<Guid>(type: "uuid", nullable: false),
            TableName = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
            RecordKey = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
            Operation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
            ValuesJson = table.Column<string>(type: "text", nullable: false),
            Actor = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
        }, constraints: table => { table.PrimaryKey("PK__lm_record_change_snapshots", x => x.Id); table.ForeignKey("FK__lm_record_change_snapshots__lm_tables_ManagedTableId", x => x.ManagedTableId, "_lm_tables", new[] { "Id" }, onDelete: ReferentialAction.Cascade); });
        migrationBuilder.CreateIndex(name: "IX__lm_record_change_snapshots_ManagedTableId_RecordKey_CreatedAt", table: "_lm_record_change_snapshots", columns: new[] { "ManagedTableId", "RecordKey", "CreatedAt" });
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "_lm_interaction_notification_rules");
        migrationBuilder.DropTable(name: "_lm_record_change_snapshots");
        migrationBuilder.DropColumn(name: "DataBufferDays", table: "_lm_application_settings");
        migrationBuilder.DropColumn(name: "ModificationBufferDays", table: "_lm_application_settings");
    }
}
