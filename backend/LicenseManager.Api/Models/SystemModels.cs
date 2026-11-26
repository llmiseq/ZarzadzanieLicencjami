using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LicenseManager.Api.Models;

// Katalog opisuje tabele tworzone podczas pracy aplikacji. Wiersze nie są encjami EF.
public sealed class ManagedTable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(63)] public required string Name { get; set; }
    [MaxLength(300)] public string Description { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ArchivedAt { get; set; }
    public List<ManagedColumn> Columns { get; set; } = [];
    public List<TableGrant> Grants { get; set; } = [];
}

public sealed class ManagedColumn
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ManagedTableId { get; set; }
    [MaxLength(63)] public required string Name { get; set; }
    [MaxLength(20)] public required string DataType { get; set; }
    public bool IsPrimaryKey { get; set; }
    public bool IsAutoIncrement { get; set; }
    public bool IsNullable { get; set; } = true;
    public bool IsUnique { get; set; }
    [MaxLength(200)] public string? DefaultValue { get; set; }
    [JsonIgnore] public string? OptionsJson { get; set; }
    [NotMapped] public List<string> Options
    {
        get { try { return string.IsNullOrWhiteSpace(OptionsJson) ? [] : JsonSerializer.Deserialize<List<string>>(OptionsJson) ?? []; } catch (JsonException) { return []; } }
        set => OptionsJson = JsonSerializer.Serialize(value ?? []);
    }
    public int Position { get; set; }
}

// Employee directory and authentication secrets are stored separately.
public sealed class Employee
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(100)] public string FirstName { get; set; } = "";
    [MaxLength(100)] public string LastName { get; set; } = "";
    [MaxLength(100)] public string Department { get; set; } = "";
    [MaxLength(100)] public string Position { get; set; } = "";
    public string Description { get; set; } = "";
    public string ExtraFields { get; set; } = "{}";
    public string PermissionsJson { get; set; } = "[\"records.edit\",\"records.archive\"]";
    public bool IsArchived { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    [MaxLength(80)] public string? ArchivedBy { get; set; }
    public Guid? WorkgroupId { get; set; }
    public List<TableGrant> Grants { get; set; } = [];
}

public sealed class TableGrant
{
    public Guid EmployeeId { get; set; }
    public Guid ManagedTableId { get; set; }
    // Null keeps legacy grants unrestricted; an explicit JSON list limits columns.
    public string? ColumnsJson { get; set; }
}

public sealed class NotificationRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ManagedTableId { get; set; }
    [MaxLength(63)] public required string DateColumnName { get; set; }
    [MaxLength(100)] public string Label { get; set; } = "Wygasa licencja";
    [MaxLength(63)] public string? ConditionColumnName { get; set; }
    [MaxLength(20)] public string ConditionOperator { get; set; } = "none";
    [MaxLength(200)] public string? ConditionValue { get; set; }
    public int CriticalDays { get; set; } = 30;
    public int WarningDays { get; set; } = 90;
    public string LevelsJson { get; set; } = "[]";
    public bool Enabled { get; set; } = true;
    public string ConditionsJson { get; set; } = "[]";
    [MaxLength(7)] public string CriticalColor { get; set; } = "#dc3545";
    [MaxLength(7)] public string WarningColor { get; set; } = "#e3a048";
    [MaxLength(24)] public string Icon { get; set; } = "bell";
    public int Priority { get; set; } = 3;
}

public sealed class RecordAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ManagedTableId { get; set; }
    [MaxLength(500)] public required string RecordKey { get; set; }
    [MaxLength(255)] public required string FileName { get; set; }
    [MaxLength(100)] public required string ContentType { get; set; }
    [MaxLength(2048)] public string? ResourceUrl { get; set; }
    public long Length { get; set; }
    public required byte[] Content { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UploadedBy { get; set; }
}

public sealed class ArchiveFieldRule
{
    public Guid ManagedTableId { get; set; }
    [MaxLength(63)] public required string ColumnName { get; set; }
    public bool IsEditable { get; set; }
    public bool IsNewEditable { get; set; }
    public bool IsAutomated { get; set; }
    public Guid? SourceColumnId { get; set; }
    public string? NewRecordActionJson { get; set; }
    public string? DefaultValueJson { get; set; }
}

public sealed class TableViewSetting
{
    public Guid ManagedTableId { get; set; }
    [MaxLength(63)] public string? ActiveColumnName { get; set; }
    public bool ActiveOnlyByDefault { get; set; }
    public string VisibleColumnsJson { get; set; } = "[]";
    public string HistoryRelationsJson { get; set; } = "[]";
}

public sealed class EmployeeTableViewSetting
{
    public Guid EmployeeId { get; set; }
    public Guid ManagedTableId { get; set; }
    public string VisibleColumnsJson { get; set; } = "[]";
}

// Wartości wspólne dla instalacji są przechowywane w pojedynczym wierszu o Id równym 1.
public sealed class ApplicationSetting
{
    public int Id { get; set; } = 1;
    [MaxLength(100)] public string LocationName { get; set; } = "Warszawa";
    [MaxLength(100)] public string TimeZoneId { get; set; } = "Europe/Warsaw";
    public int? ReportRetentionDays { get; set; } = 365;
    public int? AuditRetentionDays { get; set; } = 180;
    [MaxLength(20)] public string NotificationSortMode { get; set; } = "algorithm";
    public int DataBufferDays { get; set; } = 3;
    public int ModificationBufferDays { get; set; } = 3;
    public bool AutomaticBackupsEnabled { get; set; } = true;
    public int BackupIntervalHours { get; set; } = 24;
    public int BackupRetentionCount { get; set; } = 7;
    public int SessionIdleMinutes { get; set; } = 10;
    public bool RequireOtp { get; set; }
    [MaxLength(7)] public string PasswordResetNoticeColor { get; set; } = "#d83b4b";
    public bool PasswordResetRequestsEnabled { get; set; } = true;
    public bool EmployeeArchiveEnabled { get; set; } = true;
    public string HiddenWorkspaceModulesJson { get; set; } = "[]";
    public bool SupportEnabled { get; set; } = true;
    public int? SupportMaxAccounts { get; set; }
    public int SupportArchiveRetentionDays { get; set; } = 180;
    public string SupportTopicsJson { get; set; } = "[]";
}

public sealed class SupportTicket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CreatedByAccountId { get; set; }
    public Guid? WorkgroupId { get; set; }
    [MaxLength(160)] public required string Subject { get; set; }
    [MaxLength(80)] public string? Topic { get; set; }
    [MaxLength(500)] public string? StateReason { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    [MaxLength(20)] public string Status { get; set; } = "open";
    public bool IsFlagged { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SupportMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TicketId { get; set; }
    public Guid AuthorAccountId { get; set; }
    [MaxLength(10000)] public required string Body { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class InteractionNotificationRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(30)] public required string Category { get; set; }
    [MaxLength(50)] public required string Operation { get; set; }
    [MaxLength(100)] public required string Label { get; set; }
    public int MinimumOccurrences { get; set; } = 1;
    public int MinimumRecords { get; set; } = 100;
    public int WindowMinutes { get; set; } = 60;
    [MaxLength(7)] public string Color { get; set; } = "#dc3545";
    [MaxLength(24)] public string Icon { get; set; } = "shield";
    public bool Enabled { get; set; } = true;
}

// Requests stay visible to administrators until handled. A request never changes credentials by itself.
public sealed class PasswordResetRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    [MaxLength(80)] public required string Login { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAt { get; set; }
    [MaxLength(80)] public string? ResolvedBy { get; set; }
    [MaxLength(20)] public string? Outcome { get; set; }
    [MaxLength(1000)] public string? ResolutionReason { get; set; }
}

public sealed class RecordChangeSnapshot
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ManagedTableId { get; set; }
    [MaxLength(63)] public required string TableName { get; set; }
    [MaxLength(500)] public required string RecordKey { get; set; }
    [MaxLength(20)] public required string Operation { get; set; }
    public required string ValuesJson { get; set; }
    [MaxLength(150)] public string? Actor { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class DocumentRetentionSetting
{
    public Guid ManagedTableId { get; set; }
    // A row with null days means keep reports containing this table forever.
    public int? RetentionDays { get; set; }
}

public sealed class AuditEvent
{
    public long Id { get; set; }
    [MaxLength(150)] public string? Actor { get; set; }
    [MaxLength(50)] public required string Operation { get; set; }
    [MaxLength(63)] public string? TableName { get; set; }
    public string Details { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
