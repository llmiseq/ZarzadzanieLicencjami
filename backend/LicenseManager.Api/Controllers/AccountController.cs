using System.Security.Claims;
using System.Text.Json;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Controllers;

// Łączy logowanie, odzyskiwanie dostępu i ustawienia konta z sesją HTTP.
[ApiController, Route("api/auth"), Authorize]
public sealed class AccountController(AppDbContext db, AccountService accounts, AdministratorOtp administratorOtp, AuditService audit, AccountSessions sessions, OtpQr qr) : ControllerBase
{
    public sealed record Credentials(string Login, string Secret, string? NewPassword, bool Recovery = false, string? Otp = null);
    public sealed record PasswordResetRequestInput(string Login);

    public sealed record SessionPolicy(int IdleMinutes, bool RequireOtp);
    public sealed record OtpChange(string CurrentPassword, string? Otp);
    public sealed record PasswordChange(string CurrentPassword, string NewPassword, string? Otp);
    public sealed record ProfileChange(string? Alias);

    private ValidatedSession CurrentSession => (ValidatedSession)HttpContext.Items[typeof(ValidatedSession)]!;

    [HttpGet("session")]
    public IActionResult Session() => Ok(UserSession());

    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile(ProfileChange input, CancellationToken ct)
    {
        var alias = input.Alias?.Trim();
        if (alias is { Length: > 60 } || alias?.Any(char.IsControl) == true)
            return BadRequest(new { message = "Alias może mieć najwyżej 60 znaków i musi mieścić się w jednym wierszu." });
        if (alias == "") alias = null;

        var accountId = CurrentSession.AccountId;
        if (!Guid.TryParse(User.FindFirstValue("session_version"), out var version)) return Unauthorized();
        var updated = await db.Accounts.Where(account => account.Id == accountId && account.SessionVersion == version)
            .ExecuteUpdateAsync(setters => setters.SetProperty(account => account.Alias, alias), ct);
        return updated == 0 ? Unauthorized() : Ok(new { alias });
    }

    [HttpPost("activity")]
    public async Task<IActionResult> Activity(CancellationToken ct)
    {
        var session = CurrentSession;
        var deadline = await sessions.MarkActiveAsync(session, ct);
        if (deadline is null) return Unauthorized(new { code = "SESSION_ENDED", message = "Sesja nie jest już aktywna. Zaloguj się ponownie." });
        return Ok(new { idleExpiresAt = deadline, expiresAt = session.ExpiresAt, serverNow = DateTimeOffset.UtcNow, session.OtpEnabled, session.RequireOtp });
    }

    [Authorize(Roles = "Admin"), HttpGet("session-policy")]
    public async Task<IActionResult> GetSessionPolicy(CancellationToken ct) =>
        Ok(new SessionPolicy(await sessions.IdleMinutesAsync(ct), await sessions.RequiresOtpAsync(ct)));

    [Authorize(Roles = "Admin"), HttpPut("session-policy")]
    public async Task<IActionResult> SetSessionPolicy(SessionPolicy input, CancellationToken ct)
    {
        if (input.IdleMinutes is < 1 or > 60)
            return BadRequest(new { message = "Limit bezczynności musi wynosić od 1 do 60 minut." });

        var current = CurrentSession;
        if (input.RequireOtp && !current.OtpEnabled)
            return Conflict(new { message = "Najpierw włącz 2FA w ustawieniach swojego konta. Potem możesz wymagać go od wszystkich." });

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var settingsRows = await db.ApplicationSettings.FromSqlRaw(
            """SELECT * FROM "_lm_application_settings" WHERE "Id" = 1 FOR UPDATE""").ToListAsync(ct);
        var settings = settingsRows.SingleOrDefault();
        if (settings is null) { settings = new ApplicationSetting(); db.ApplicationSettings.Add(settings); }
        var enableOtpRequirement = input.RequireOtp && !settings.RequireOtp;
        var idleChanged = settings.SessionIdleMinutes != input.IdleMinutes;
        settings.SessionIdleMinutes = input.IdleMinutes;
        settings.RequireOtp = input.RequireOtp;
        await db.SaveChangesAsync(ct);

        var interval = TimeSpan.FromMinutes(input.IdleMinutes);
        var now = DateTimeOffset.UtcNow;
        // The administrator's save is an interaction. Apply the new limit from now for this session.
        var deadline = now.AddMinutes(input.IdleMinutes);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "_zl_account_sessions"
            SET "LastActiveAt" = {now}, "IdleExpiresAt" = {deadline}
            WHERE "Id" = {current.Id} AND "IdleExpiresAt" > {now} AND "ExpiresAt" > {now}
            """, ct);
        if (idleChanged)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "_zl_account_sessions" SET "IdleExpiresAt" = "LastActiveAt" + {interval}
                WHERE "Id" <> {current.Id} AND "IdleExpiresAt" > {now} AND "ExpiresAt" > {now}
                """, ct);
        }
        if (enableOtpRequirement)
            await db.Database.ExecuteSqlRawAsync("""
                DELETE FROM "_zl_account_sessions" AS session
                USING "_zl_accounts" AS account
                WHERE session."AccountId" = account."Id"
                  AND (account."OtpProtectedKey" IS NULL OR account."LastOtpStep" < 0)
                """, ct);
        await audit.WriteAsync("AUTH_SESSION_POLICY", null, input, ct);
        await transaction.CommitAsync(ct);
        return NoContent();
    }

    [EnableRateLimiting("signin"), HttpPost("password")]
    public async Task<IActionResult> ChangePassword(PasswordChange input, CancellationToken ct)
    {
        const string denied = "Nie udało się potwierdzić bieżącego hasła lub kodu.";
        if (input.CurrentPassword.Length > 256) return BadRequest(new { message = denied });
        var session = CurrentSession;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var account = await accounts.LockAccountAsync(session.Login, ct);
        if (account is null || account.Id != session.AccountId
            || account.SessionVersion.ToString() != User.FindFirstValue("session_version")) return Unauthorized();
        var now = DateTimeOffset.UtcNow;
        if (account.LockedUntil > now) return BadRequest(new { message = denied });
        if (account.LockedUntil is not null) { account.Failures = 0; account.LockedUntil = null; }
        var valid = accounts.Verify(account, input.CurrentPassword);
        var step = valid && account.HasOtp && account.OtpProtectedKey is { } key
            ? administratorOtp.Match(key, input.Otp?.Trim() ?? "", account.LastOtpStep, now) : null;
        if (!valid || account.HasOtp && step is null)
        {
            if (++account.Failures >= 6)
            {
                account.LockedUntil = now.AddMinutes(15);
                RecordAuthEvent(account, "AUTH_LOCKED");
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return BadRequest(new { message = denied });
        }
        var error = accounts.PasswordError(input.NewPassword, account.Login);
        if (error is not null || string.Equals(input.CurrentPassword, input.NewPassword, StringComparison.Ordinal))
            return BadRequest(new { message = error ?? "Nowe hasło musi różnić się od bieżącego." });
        if (step is { } verifiedStep) account.LastOtpStep = verifiedStep;
        account.PasswordHash = accounts.Hash(account, input.NewPassword);
        AccountService.Revoke(account);
        RecordAuthEvent(account, "AUTH_PASSWORD_CHANGE");
        var replacement = await sessions.StartAsync(account.Id, DateTimeOffset.UtcNow, ct);
        var requireOtp = await sessions.RequiresOtpAsync(ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await IssueSessionCookieAsync(account, replacement, User.Identity!.Name!, requireOtp);
    }

    [AllowAnonymous, EnableRateLimiting("signin"), HttpPost("login")]
    public async Task<IActionResult> Login(Credentials input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        const string denied = "Nieprawidłowe dane logowania lub dostęp został czasowo zablokowany.";
        if (input.Login.Length > 80 || input.Secret.Length > 256) return Unauthorized(new { message = denied });
        var login = AccountService.NormalizeLogin(input.Login);
        if (login.Length == 0) return Unauthorized(new { message = denied });

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var account = await accounts.LockAccountAsync(login, ct);
        // Account creation and successful sign-in use the same verifier settings as unknown logins.
        if (account is null)
        {
            _ = accounts.Hash(new Account(), input.Secret);
            return Unauthorized(new { message = denied });
        }
        var now = DateTimeOffset.UtcNow;
        if (account.LockedUntil > now) return Unauthorized(new { message = denied });
        if (account.LockedUntil is not null) { account.LockedUntil = null; account.Failures = 0; }
        var hashes = JsonSerializer.Deserialize<List<string>>(account.RecoveryHashes) ?? [];
        var codeHash = AccountService.RecoveryHash(input.Secret.Trim().ToUpperInvariant());
        var valid = input.Recovery
            ? input.Secret.Trim().Length == 32 && hashes.Contains(codeHash, StringComparer.Ordinal)
            : accounts.Verify(account, input.Secret) && (account.TemporaryUntil is null || account.TemporaryUntil > now);
        var employee = account.EmployeeId is { } id ? await db.Employees.FindAsync([id], ct) : null;
        async Task<IActionResult> RejectAsync()
        {
            if (++account.Failures >= 6)
            {
                account.LockedUntil = now.AddMinutes(15);
                RecordAuthEvent(account, "AUTH_LOCKED");
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Unauthorized(new { message = denied });
        }
        if (!valid || account.EmployeeId.HasValue && employee is null) return await RejectAsync();
        if (employee?.IsArchived == true) return Unauthorized(new { message = denied });

        var changeRequired = input.Recovery || account.TemporaryUntil is not null;
        if (changeRequired)
        {
            if (input.NewPassword is null) return Ok(new { requiresNewPassword = true, requiresOtp = false });
            var error = accounts.PasswordError(input.NewPassword, login);
            if (error is not null || string.Equals(input.NewPassword, input.Secret, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = error ?? "Ustaw nowe hasło, inne niż dane jednorazowe." });
        }

        var requireOtp = await sessions.RequiresOtpAsync(ct);
        if (account.HasOtp)
        {
            if (string.IsNullOrWhiteSpace(input.Otp))
                return Ok(new { requiresNewPassword = changeRequired, requiresOtp = true });
            if (administratorOtp.Match(account.OtpProtectedKey!, input.Otp.Trim(), account.LastOtpStep, now) is not { } step)
                return await RejectAsync();
            account.LastOtpStep = step;
        }
        else if (requireOtp)
        {
            if (account.PendingOtpKey is null || account.PendingOtpUntil is null || account.PendingOtpUntil <= now)
            {
                SetPendingOtp(account, now);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return Ok(await EnrollmentChallenge(account, changeRequired, ct));
            }
            if (string.IsNullOrWhiteSpace(input.Otp))
            {
                await transaction.CommitAsync(ct);
                return Ok(await EnrollmentChallenge(account, changeRequired, ct));
            }
            if (administratorOtp.Match(account.PendingOtpKey, input.Otp.Trim(), -1, now) is not { } step)
                return await RejectAsync();
            ActivateOtp(account, step);
            AccountService.Revoke(account);
            RecordAuthEvent(account, "AUTH_2FA_ENABLED");
        }

        if (changeRequired)
        {
            account.PasswordHash = accounts.Hash(account, input.NewPassword!);
            account.TemporaryUntil = null;
            AccountService.Revoke(account);
        }

        var recoveryCodes = account.IssueRecoveryCodes || input.Recovery ? AccountService.IssueCodes(account) : null;
        RecordAuthEvent(account, input.Recovery ? "AUTH_RECOVERY" : changeRequired ? "AUTH_ACTIVATED" : "AUTH_LOGIN");
        account.Failures = 0;
        account.LockedUntil = null;
        var session = await sessions.StartAsync(account.Id, DateTimeOffset.UtcNow, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var name = employee is null ? "Administrator" : $"{employee.FirstName} {employee.LastName}".Trim();
        return await IssueSessionCookieAsync(account, session, name, requireOtp, recoveryCodes);
    }

    [AllowAnonymous, HttpGet("password-reset-request/status")]
    public async Task<IActionResult> PasswordResetRequestStatus(CancellationToken ct) =>
        Ok(new { enabled = !await db.ApplicationSettings.AnyAsync(settings => settings.Id == 1 && !settings.PasswordResetRequestsEnabled, ct) });

    [AllowAnonymous, EnableRateLimiting("password-reset"), HttpPost("password-reset-request")]
    public async Task<IActionResult> RequestPasswordReset(PasswordResetRequestInput input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        const string response = "Jeśli login jest powiązany z kontem, administrator otrzymał prośbę o reset hasła.";
        if (string.IsNullOrWhiteSpace(input.Login) || input.Login.Length > 80)
            return Ok(new { message = response });

        if (await db.ApplicationSettings.AnyAsync(settings => settings.Id == 1 && !settings.PasswordResetRequestsEnabled, ct))
            return NotFound(new { message = "Prośby o reset hasła są wyłączone." });

        var login = AccountService.NormalizeLogin(input.Login);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Blokada konta obejmuje sprawdzenie limitu i zapis prośby w tej samej transakcji.
        var account = await accounts.LockAccountAsync(login, ct);
        if (account is not null)
        {
            var now = DateTimeOffset.UtcNow;
            var recentRequest = await db.PasswordResetRequests.AnyAsync(request =>
                request.AccountId == account.Id && request.CreatedAt >= now.AddHours(-24), ct);
            if (!recentRequest)
            {
                db.PasswordResetRequests.Add(new PasswordResetRequest
                {
                    AccountId = account.Id,
                    Login = account.Login,
                    CreatedAt = now
                });
                await db.SaveChangesAsync(ct);
                await audit.WriteAsync("PASSWORD_RESET_REQUEST_CREATED", null,
                    new { account.Id, account.Login }, ct,
                    account.EmployeeId is { } employeeId ? $"employee:{employeeId}" : "role:Admin");
            }
        }

        await transaction.CommitAsync(ct);
        return Ok(new { message = response });
    }

    private async Task<IActionResult> IssueSessionCookieAsync(
        Account account, AccountSession session, string name, bool requireOtp, string[]? recoveryCodes = null)
    {
        var role = account.EmployeeId is null ? "Admin" : "User";
        var claims = new List<Claim> {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()), new(ClaimTypes.Name, name),
            new(ClaimTypes.Role, role), new("session_version", account.SessionVersion.ToString()),
            new(AccountSessions.SessionClaim, session.Id.ToString())
        };
        if (account.EmployeeId is { } employeeId) claims.Add(new("employee_id", employeeId.ToString()));
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        return Ok(new
        {
            name, role, login = account.Login, account.Alias, account.EmployeeId, recoveryCodes,
            session.IdleExpiresAt, session.ExpiresAt, otpEnabled = account.HasOtp, requireOtp, serverNow = DateTimeOffset.UtcNow
        });
    }

    [EnableRateLimiting("signin"), HttpPost("two-factor/{operation}")]
    public async Task<IActionResult> ManageOtp(string operation, OtpChange input, CancellationToken ct)
    {
        if (operation is not ("begin" or "enable" or "disable")) return NotFound();
        const string denied = "Nie udało się potwierdzić hasła lub kodu.";
        if (input.CurrentPassword.Length > 256) return BadRequest(new { message = denied });
        var current = CurrentSession;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var account = await accounts.LockAccountAsync(current.Login, ct);
        if (account is null || account.Id != current.AccountId
            || account.SessionVersion.ToString() != User.FindFirstValue("session_version")) return Unauthorized();
        var now = DateTimeOffset.UtcNow;
        if (account.LockedUntil > now) return BadRequest(new { message = denied });
        if (account.LockedUntil is not null) { account.Failures = 0; account.LockedUntil = null; }

        async Task<IActionResult> RejectAsync()
        {
            if (++account.Failures >= 6)
            {
                account.LockedUntil = now.AddMinutes(15);
                RecordAuthEvent(account, "AUTH_LOCKED");
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return BadRequest(new { message = denied });
        }

        if (!accounts.Verify(account, input.CurrentPassword)) return await RejectAsync();
        if (operation == "begin")
        {
            if (account.HasOtp) return Conflict(new { message = "2FA jest już aktywne." });
            SetPendingOtp(account, now);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Ok(await EnrollmentChallenge(account, false, ct));
        }

        if (operation == "disable")
        {
            if (await sessions.RequiresOtpAsync(ct))
                return Conflict(new { message = "Administrator wymaga 2FA na wszystkich kontach." });
            if (!account.HasOtp) return Conflict(new { message = "2FA jest już wyłączone." });
            if (administratorOtp.Match(account.OtpProtectedKey!, input.Otp?.Trim() ?? "", account.LastOtpStep, now) is null)
                return await RejectAsync();
            account.OtpProtectedKey = null;
            account.LastOtpStep = -1;
        }
        else
        {
            if (account.HasOtp) return Conflict(new { message = "2FA jest już aktywne." });
            if (account.PendingOtpKey is null || account.PendingOtpUntil is null || account.PendingOtpUntil <= now)
                return Conflict(new { code = "OTP_SETUP_EXPIRED", message = "Kod QR wygasł. Wygeneruj nowy kod konfiguracji." });
            if (administratorOtp.Match(account.PendingOtpKey, input.Otp?.Trim() ?? "", -1, now) is not { } step)
                return await RejectAsync();
            ActivateOtp(account, step);
        }

        account.PendingOtpKey = null;
        account.PendingOtpUntil = null;
        AccountService.Revoke(account);
        RecordAuthEvent(account, operation == "disable" ? "AUTH_2FA_DISABLED" : "AUTH_2FA_ENABLED");
        var replacement = await sessions.StartAsync(account.Id, DateTimeOffset.UtcNow, ct);
        var requireOtp = await sessions.RequiresOtpAsync(ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await IssueSessionCookieAsync(account, replacement, User.Identity!.Name!, requireOtp);
    }

    private void SetPendingOtp(Account account, DateTimeOffset now)
    {
        account.PendingOtpKey = administratorOtp.CreateProtectedKey();
        account.PendingOtpUntil = now.AddMinutes(10);
    }

    private static void ActivateOtp(Account account, long step)
    {
        account.OtpProtectedKey = account.PendingOtpKey;
        account.LastOtpStep = step;
        account.PendingOtpKey = null;
        account.PendingOtpUntil = null;
    }

    private async Task<object> EnrollmentChallenge(Account account, bool requiresNewPassword, CancellationToken ct)
    {
        var enrollmentKey = administratorOtp.EnrollmentKey(account.PendingOtpKey!);
        return new { requiresNewPassword, requiresOtp = true, enrollmentKey,
            qrImage = await qr.CreateAsync(account.Login, enrollmentKey, ct) };
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var session = CurrentSession;
        await db.AccountSessions.Where(row => row.Id == session.Id && row.AccountId == session.AccountId)
            .ExecuteDeleteAsync(ct);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    [Authorize(Roles = "Admin"), HttpPost("employees/{employeeId:guid}/reset")]
    public async Task<IActionResult> ResetEmployee(Guid employeeId, [FromQuery] bool resetOtp, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var employee = await db.Employees.FindAsync([employeeId], ct);
        if (employee is null) return NotFound();
        if (employee.IsArchived) return Conflict(new { message = "Przywróć użytkownika z archiwum przed wydaniem nowych danych logowania." });
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var handoff = await accounts.PrepareEmployeeAsync(employee, ct, resetOtp);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("EMPLOYEE_CREDENTIAL_RESET", null, new { employeeId, resetOtp }, ct);
        await transaction.CommitAsync(ct);
        return Ok(handoff);
    }

    [Authorize(Roles = "Admin"), HttpPost("employees/{employeeId:guid}/renew-recovery")]
    public async Task<IActionResult> RenewRecovery(Guid employeeId, CancellationToken ct)
    {
        if (await db.Employees.AsNoTracking().AnyAsync(employee => employee.Id == employeeId && employee.IsArchived, ct))
            return Conflict(new { message = "Przywróć użytkownika z archiwum przed odnowieniem kodów." });
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var changed = await db.Accounts.Where(account => account.EmployeeId == employeeId)
            .ExecuteUpdateAsync(set => set.SetProperty(account => account.RecoveryHashes, "[]")
                .SetProperty(account => account.IssueRecoveryCodes, true)
                .SetProperty(account => account.SessionVersion, Guid.NewGuid()), ct);
        if (changed == 0) return NotFound(new { message = "Najpierw wydaj dane dostępowe." });
        await audit.WriteAsync("EMPLOYEE_RECOVERY_RENEW", null, new { employeeId }, ct);
        await transaction.CommitAsync(ct);
        return NoContent();
    }

    private void RecordAuthEvent(Account account, string operation)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            Operation = operation,
            Actor = account.EmployeeId is { } id ? $"employee:{id}" : "role:Admin",
            Details = "{}"
        });
    }

    private object UserSession() => new
    {
        name = User.Identity?.Name,
        serverNow = DateTimeOffset.UtcNow,
        CurrentSession.Login, CurrentSession.Alias, CurrentSession.IdleExpiresAt, CurrentSession.ExpiresAt, CurrentSession.OtpEnabled, CurrentSession.RequireOtp,
        role = User.IsInRole("Admin") ? "Admin" : "User",
        employeeId = User.FindFirstValue("employee_id")
    };
}
