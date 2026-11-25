using System.Security.Claims;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Services;

public sealed record ValidatedSession(Guid Id, Guid AccountId, string Login, DateTimeOffset LastActiveAt, DateTimeOffset IdleExpiresAt, DateTimeOffset ExpiresAt, bool OtpEnabled, bool RequireOtp, string? Alias = null);

// Przechowuje sesje po stronie serwera i rozlicza oba terminy ich wygaśnięcia.
public sealed class AccountSessions(AppDbContext db)
{
    public const int DefaultIdleMinutes = 10;
    public const string SessionClaim = "zl_session_id";
    public static readonly TimeSpan MaximumLifetime = TimeSpan.FromHours(4);

    public async Task<int> IdleMinutesAsync(CancellationToken ct) => await db.ApplicationSettings.AsNoTracking()
        .Where(value => value.Id == 1).Select(value => (int?)value.SessionIdleMinutes).SingleOrDefaultAsync(ct)
        ?? DefaultIdleMinutes;

    public Task<bool> RequiresOtpAsync(CancellationToken ct) => db.ApplicationSettings.AsNoTracking()
        .AnyAsync(value => value.Id == 1 && value.RequireOtp, ct);

    public async Task<AccountSession> StartAsync(Guid accountId, DateTimeOffset now, CancellationToken ct)
    {
        var session = new AccountSession
        {
            AccountId = accountId,
            LastActiveAt = now,
            IdleExpiresAt = now.AddMinutes(await IdleMinutesAsync(ct)),
            ExpiresAt = now.Add(MaximumLifetime)
        };
        db.AccountSessions.Add(session);
        return session;
    }

    public async Task<ValidatedSession?> ValidateAsync(ClaimsPrincipal? user, CancellationToken ct)
    {
        if (!Guid.TryParse(user?.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)
            || !Guid.TryParse(user.FindFirstValue("session_version"), out var version)
            || !Guid.TryParse(user.FindFirstValue(SessionClaim), out var sessionId)) return null;

        var now = DateTimeOffset.UtcNow;
        var policy = await db.ApplicationSettings.AsNoTracking().Where(value => value.Id == 1)
            .Select(value => new { value.SessionIdleMinutes, value.RequireOtp }).SingleOrDefaultAsync(ct);
        var minutes = policy?.SessionIdleMinutes ?? DefaultIdleMinutes;
        var requireOtp = policy?.RequireOtp ?? false;
        var cutoff = now.AddMinutes(-minutes);
        // Wersja konta unieważnia wszystkie stare ciasteczka po zmianie danych logowania.
        // Aktualna polityka może skrócić bezczynność wcześniej, niż wskazuje zapisany termin sesji.
        var result = await (from session in db.AccountSessions.AsNoTracking()
                            join account in db.Accounts.AsNoTracking() on session.AccountId equals account.Id
                            where session.Id == sessionId && account.Id == accountId && account.SessionVersion == version
                                && account.TemporaryUntil == null && session.ExpiresAt > now && session.IdleExpiresAt > now
                                && session.LastActiveAt > cutoff
                                && (!requireOtp || account.OtpProtectedKey != null && account.LastOtpStep >= 0)
                                && (account.EmployeeId == null || db.Employees.Any(employee => employee.Id == account.EmployeeId))
                            select new { session.Id, session.AccountId, account.Login, account.Alias, session.LastActiveAt, session.IdleExpiresAt, session.ExpiresAt,
                                OtpEnabled = account.OtpProtectedKey != null && account.LastOtpStep >= 0 })
                            .SingleOrDefaultAsync(ct);
        if (result is null) return null;
        var deadline = result.LastActiveAt.AddMinutes(minutes);
        if (result.IdleExpiresAt < deadline) deadline = result.IdleExpiresAt;
        return new(result.Id, result.AccountId, result.Login, result.LastActiveAt, deadline, result.ExpiresAt, result.OtpEnabled, requireOtp, result.Alias);
    }

    public async Task<DateTimeOffset?> MarkActiveAsync(ValidatedSession session, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Serialize activity with changes to the policy before touching the session row.
        var values = await db.Database.SqlQueryRaw<int>(
            """SELECT "SessionIdleMinutes" AS "Value" FROM "_lm_application_settings" WHERE "Id" = 1 FOR SHARE""")
            .ToListAsync(ct);
        var minutes = values.Count == 0 ? DefaultIdleMinutes : values.Single();
        var now = DateTimeOffset.UtcNow;
        var cutoff = now.AddMinutes(-minutes);
        var deadline = now.AddMinutes(minutes);
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "_zl_account_sessions" AS session
            SET "LastActiveAt" = GREATEST(session."LastActiveAt", {now}),
                "IdleExpiresAt" = GREATEST(session."IdleExpiresAt", {deadline})
            WHERE session."Id" = {session.Id} AND session."AccountId" = {session.AccountId}
              AND session."ExpiresAt" > {now} AND session."IdleExpiresAt" > {now}
              AND session."LastActiveAt" > {cutoff}
            """, ct);
        await transaction.CommitAsync(ct);
        return changed == 0 ? null : deadline;
    }
}
