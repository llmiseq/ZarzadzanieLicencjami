using LicenseManager.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Services;

// Uruchamia kopie bazy i pojedynczych tabel zgodnie z zapisanymi harmonogramami.
public sealed class BackupJobService(IServiceScopeFactory scopes, BackupArchiveService backups, ILogger<BackupJobService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var settings = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, stoppingToken);
                if (settings?.AutomaticBackupsEnabled == true)
                {
                    var latest = (await backups.ListValidatedAsync(stoppingToken)).FirstOrDefault(file => file.IsValid && !file.FileName.EndsWith("-safety.dump", StringComparison.Ordinal));
                    if (latest is null || DateTimeOffset.UtcNow - latest.CreatedAt >= TimeSpan.FromHours(Math.Clamp(settings.BackupIntervalHours, 1, 168)))
                    {
                        await backups.CreateAsync(ct: stoppingToken);
                        backups.Prune(settings.BackupRetentionCount);
                    }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogError(ex, "Automatic database backup failed."); }
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var scheduled = await (from settings in db.TableBackupSettings.AsNoTracking()
                    join table in db.ManagedTables.AsNoTracking() on settings.ManagedTableId equals table.Id
                    where settings.Enabled
                    select new { settings.ManagedTableId, table.Name, settings.IntervalHours, settings.RetentionCount })
                    .ToListAsync(stoppingToken);
                foreach (var table in scheduled)
                {
                    try
                    {
                        await backups.CreateTableBackupAsync(table.ManagedTableId, table.Name, table.RetentionCount,
                            TimeSpan.FromHours(table.IntervalHours), stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogError(ex, "Scheduled backup failed for table {TableId}.", table.ManagedTableId);
                    }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Could not read table backup schedules.");
            }
            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }
}
