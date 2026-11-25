namespace LicenseManager.Api.Models;

// Harmonogram i limit kopii dla jednej tabeli z katalogu.
public sealed class TableBackupSetting
{
    public Guid ManagedTableId { get; set; }
    public bool Enabled { get; set; }
    public int IntervalHours { get; set; } = 24;
    public int RetentionCount { get; set; } = 7;
}
