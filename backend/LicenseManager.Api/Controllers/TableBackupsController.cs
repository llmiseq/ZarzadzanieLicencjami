using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Controllers;

// Zarządza kopiami pojedynczych fizycznych tabel i ich harmonogramami.
[ApiController, Authorize(Roles = "Admin"), Route("api/tables/{id:guid}")]
public sealed class TableBackupsController(AppDbContext db, DynamicTableService tables, BackupArchiveService backups, AuditService audit) : ControllerBase
{
    public sealed record CopyInput(string Name, bool IncludeRows);
    public sealed record ScheduleInput(bool Enabled, int IntervalHours, int RetentionCount);

    [HttpPost("copy")]
    public async Task<IActionResult> Copy(Guid id, CopyInput input, CancellationToken ct)
    {
        var copy = await tables.CopyAsync(id, input.Name.Trim(), input.IncludeRows, ct);
        await audit.WriteAsync("TABLE_COPY", copy.Name, new { sourceTableId = id, newTableId = copy.Id, input.IncludeRows }, ct);
        return Ok(copy);
    }

    [HttpGet("backups/settings")]
    public async Task<IActionResult> Settings(Guid id, CancellationToken ct)
    {
        await tables.GetTable(id, ct);
        return Ok(await db.TableBackupSettings.FindAsync([id], ct) ?? new TableBackupSetting { ManagedTableId = id });
    }

    [HttpPut("backups/settings")]
    public async Task<IActionResult> SaveSettings(Guid id, ScheduleInput input, CancellationToken ct)
    {
        var table = await tables.GetTable(id, ct);
        if (input.IntervalHours is < 1 or > 168 || input.RetentionCount is < 1 or > 30)
            return BadRequest(new { message = "Odstęp musi wynosić 1–168 godzin, a liczba kopii 1–30." });
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "_lm_table_backup_settings" ("ManagedTableId", "Enabled", "IntervalHours", "RetentionCount")
            VALUES ({id}, {input.Enabled}, {input.IntervalHours}, {input.RetentionCount})
            ON CONFLICT ("ManagedTableId") DO UPDATE SET "Enabled" = EXCLUDED."Enabled",
                "IntervalHours" = EXCLUDED."IntervalHours", "RetentionCount" = EXCLUDED."RetentionCount"
            """, ct);
        await audit.WriteAsync("TABLE_BACKUP_SETTINGS", table.Name, input, ct);
        return NoContent();
    }

    [HttpGet("backups")]
    public async Task<IActionResult> List(Guid id, CancellationToken ct)
    {
        await tables.GetTable(id, ct);
        return Ok(backups.ListTableBackups(id));
    }

    [HttpPost("backups")]
    public async Task<IActionResult> Create(Guid id, CancellationToken ct)
    {
        var table = await tables.GetTable(id, ct);
        var settings = await db.TableBackupSettings.FindAsync([id], ct);
        try { await backups.CreateTableBackupAsync(id, table.Name, settings?.RetentionCount ?? 7, null, ct); }
        catch (BackupArchiveException ex) { return StatusCode(ex.StatusCode, new { message = ex.Message }); }
        await audit.WriteAsync("TABLE_BACKUP_CREATE", table.Name, new { tableId = id }, ct);
        return NoContent();
    }

    [HttpGet("backups/{fileName}")]
    public async Task<IActionResult> Download(Guid id, string fileName, CancellationToken ct)
    {
        var table = await tables.GetTable(id, ct);
        var path = backups.ResolveTableBackup(id, fileName);
        await audit.WriteAsync("TABLE_BACKUP_DOWNLOAD", table.Name, new { tableId = id, fileName }, ct);
        return PhysicalFile(path, "application/octet-stream", fileName);
    }
}
