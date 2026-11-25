namespace LicenseManager.Api.Models;

// Stan sesji zapisywany w bazie, powiązany z kontem i terminami wygaśnięcia.
public sealed class AccountSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public DateTimeOffset LastActiveAt { get; set; }
    public DateTimeOffset IdleExpiresAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}
