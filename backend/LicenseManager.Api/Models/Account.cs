namespace LicenseManager.Api.Models;

// Dane uwierzytelniania są oddzielone od profilu i dostępu do tabel.
public sealed class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? EmployeeId { get; set; }
    public string Login { get; set; } = "";
    public string? Alias { get; set; }
    public string PasswordHash { get; set; } = "";
    public DateTimeOffset? TemporaryUntil { get; set; }
    public string RecoveryHashes { get; set; } = "[]";
    public bool IssueRecoveryCodes { get; set; }
    public string? OtpProtectedKey { get; set; }
    public string? PendingOtpKey { get; set; }
    public DateTimeOffset? PendingOtpUntil { get; set; }
    public bool HasOtp => OtpProtectedKey is not null && LastOtpStep >= 0;
    public long LastOtpStep { get; set; } = -1;
    public Guid SessionVersion { get; set; } = Guid.NewGuid();
    public int Failures { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
}
