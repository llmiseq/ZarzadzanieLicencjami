using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Services;

public sealed record AccountHandoff(string Login, string TemporaryPassword, DateTimeOffset ExpiresAt, string[] RecoveryCodes);

// Zarządza hasłami, kodami odzyskiwania i wydawaniem danych startowych.
public sealed class AccountService(AppDbContext db, IPasswordHasher<Account> hasher, IConfiguration configuration)
{
    public static string NormalizeLogin(string value) => value.Trim().ToLowerInvariant();
    public string Hash(Account account, string password) => hasher.HashPassword(account, password);
    public bool Verify(Account account, string password) =>
        hasher.VerifyHashedPassword(account, account.PasswordHash, password) != PasswordVerificationResult.Failed;
    public static string RecoveryHash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    public string? PasswordError(string password, string login)
    {
        if (password.Length > 256 || password.EnumerateRunes().Count() < 15 || string.IsNullOrWhiteSpace(password))
            return "Hasło musi mieć od 15 do 256 znaków.";
        var folded = password.Trim().ToLowerInvariant();
        var blocklist = configuration.GetSection("Authentication:PasswordBlocklist").Get<string[]>() ?? [];
        if (folded.Contains(login, StringComparison.Ordinal) || folded.Contains("zarządzanie licencjami", StringComparison.Ordinal)
            || folded is "passwordpassword" or "haslohaslohaslo" or "123456789012345" or "correct horse battery staple"
            || blocklist.Contains(folded, StringComparer.OrdinalIgnoreCase))
            return "Wybierz hasło inne niż login, nazwa aplikacji lub często używane hasło.";
        return null;
    }

    public async Task<AccountHandoff> PrepareEmployeeAsync(Employee employee, CancellationToken ct, bool resetOtp = false)
    {
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1758427114)", ct);
        var existing = await db.Accounts.FromSqlInterpolated(
            $"""SELECT * FROM public."_zl_accounts" WHERE "EmployeeId" = {employee.Id} FOR UPDATE""").ToListAsync(ct);
        var account = existing.SingleOrDefault();
        if (account is null)
        {
            var name = (employee.FirstName + employee.LastName).ToLowerInvariant().Replace('ł', 'l').Normalize(NormalizationForm.FormD);
            var stem = string.Concat(name.Where(char.IsAsciiLetterLower).Take(60));
            if (stem.Length == 0) stem = "uzytkownik";
            var login = stem;
            for (var suffix = 2; await db.Accounts.AnyAsync(item => item.Login == login, ct); suffix++)
                login = stem + suffix.ToString(CultureInfo.InvariantCulture);
            account = new Account { Login = login, EmployeeId = employee.Id };
            db.Accounts.Add(account);
        }
        var temporary = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        var until = DateTimeOffset.UtcNow.AddHours(24);
        account.PasswordHash = Hash(account, temporary);
        account.TemporaryUntil = until;
        // Show a fresh, one-time recovery-code set with every credential handoff.
        var recoveryCodes = IssueCodes(account);
        account.PendingOtpKey = null;
        account.PendingOtpUntil = null;
        if (resetOtp)
        {
            account.OtpProtectedKey = null;
            account.LastOtpStep = -1;
        }
        Revoke(account);
        return new(account.Login, temporary, until, recoveryCodes);
    }

    public static void Revoke(Account account)
    {
        account.SessionVersion = Guid.NewGuid();
        account.Failures = 0;
        account.LockedUntil = null;
    }

    public static string[] IssueCodes(Account account)
    {
        var codes = Enumerable.Range(0, 8).Select(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(16))).ToArray();
        account.RecoveryHashes = JsonSerializer.Serialize(codes.Select(RecoveryHash));
        account.IssueRecoveryCodes = false;
        return codes;
    }

    public async Task<Account?> LockAccountAsync(string login, CancellationToken ct)
    {
        var matches = await db.Accounts.FromSqlInterpolated(
            $"""SELECT * FROM public."_zl_accounts" WHERE "Login" = {login} FOR UPDATE""").ToListAsync(ct);
        return matches.SingleOrDefault();
    }

    public async Task<AccountHandoff?> IssueAdministratorOfflineAsync(bool resetExisting, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1758427114)", ct);
        var existing = await db.Accounts.FromSqlRaw(
            """SELECT * FROM public."_zl_accounts" WHERE "EmployeeId" IS NULL FOR UPDATE""").ToListAsync(ct);
        var account = existing.SingleOrDefault();
        if (account is not null && !resetExisting) return null;
        if (account is null)
        {
            account = new Account { Login = "administrator" };
            db.Accounts.Add(account);
        }
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        var expires = DateTimeOffset.UtcNow.AddHours(24);
        account.PasswordHash = Hash(account, password);
        account.TemporaryUntil = expires;
        var recoveryCodes = IssueCodes(account);
        account.OtpProtectedKey = null;
        account.PendingOtpKey = null;
        account.PendingOtpUntil = null;
        account.LastOtpStep = -1;
        Revoke(account);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(account.Login, password, expires, recoveryCodes);
    }

    public async Task BootstrapAsync(CancellationToken ct = default)
    {
        var secret = configuration["Authentication:BootstrapPassword"];
        if (string.IsNullOrEmpty(secret)) return;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1758427114)", ct);
        if (await db.Accounts.AnyAsync(account => account.EmployeeId == null, ct)) return;
        const string login = "administrator";
        if (PasswordError(secret, login) is not null) throw new InvalidOperationException("Ustaw silne hasło startowe administratora.");
        var account = new Account { Login = login, TemporaryUntil = DateTimeOffset.UtcNow.AddHours(24), IssueRecoveryCodes = true };
        account.PasswordHash = Hash(account, secret);
        db.Accounts.Add(account);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
