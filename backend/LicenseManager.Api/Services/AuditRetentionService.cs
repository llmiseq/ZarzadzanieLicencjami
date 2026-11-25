using LicenseManager.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Services;

// Usuwa wygasłe dane w tle, niezależnie od tego, czy ktoś otworzy archiwum.
public sealed class AuditRetentionService(IServiceScopeFactory scopes, ILogger<AuditRetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var dynamicTables = scope.ServiceProvider.GetRequiredService<DynamicTableService>();
                var settings = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, stoppingToken);
                var auditDays = settings is null ? 180 : settings.AuditRetentionDays;
                if (auditDays is { } days)
                    await db.AuditEvents.Where(e => e.CreatedAt < DateTimeOffset.UtcNow.AddDays(-days)).ExecuteDeleteAsync(stoppingToken);
                var now = DateTimeOffset.UtcNow;
                await db.AccountSessions.Where(session => session.ExpiresAt <= now || session.IdleExpiresAt <= now).ExecuteDeleteAsync(stoppingToken);
                var supportCutoff = now.AddDays(-(settings?.SupportArchiveRetentionDays ?? 180));
                await db.SupportTickets.Where(ticket => ticket.Status == "archived" && ticket.ArchivedAt < supportCutoff)
                    .ExecuteDeleteAsync(stoppingToken);
                var expiredSnapshots = await db.RecordChangeSnapshots.Where(item => item.ExpiresAt <= now).ToListAsync(stoppingToken);
                foreach (var snapshot in expiredSnapshots.Where(item => item.Operation is "DELETE" or "RESTORE_UNDO"))
                {
                    try
                    {
                        var stillRecoverable = await db.RecordChangeSnapshots.AnyAsync(item =>
                            item.ManagedTableId == snapshot.ManagedTableId && item.RecordKey == snapshot.RecordKey
                            && item.Operation == "DELETE" && item.ExpiresAt > now, stoppingToken);
                        if (stillRecoverable) continue;
                        var record = await dynamicTables.ReadRecordForRetentionAsync(snapshot.ManagedTableId, snapshot.RecordKey, stoppingToken);
                        if (record.Total == 0)
                            await db.RecordAttachments.Where(item => item.ManagedTableId == snapshot.ManagedTableId && item.RecordKey == snapshot.RecordKey).ExecuteDeleteAsync(stoppingToken);
                    }
                    catch (KeyNotFoundException)
                    {
                        await db.RecordAttachments.Where(item => item.ManagedTableId == snapshot.ManagedTableId && item.RecordKey == snapshot.RecordKey).ExecuteDeleteAsync(stoppingToken);
                    }
                }
                db.RecordChangeSnapshots.RemoveRange(expiredSnapshots);
                await db.SaveChangesAsync(stoppingToken);
                await db.Database.ExecuteSqlRawAsync("""
                    DELETE FROM "_lm_reports" AS report
                    WHERE EXISTS (
                        SELECT 1
                        FROM unnest(report.sources) AS report_source(table_id)
                        LEFT JOIN "_lm_document_retention" AS per_table
                            ON per_table."ManagedTableId" = report_source.table_id
                        CROSS JOIN "_lm_application_settings" AS global_settings
                        WHERE
                            CASE WHEN per_table."ManagedTableId" IS NOT NULL
                                THEN per_table."RetentionDays"
                                ELSE global_settings."ReportRetentionDays"
                            END IS NOT NULL
                            AND report.created < CURRENT_TIMESTAMP - (
                                CASE WHEN per_table."ManagedTableId" IS NOT NULL
                                    THEN per_table."RetentionDays"
                                    ELSE global_settings."ReportRetentionDays"
                                END * INTERVAL '1 day'
                            )
                    )
                    """, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogError(ex, "Audit retention cleanup failed."); }
            await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
        }
    }
}
