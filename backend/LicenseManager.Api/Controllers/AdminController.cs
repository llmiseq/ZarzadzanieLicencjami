using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Globalization;
using System.Text;
using NpgsqlTypes;
using System.Text.Json;

namespace LicenseManager.Api.Controllers;

public sealed record EmployeeInput(string FirstName, string LastName, string Department, string Position, string Description, string ExtraFields, List<Guid>? TableIds, List<string>? Permissions = null, Dictionary<Guid, List<string>>? TableColumns = null, Guid? WorkgroupId = null);
public sealed record AuditEventDto(long Id, string? Actor, Guid? EmployeeId, string? Department, string Operation, string? TableName, string Details, DateTimeOffset CreatedAt);
public sealed record DocumentRetentionInput(Guid TableId, bool HasOverride, int? RetentionDays);
public sealed record BackupSettingsInput(bool Enabled, int IntervalHours, int RetentionCount);
public sealed record BackupRestoreInput(string ChallengeToken, string ConfirmationCode);
public sealed record BackupRestoreChallengeInput(string Purpose);
public sealed record BackupCompareInput(string BeforeFileName, string AfterFileName);
public sealed record PasswordResetDecisionInput(string Outcome, string Reason);

// Obsługuje katalog użytkowników, operacje administracyjne i dziennik zdarzeń.
[ApiController, Route("api/admin"), Authorize]
public sealed class AdminController(AppDbContext db, AuditService audit, IConfiguration config, DynamicTableService tables, EmployeeAccessService access, BackupArchiveService backupArchive, ILogger<AdminController> logger, AccountService accounts, ReportPdfRenderer renderer) : ControllerBase
{
    private void RequireAdmin() { if (!User.IsInRole("Admin")) throw new UnauthorizedAccessException("Wymagana rola Admin."); }
    private async Task<bool> HasBackupPermissionAsync(string permission, CancellationToken ct) => User.IsInRole("Admin") || await access.HasAsync(User, permission, ct);
    private Guid? EmployeeId => Guid.TryParse(User.FindFirst("employee_id")?.Value, out var id) ? id : null;

    [HttpGet("change-buffer")]
    public async Task<IActionResult> ChangeBuffer(CancellationToken ct)
    {
        var isAdmin = User.IsInRole("Admin");
        if (!isAdmin && !await access.HasAsync(User, "records.restore", ct)) return Forbid();
        var query = db.RecordChangeSnapshots.AsNoTracking().Where(item => item.ExpiresAt > DateTimeOffset.UtcNow).Where(item => db.ManagedTables.Any(table => table.Id == item.ManagedTableId && table.ArchivedAt == null));
        if (!isAdmin)
        {
            if (EmployeeId is not { } employeeId) return Forbid();
            var tableIds = tables.ActiveTablesFor(employeeId).Select(table => table.Id);
            query = query.Where(item => tableIds.Contains(item.ManagedTableId));
        }
        var snapshots = await query.OrderByDescending(item => item.CreatedAt).Take(500).Select(item => new { item.Id, item.ManagedTableId, item.TableName, item.RecordKey, item.Operation, item.CreatedAt, item.ExpiresAt, ValuesJson = isAdmin ? item.ValuesJson : null }).ToListAsync(ct);
        // Attachments stay keyed to the record through its recovery window; expose only
        // a count so users can confirm associated files and links are being preserved.
        var deletedKeys = snapshots.Where(item => item.Operation == "DELETE").ToList();
        var attachmentCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (deletedKeys.Count > 0)
        {
            var tableIds = deletedKeys.Select(item => item.ManagedTableId).Distinct().ToArray();
            var recordKeys = deletedKeys.Select(item => item.RecordKey).Distinct().ToArray();
            var counts = await db.RecordAttachments.AsNoTracking()
                .Where(item => tableIds.Contains(item.ManagedTableId) && recordKeys.Contains(item.RecordKey))
                .GroupBy(item => new { item.ManagedTableId, item.RecordKey })
                .Select(group => new { group.Key.ManagedTableId, group.Key.RecordKey, Count = group.Count() })
                .ToListAsync(ct);
            foreach (var count in counts) attachmentCounts[$"{count.ManagedTableId:N}:{count.RecordKey}"] = count.Count;
        }
        return Ok(snapshots.Select(item => new { item.Id, item.ManagedTableId, item.TableName, item.RecordKey, item.Operation, item.CreatedAt, item.ExpiresAt, item.ValuesJson,
            AttachmentCount = attachmentCounts.GetValueOrDefault($"{item.ManagedTableId:N}:{item.RecordKey}") }));
    }

    [HttpGet("change-buffer/{id:guid}/logs")]
    public async Task<IActionResult> ChangeBufferLogs(Guid id, CancellationToken ct)
    {
        var isAdmin = User.IsInRole("Admin");
        if (!isAdmin && !await access.HasAsync(User, "records.restore", ct)) return Forbid();
        var snapshot = await db.RecordChangeSnapshots.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id && item.ExpiresAt > DateTimeOffset.UtcNow, ct);
        if (snapshot is null) return NotFound(new { message = "Wpis bufora wygasł albo nie istnieje." });
        await tables.EnsureAccess(snapshot.ManagedTableId, EmployeeId, isAdmin, ct);
        var quotedKey = System.Text.Json.JsonSerializer.Serialize(snapshot.RecordKey);
        var raw = await db.AuditEvents.AsNoTracking()
            .Where(item => item.TableName == snapshot.TableName && item.Details.Contains("\"recordKey\":" + quotedKey))
            .OrderByDescending(item => item.CreatedAt).Take(100).ToListAsync(ct);
        var people = await LoadAuditEmployeesAsync(raw, ct);
        return Ok(raw.Select(item =>
        {
            var actorId = EmployeeIdFromActor(item.Actor);
            people.TryGetValue(actorId ?? Guid.Empty, out var person);
            return new { item.Id, item.CreatedAt, actor = person is null ? "Administrator" : $"{person.FirstName} {person.LastName}".Trim(), item.Operation, item.TableName, item.Details };
        }));
    }

    [HttpPost("change-buffer/{id:guid}/restore")]
    public async Task<IActionResult> RestoreBufferedChange(Guid id, CancellationToken ct)
    {
        var isAdmin = User.IsInRole("Admin");
        if (!isAdmin && !await access.HasAsync(User, "records.restore", ct)) return Forbid();
        RecordChangeSnapshot snapshot;
        string reversedOperation;
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // Serialize requests for the same snapshot. Once consumed, its old ID cannot run again.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "_lm_record_change_snapshots" WHERE "Id" = {id} FOR UPDATE""", ct);
            var entry = await db.RecordChangeSnapshots.SingleOrDefaultAsync(
                item => item.Id == id && item.ExpiresAt > DateTimeOffset.UtcNow, ct);
            if (entry is null) return NotFound(new { message = "Wpis bufora wygasł lub został już wykorzystany. Odśwież listę." });
            snapshot = entry;
            await tables.EnsureAccess(snapshot.ManagedTableId, EmployeeId, isAdmin, ct);

            using var document = JsonDocument.Parse(snapshot.ValuesJson);
            var values = document.RootElement;
            var tableId = snapshot.ManagedTableId;
            var key = snapshot.RecordKey;
            object reverseValues;

            switch (snapshot.Operation)
            {
                case "DELETE":
                    await tables.RestoreDeletedRecordAsync(tableId, values, ct);
                    reversedOperation = "RESTORE_UNDO";
                    reverseValues = values;
                    break;
                case "UPDATE":
                case "UPDATE_UNDO":
                {
                    var current = await tables.ReadByKeyAsync(tableId, key, null, true, ct, lockRow: true);
                    if (current.Items.FirstOrDefault() is not { } before)
                        return Conflict(new { message = "Rekord nie istnieje. Przywróć go przed cofnięciem modyfikacji." });
                    await tables.RestoreRecordValuesAsync(tableId, key, values.GetProperty("before"), ct);
                    var updated = await tables.ReadByKeyAsync(tableId, key, null, true, ct);
                    reversedOperation = snapshot.Operation == "UPDATE" ? "UPDATE_UNDO" : "UPDATE";
                    reverseValues = new { before, after = updated.Items.Single() };
                    break;
                }
                case "ARCHIVE":
                case "ARCHIVE_UNDO":
                {
                    var newKey = values.GetProperty("newRecordKey").GetString();
                    if (string.IsNullOrEmpty(newKey) || string.Equals(key, newKey, StringComparison.Ordinal))
                        throw new ArgumentException("Brak osobnego klucza rekordu utworzonego przy archiwizacji.");
                    var source = await tables.ReadByKeyAsync(tableId, key, null, true, ct, lockRow: true);
                    if (source.Items.FirstOrDefault() is not { } sourceRow)
                        return Conflict(new { message = "Nie znaleziono rekordu źródłowego archiwizacji." });
                    if (snapshot.Operation == "ARCHIVE")
                    {
                        var successor = await tables.ReadByKeyAsync(tableId, newKey, null, true, ct, lockRow: true);
                        if (successor.Items.FirstOrDefault() is not { } successorRow)
                            return Conflict(new { message = "Nie znaleziono rekordu utworzonego przy archiwizacji." });
                        await tables.DeleteRowAsync(tableId, newKey, ct);
                        await tables.RestoreRecordValuesAsync(tableId, key, values.GetProperty("before"), ct);
                        var restoredSource = await tables.ReadByKeyAsync(tableId, key, null, true, ct);
                        reversedOperation = "ARCHIVE_UNDO";
                        reverseValues = new { before = restoredSource.Items.Single(), archived = sourceRow, newRecordKey = newKey, newRecord = successorRow };
                    }
                    else
                    {
                        await tables.RestoreRecordValuesAsync(tableId, key, values.GetProperty("archived"), ct);
                        var successor = values.GetProperty("newRecord");
                        // Older snapshots may only contain the submitted fields and omit the generated key.
                        await tables.RestoreDeletedRecordAsync(tableId, successor, ct, newKey);
                        var archived = await tables.ReadByKeyAsync(tableId, key, null, true, ct);
                        var recreated = await tables.ReadByKeyAsync(tableId, newKey, null, true, ct);
                        reversedOperation = "ARCHIVE";
                        reverseValues = new { before = sourceRow, archived = archived.Items.Single(), newRecordKey = newKey, newRecord = recreated.Items.Single() };
                    }
                    break;
                }
                case "RESTORE_UNDO":
                {
                    var current = await tables.ReadByKeyAsync(tableId, key, null, true, ct, lockRow: true);
                    if (current.Items.FirstOrDefault() is not { } row)
                        return Conflict(new { message = "Odtworzony rekord już nie istnieje." });
                    await tables.DeleteRowAsync(tableId, key, ct);
                    reversedOperation = "DELETE";
                    reverseValues = row;
                    break;
                }
                default:
                    return BadRequest(new { message = "Ten typ operacji nie może zostać odtworzony." });
            }

            var settings = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(item => item.Id == 1, ct);
            var days = reversedOperation is "UPDATE" or "UPDATE_UNDO" ? settings?.ModificationBufferDays ?? 3 : settings?.DataBufferDays ?? 3;
            var now = DateTimeOffset.UtcNow;
            db.RecordChangeSnapshots.Add(new RecordChangeSnapshot
            {
                ManagedTableId = tableId, TableName = snapshot.TableName, RecordKey = key, Operation = reversedOperation,
                ValuesJson = JsonSerializer.Serialize(reverseValues),
                Actor = EmployeeId is { } employeeId ? $"employee:{employeeId}" : "Administrator",
                CreatedAt = now, ExpiresAt = now.AddDays(days)
            });
            db.RecordChangeSnapshots.Remove(snapshot);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException or JsonException or ArgumentException or FormatException or OverflowException or KeyNotFoundException or InvalidOperationException)
        {
            var sqlState = (ex as NpgsqlException ?? ex.InnerException as NpgsqlException)?.SqlState;
            logger.LogError(ex, "Recovery of buffer entry {SnapshotId} failed; SQL state {SqlState}.", id, sqlState);
            var message = sqlState switch
            {
                "23505" => "Przywrócenie koliduje z istniejącym kluczem lub inną unikalną wartością.",
                "23503" => "Nie można przywrócić rekordu, ponieważ baza wymaga zachowania powiązań z innymi rekordami.",
                "23502" => "Tabela wymaga wartości, których nie ma w zapisanej kopii.",
                "42P01" or "42703" => "Brakuje tabeli lub kolumny wymaganej do przywrócenia rekordu.",
                "40001" or "40P01" => "W tym samym czasie trwała inna zmiana danych. Spróbuj ponownie.",
                _ when ex is JsonException or ArgumentException or FormatException or OverflowException or KeyNotFoundException =>
                    "Zapis w buforze ma format niezgodny z aktualną strukturą tabeli.",
                _ => "Nie udało się przywrócić rekordu. Szczegóły zapisano w logu serwera."
            };
            return Conflict(new { message, sqlState, traceId = HttpContext.TraceIdentifier });
        }

        try
        {
            await audit.WriteAsync("ROW_BUFFER_RESTORE", snapshot.TableName, new { recordKey = snapshot.RecordKey, snapshot.Operation, reversedOperation }, ct);
            return Ok(new { restored = true, reversedOperation, auditRecorded = true });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Buffer entry {SnapshotId} was restored, but the audit event could not be saved.", id);
            return Ok(new { restored = true, reversedOperation, auditRecorded = false, warning = "Operację wykonano, ale nie zapisano wpisu w dzienniku zdarzeń." });
        }
    }

    [HttpGet("backups/settings"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> BackupSettings(CancellationToken ct)
    {
        var setting = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, ct);
        return Ok(new { enabled = setting?.AutomaticBackupsEnabled ?? true, intervalHours = setting?.BackupIntervalHours ?? 24, retentionCount = setting?.BackupRetentionCount ?? 7 });
    }

    [HttpPut("backups/settings"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveBackupSettings(BackupSettingsInput input, CancellationToken ct)
    {
        if (input.IntervalHours is < 1 or > 168 || input.RetentionCount is < 1 or > 100)
            return BadRequest(new { message = "Częstotliwość kopii może wynosić 1–168 godzin, a liczba przechowywanych kopii 1–100." });
        var setting = await db.ApplicationSettings.SingleOrDefaultAsync(value => value.Id == 1, ct);
        if (setting is null) { setting = new ApplicationSetting { Id = 1 }; db.ApplicationSettings.Add(setting); }
        setting.AutomaticBackupsEnabled = input.Enabled; setting.BackupIntervalHours = input.IntervalHours; setting.BackupRetentionCount = input.RetentionCount;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("BACKUP_SETTINGS_UPDATE", null, input, ct);
        return NoContent();
    }

    [HttpGet("backups")]
    public async Task<IActionResult> Backups(CancellationToken ct)
    {
        if (!await HasBackupPermissionAsync("backups.preview", ct) && !await HasBackupPermissionAsync("backups.download", ct) && !await HasBackupPermissionAsync("backups.restore.saved", ct) && !await HasBackupPermissionAsync("backups.restore.upload", ct)) return Forbid();
        return Ok(await backupArchive.ListValidatedAsync(ct));
    }

    [HttpPost("backups/create"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateBackup(CancellationToken ct)
    {
        try
        {
            var fileName = await backupArchive.CreateAsync(ct: ct);
            var settings = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, ct);
            backupArchive.Prune(settings?.BackupRetentionCount ?? 7);
            await audit.WriteAsync("BACKUP_CREATE", null, new { fileName }, ct);
            return Ok(new { fileName });
        }
        catch (BackupArchiveException ex) { return StatusCode(ex.StatusCode, new { message = ex.Message }); }
    }

    [HttpGet("backups/{fileName}/download")]
    public async Task<IActionResult> DownloadBackup(string fileName, CancellationToken ct)
    {
        if (!await HasBackupPermissionAsync("backups.download", ct)) return Forbid();
        try
        {
            var path = backupArchive.Resolve(fileName);
            await backupArchive.ValidateAsync(path, ct);
            return PhysicalFile(path, "application/octet-stream", Path.GetFileName(path));
        }
        catch (FileNotFoundException) { return NotFound(new { message = "Nie znaleziono wskazanej kopii." }); }
        catch (BackupArchiveException ex) { return StatusCode(ex.StatusCode, new { message = ex.Message }); }
    }

    [HttpPost("backups/{fileName}/preview")]
    public async Task<IActionResult> OpenBackupPreview(string fileName, CancellationToken ct)
    {
        if (!await HasBackupPermissionAsync("backups.preview", ct)) return Forbid();
        try { return Ok(await backupArchive.OpenPreviewAsync(fileName, ct)); }
        catch (FileNotFoundException) { return NotFound(new { message = "Nie znaleziono wskazanej kopii." }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (BackupArchiveException ex) { return StatusCode(ex.StatusCode, new { message = ex.Message }); }
    }

    [HttpPost("backups/compare")]
    public async Task<IActionResult> CompareBackups(BackupCompareInput input, CancellationToken ct)
    {
        if (!await HasBackupPermissionAsync("backups.preview", ct)) return Forbid();
        try
        {
            var comparison = await backupArchive.CompareAsync(input.BeforeFileName, input.AfterFileName, ct);
            await audit.WriteAsync("BACKUP_COMPARE", null, new { before = input.BeforeFileName, after = input.AfterFileName }, ct);
            return Ok(comparison);
        }
        catch (FileNotFoundException) { return NotFound(new { message = "Nie znaleziono jednej z wybranych kopii." }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (BackupArchiveException ex) { return StatusCode(ex.StatusCode, new { message = ex.Message }); }
    }

    [HttpGet("backups/preview/{token}/table")]
    public async Task<IActionResult> BackupPreviewTable(string token, [FromQuery] string schema, [FromQuery] string table, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, [FromQuery] string confirmation = "", CancellationToken ct = default)
    {
        if (!await HasBackupPermissionAsync("backups.preview", ct)) return Forbid();
        try { return Ok(await backupArchive.ReadPreviewPageAsync(token, schema, table, page, pageSize, confirmation, ct)); }
        catch (UnauthorizedAccessException ex) { return StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpDelete("backups/preview/{token}")]
    public async Task<IActionResult> CloseBackupPreview(string token, CancellationToken ct)
    {
        if (!await HasBackupPermissionAsync("backups.preview", ct)) return Forbid();
        await backupArchive.ClosePreviewAsync(token, ct);
        return NoContent();
    }

    [HttpPost("backups/restore/challenge")]
    public async Task<IActionResult> CreateBackupRestoreChallenge(BackupRestoreChallengeInput input, CancellationToken ct)
    {
        var permission = input.Purpose switch { "upload" => "backups.restore.upload", "saved" => "backups.restore.saved", _ => null };
        if (permission is null) return BadRequest(new { message = "Nieprawidłowy rodzaj odtwarzania kopii." });
        if (!await HasBackupPermissionAsync(permission, ct)) return Forbid();
        return Ok(backupArchive.CreateRestoreChallenge(input.Purpose));
    }

    [HttpPost("backups/{fileName}/restore")]
    public async Task<IActionResult> RestoreStoredBackup(string fileName, BackupRestoreInput input, CancellationToken ct)
    {
        if (!await HasBackupPermissionAsync("backups.restore.saved", ct)) return Forbid();
        if (!backupArchive.ConsumeRestoreChallenge(input.ChallengeToken, input.ConfirmationCode, "saved")) return BadRequest(new { message = "Kod potwierdzający jest nieprawidłowy, wygasł albo został już użyty. Wygeneruj nowy kod." });
        try
        {
            var path = backupArchive.Resolve(fileName);
            await backupArchive.RestoreAsync(path, ct);
            await audit.WriteAsync("BACKUP_RESTORE_SAVED", null, new { fileName }, ct);
            return NoContent();
        }
        catch (FileNotFoundException) { return NotFound(new { message = "Nie znaleziono wskazanej kopii." }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (BackupArchiveException ex) { return StatusCode(ex.StatusCode, new { message = ex.Message }); }
    }

    [HttpPost("backups/restore"), RequestSizeLimit(536870912)]
    public async Task<IActionResult> RestoreBackup([FromForm] IFormFile file, [FromForm] string challengeToken, [FromForm] string confirmationCode, CancellationToken ct)
    {
        if (!await HasBackupPermissionAsync("backups.restore.upload", ct)) return Forbid();
        if (!backupArchive.ConsumeRestoreChallenge(challengeToken, confirmationCode, "upload")) return BadRequest(new { message = "Kod potwierdzający jest nieprawidłowy, wygasł albo został już użyty. Wygeneruj nowy kod." });
        if (file is null || file.Length is <= 0 or > 536870912) return BadRequest(new { message = "Wybierz prawidłowy plik kopii o rozmiarze do 512 MB." });
        var tempPath = Path.Combine(Path.GetTempPath(), $"zl-import-{Guid.NewGuid():N}.dump");
        try
        {
            await using (var stream = System.IO.File.Create(tempPath)) await file.CopyToAsync(stream, ct);
            await backupArchive.RequireRetainedArchiveAsync(tempPath, ct);
            await backupArchive.RestoreAsync(tempPath, ct);
            await audit.WriteAsync("BACKUP_RESTORE", null, new { uploadedFile = Path.GetFileName(file.FileName) }, ct);
            return NoContent();
        }
        catch (BackupArchiveException ex) { return StatusCode(ex.StatusCode, new { message = ex.Message }); }
        finally { if (System.IO.File.Exists(tempPath)) System.IO.File.Delete(tempPath); }
    }
    [HttpGet("employees"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Employees(CancellationToken ct)
    {
        var employees = await db.Employees.Include(employee => employee.Grants).AsNoTracking().Where(employee => !employee.IsArchived)
            .OrderBy(employee => employee.LastName).ToListAsync(ct);
        var logins = await db.Accounts.AsNoTracking().Where(account => account.EmployeeId.HasValue)
            .Select(account => new { account.EmployeeId, account.Login, OtpEnabled = account.OtpProtectedKey != null && account.LastOtpStep >= 0 })
            .ToDictionaryAsync(item => item.EmployeeId!.Value, ct);
        var groups = await db.Workgroups.AsNoTracking().ToDictionaryAsync(group => group.Id, group => group.Name, ct);
        return Ok(employees.Select(employee => new
        {
            employee.Id, employee.FirstName, employee.LastName, employee.Department, employee.Position,
            employee.Description, employee.ExtraFields, employee.PermissionsJson, employee.WorkgroupId, employee.Grants,
            workgroupName = employee.WorkgroupId is { } groupId ? groups.GetValueOrDefault(groupId) : null,
            login = logins.GetValueOrDefault(employee.Id)?.Login,
            otpEnabled = logins.GetValueOrDefault(employee.Id)?.OtpEnabled ?? false
        }));
    }

    [HttpGet("employees/archive"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> ArchivedEmployees(CancellationToken ct)
    {
        if (await db.ApplicationSettings.AnyAsync(settings => settings.Id == 1 && !settings.EmployeeArchiveEnabled, ct)) return Ok(Array.Empty<object>());
        var employees = await db.Employees.Include(employee => employee.Grants).AsNoTracking()
            .Where(employee => employee.IsArchived).OrderByDescending(employee => employee.ArchivedAt).ToListAsync(ct);
        var logins = await db.Accounts.AsNoTracking().Where(account => account.EmployeeId.HasValue)
            .Select(account => new { account.EmployeeId, account.Login })
            .ToDictionaryAsync(item => item.EmployeeId!.Value, item => item.Login, ct);
        return Ok(employees.Select(employee => new { employee.Id, employee.FirstName, employee.LastName, employee.Department,
            employee.Position, employee.Description, employee.ExtraFields, employee.PermissionsJson, employee.WorkgroupId, employee.Grants,
            employee.ArchivedAt, employee.ArchivedBy, login = logins.GetValueOrDefault(employee.Id) }));
    }

    [HttpGet("password-reset-requests"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> PasswordResetRequests(CancellationToken ct, [FromQuery] Guid? groupId = null)
    {
        if (await db.ApplicationSettings.AnyAsync(settings => settings.Id == 1 && !settings.PasswordResetRequestsEnabled, ct)) return Ok(Array.Empty<object>());
        var query = db.PasswordResetRequests.AsNoTracking().Where(request => request.ResolvedAt == null);
        if (groupId.HasValue)
            query = query.Where(request => db.Accounts.Any(account => account.Id == request.AccountId &&
                db.Employees.Any(employee => employee.Id == account.EmployeeId && employee.WorkgroupId == groupId)));
        var requests = await query
            .OrderByDescending(request => request.CreatedAt)
            .Take(100)
            .ToListAsync(ct);
        if (requests.Count == 0) return Ok(Array.Empty<object>());

        var accountIds = requests.Select(request => request.AccountId).Distinct().ToArray();
        var accounts = await db.Accounts.AsNoTracking().Where(account => accountIds.Contains(account.Id))
            .Select(account => new { account.Id, account.EmployeeId })
            .ToDictionaryAsync(account => account.Id, ct);
        var employeeIds = accounts.Values.Where(account => account.EmployeeId.HasValue)
            .Select(account => account.EmployeeId!.Value).Distinct().ToArray();
        var employees = await db.Employees.AsNoTracking().Where(employee => employeeIds.Contains(employee.Id))
            .Select(employee => new { employee.Id, employee.FirstName, employee.LastName })
            .ToDictionaryAsync(employee => employee.Id, ct);

        return Ok(requests.Select(request =>
        {
            accounts.TryGetValue(request.AccountId, out var account);
            var employeeId = account?.EmployeeId;
            employees.TryGetValue(employeeId ?? Guid.Empty, out var employee);
            return new { request.Id, request.Login, request.CreatedAt, employeeId,
                employeeName = employee is null ? "Konto administratora" : $"{employee.FirstName} {employee.LastName}".Trim() };
        }));
    }

    [HttpGet("password-reset-requests/history"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> PasswordResetRequestHistory(CancellationToken ct)
    {
        if (await db.ApplicationSettings.AnyAsync(settings => settings.Id == 1 && !settings.PasswordResetRequestsEnabled, ct)) return Ok(Array.Empty<object>());
        var requests = await db.PasswordResetRequests.AsNoTracking()
            .Where(request => request.ResolvedAt != null)
            .OrderByDescending(request => request.ResolvedAt)
            .Take(500)
            .ToListAsync(ct);
        if (requests.Count == 0) return Ok(Array.Empty<object>());

        var accountIds = requests.Select(request => request.AccountId).Distinct().ToArray();
        var accounts = await db.Accounts.AsNoTracking().Where(account => accountIds.Contains(account.Id))
            .Select(account => new { account.Id, account.EmployeeId })
            .ToDictionaryAsync(account => account.Id, ct);
        var employeeIds = accounts.Values.Where(account => account.EmployeeId.HasValue)
            .Select(account => account.EmployeeId!.Value).Distinct().ToArray();
        var employees = await db.Employees.AsNoTracking().Where(employee => employeeIds.Contains(employee.Id))
            .Select(employee => new { employee.Id, employee.FirstName, employee.LastName })
            .ToDictionaryAsync(employee => employee.Id, ct);

        return Ok(requests.Select(request =>
        {
            accounts.TryGetValue(request.AccountId, out var account);
            var employeeId = account?.EmployeeId;
            employees.TryGetValue(employeeId ?? Guid.Empty, out var employee);
            return new { request.Id, request.Login, request.CreatedAt, employeeId,
                employeeName = employee is null ? "Konto administratora" : $"{employee.FirstName} {employee.LastName}".Trim(),
                request.Outcome, request.ResolutionReason, request.ResolvedAt, request.ResolvedBy };
        }));
    }

    [HttpPost("password-reset-requests/{id:guid}/resolve"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> ResolvePasswordResetRequest(Guid id, PasswordResetDecisionInput input, CancellationToken ct)
    {
        if (await db.ApplicationSettings.AnyAsync(settings => settings.Id == 1 && !settings.PasswordResetRequestsEnabled, ct)) return NotFound();
        var outcome = input.Outcome?.Trim();
        var reason = input.Reason?.Trim();
        if (outcome is not ("handled" or "rejected") || string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
            return BadRequest(new { message = "Wybierz decyzję i podaj jej powód (do 1000 znaków)." });
        var request = await db.PasswordResetRequests.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (request is null) return NotFound();
        if (request.ResolvedAt is null)
        {
            request.ResolvedAt = DateTimeOffset.UtcNow;
            request.ResolvedBy = User.Identity?.Name;
            request.Outcome = outcome;
            request.ResolutionReason = reason;
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(outcome == "handled" ? "PASSWORD_RESET_REQUEST_HANDLED" : "PASSWORD_RESET_REQUEST_REJECTED",
                null, new { request.Id, request.AccountId, request.Login, request.Outcome, request.ResolutionReason }, ct);
            await transaction.CommitAsync(ct);
        }
        return NoContent();
    }

    [HttpPost("employees/{id:guid}/archive"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> ArchiveEmployee(Guid id, CancellationToken ct)
    {
        if (await db.ApplicationSettings.AnyAsync(settings => settings.Id == 1 && !settings.EmployeeArchiveEnabled, ct)) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var employee = await db.Employees.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (employee is null) return NotFound();
        if (employee.IsArchived) return NoContent();
        employee.IsArchived = true;
        employee.ArchivedAt = DateTimeOffset.UtcNow;
        employee.ArchivedBy = User.Identity?.Name;
        await db.Accounts.Where(account => account.EmployeeId == id)
            .ExecuteUpdateAsync(update => update.SetProperty(account => account.SessionVersion, Guid.NewGuid()), ct);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("EMPLOYEE_ARCHIVE", null, new { employee.Id, employee.FirstName, employee.LastName }, ct);
        await transaction.CommitAsync(ct);
        return NoContent();
    }

    [HttpPost("employees/{id:guid}/restore"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> RestoreEmployee(Guid id, CancellationToken ct)
    {
        if (await db.ApplicationSettings.AnyAsync(settings => settings.Id == 1 && !settings.EmployeeArchiveEnabled, ct)) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var employee = await db.Employees.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (employee is null) return NotFound();
        if (!employee.IsArchived) return NoContent();
        employee.IsArchived = false;
        employee.ArchivedAt = null;
        employee.ArchivedBy = null;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("EMPLOYEE_RESTORE", null, new { employee.Id, employee.FirstName, employee.LastName }, ct);
        await transaction.CommitAsync(ct);
        return NoContent();
    }

    [HttpPost("employees"), Authorize(Roles = "Admin")] public async Task<IActionResult> CreateEmployee(EmployeeInput input, CancellationToken ct)
    {
        var accountLimit = await db.ApplicationSettings.AsNoTracking().Where(settings => settings.Id == 1).Select(settings => settings.SupportMaxAccounts).SingleOrDefaultAsync(ct);
        if (accountLimit is int limit && await db.Accounts.CountAsync(account => account.EmployeeId.HasValue && db.Employees.Any(employee => employee.Id == account.EmployeeId && !employee.IsArchived), ct) >= limit)
            return Conflict(new { message = $"Osiągnięto limit {limit} kont użytkowników ustawiony przez administratora." });
        input = TrimEmployeeProfile(input);
        if (EmployeeProfileError(input) is { } profileError) return BadRequest(new { message = profileError });
        if (input.WorkgroupId is { } groupId && !await db.Workgroups.AnyAsync(group => group.Id == groupId, ct))
            return BadRequest(new { message = "Wybrana grupa już nie istnieje." });
        var tableIds = (input.TableIds ?? []).Distinct().ToList();
        if (await db.ManagedTables.CountAsync(table => tableIds.Contains(table.Id) && table.ArchivedAt == null, ct) != tableIds.Count)
            return BadRequest(new { message = "Jedna z wybranych tabel jest niedostępna. Odśwież listę i sprawdź przydziały." });
        var permissions = CleanPermissions(input.Permissions);
        var employee = new Employee { Id = Guid.NewGuid(), FirstName = input.FirstName, LastName = input.LastName, Department = input.Department, Position = input.Position, Description = input.Description, ExtraFields = input.ExtraFields, WorkgroupId = input.WorkgroupId, PermissionsJson = System.Text.Json.JsonSerializer.Serialize(permissions) };
        var columnAccess = await ValidateTableColumnAccess(tableIds, input.TableColumns, permissions.Any(permission => permission is "records.edit" or "records.archive"), ct);
        foreach (var tableId in tableIds) employee.Grants.Add(new TableGrant { EmployeeId = employee.Id, ManagedTableId = tableId, ColumnsJson = columnAccess.GetValueOrDefault(tableId) });
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Employees.Add(employee);
        var handoff = await accounts.PrepareEmployeeAsync(employee, ct);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("EMPLOYEE_CREATE", null, new { employee.Id, tableIds, employee.WorkgroupId }, ct);
        await transaction.CommitAsync(ct);
        return Ok(new { employee.Id, handoff });
    }
    [HttpPut("employees/{id:guid}"), Authorize(Roles = "Admin")] public async Task<IActionResult> UpdateEmployee(Guid id, EmployeeInput input, CancellationToken ct)
    {
        input = TrimEmployeeProfile(input);
        if (EmployeeProfileError(input) is { } profileError) return BadRequest(new { message = profileError });
        var employee = await db.Employees.Include(e => e.Grants).SingleOrDefaultAsync(e => e.Id == id, ct);
        if (employee is null) return NotFound();
        if (input.WorkgroupId is { } groupId && !await db.Workgroups.AnyAsync(group => group.Id == groupId, ct))
            return BadRequest(new { message = "Wybrana grupa już nie istnieje." });
        var tableIds = (input.TableIds ?? []).Distinct().ToList();
        // Dotychczasowy grant zostaje na koncie na wypadek przywrócenia tabeli z archiwum.
        var existingTableIds = employee.Grants.Select(grant => grant.ManagedTableId).ToList();
        var validTableCount = await db.ManagedTables.CountAsync(table =>
            tableIds.Contains(table.Id) && (table.ArchivedAt == null || existingTableIds.Contains(table.Id)), ct);
        if (validTableCount != tableIds.Count)
            return BadRequest(new { message = "Jedna z wybranych tabel jest niedostępna. Odśwież listę i sprawdź przydziały." });
        var previousWorkgroupId = employee.WorkgroupId;
        employee.WorkgroupId = input.WorkgroupId;
        employee.FirstName = input.FirstName; employee.LastName = input.LastName; employee.Department = input.Department; employee.Position = input.Position; employee.Description = input.Description; employee.ExtraFields = input.ExtraFields;
        var permissions = CleanPermissions(input.Permissions);
        employee.PermissionsJson = System.Text.Json.JsonSerializer.Serialize(permissions);
        var columnAccess = await ValidateTableColumnAccess(tableIds, input.TableColumns, permissions.Any(permission => permission is "records.edit" or "records.archive"), ct);
        var requestedIds = tableIds.ToHashSet();
        var removedGrants = employee.Grants.Where(g => !requestedIds.Contains(g.ManagedTableId)).ToList();
        db.TableGrants.RemoveRange(removedGrants);
        foreach (var grant in removedGrants) employee.Grants.Remove(grant);
        foreach (var tableId in requestedIds)
        {
            var grant = employee.Grants.SingleOrDefault(g => g.ManagedTableId == tableId);
            if (grant is null) employee.Grants.Add(new TableGrant { EmployeeId = employee.Id, ManagedTableId = tableId, ColumnsJson = columnAccess.GetValueOrDefault(tableId) });
            else grant.ColumnsJson = columnAccess.GetValueOrDefault(tableId);
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (previousWorkgroupId != employee.WorkgroupId)
        {
            // Sesja po ponownym logowaniu pobierze widoczność modułów nowej grupy.
            await db.Accounts.Where(account => account.EmployeeId == id)
                .ExecuteUpdateAsync(update => update.SetProperty(account => account.SessionVersion, Guid.NewGuid()), ct);
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("EMPLOYEE_ACCESS_CHANGE", null,
            new { employee.Id, tableIds, previousWorkgroupId, employee.WorkgroupId }, ct);
        await transaction.CommitAsync(ct);
        return NoContent();
    }
    [HttpDelete("employees/{id:guid}"), Authorize(Roles = "Admin")]
    public Task<IActionResult> DeleteEmployee(Guid id, CancellationToken ct) => ArchiveEmployee(id, ct);

    // Trwałe usunięcie jest osobną operacją. Starsza trasa DELETE nadal archiwizuje konto.
    [HttpDelete("employees/{id:guid}/permanent"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> PermanentlyDeleteEmployee(Guid id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var employee = await db.Employees.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (employee is null) return NotFound();
        var account = await db.Accounts.SingleOrDefaultAsync(item => item.EmployeeId == id, ct);
        if (account is not null) db.Accounts.Remove(account);
        db.Employees.Remove(employee);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("EMPLOYEE_PERMANENT_DELETE", null, new { employee.Id, employee.FirstName, employee.LastName }, ct);
        await transaction.CommitAsync(ct);
        return NoContent();
    }

    [HttpGet("audit")] public async Task<IActionResult> Audit([FromQuery] int page = 1, [FromQuery] int pageSize = 100, CancellationToken ct = default)
    {
        if (!await access.HasAsync(User, "archive.logs", ct)) return Forbid();
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 500);
        var events = db.AuditEvents.AsNoTracking().OrderByDescending(e => e.CreatedAt);
        var pageItems = await events.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var employees = await LoadAuditEmployeesAsync(pageItems, ct);
        var items = pageItems.Select(e =>
        {
            var employeeId = EmployeeIdFromActor(e.Actor);
            employees.TryGetValue(employeeId ?? Guid.Empty, out var employee);
            return new AuditEventDto(e.Id, employee is null ? "Administrator" : $"{employee.FirstName} {employee.LastName}".Trim(), employeeId, employee?.Department, e.Operation, e.TableName, e.Details, e.CreatedAt);
        }).ToList();
        return Ok(new { items, total = await events.LongCountAsync(ct) });
    }

    [HttpGet("audit/simulate/{employeeId:guid}")]
    public async Task<IActionResult> SimulateAccess(Guid employeeId, CancellationToken ct)
    {
        RequireAdmin();
        var person = await db.Employees.Include(employee => employee.Grants).AsNoTracking().SingleOrDefaultAsync(employee => employee.Id == employeeId, ct);
        if (person is null) return NotFound(new { message = "Nie znaleziono pracownika z tego zdarzenia." });
        var grantedTables = await tables.ActiveTablesFor(person.Id).Include(table => table.Columns).OrderBy(table => table.Name).ToListAsync(ct);
        var visible = new List<object>();
        foreach (var table in grantedTables)
        {
            var setting = await db.TableViewSettings.AsNoTracking().SingleOrDefaultAsync(value => value.ManagedTableId == table.Id, ct);
            var inferredActive = table.Columns.FirstOrDefault(column => column.DataType == "BOOLEAN" &&
                new[] { "czy_aktualne", "is_current", "active", "is_active", "aktywne" }.Contains(column.Name, StringComparer.OrdinalIgnoreCase));
            var activeColumn = setting?.ActiveColumnName ?? inferredActive?.Name;
            var activeByDefault = setting?.ActiveOnlyByDefault ?? (inferredActive is not null);
            List<FilterInput>? defaultFilters = activeByDefault && activeColumn is not null
                ? [new FilterInput(activeColumn, "systemActive", "true")]
                : null;
            var result = await tables.ReadFilteredAsync(table.Id, employeeId, false, 1, 5, null, null, false, defaultFilters, "AND", ct);
            var allowedNames = setting is null || string.IsNullOrWhiteSpace(setting.VisibleColumnsJson)
                ? table.Columns.OrderBy(column => column.Position).Select(column => column.Name).ToHashSet(StringComparer.Ordinal)
                : (System.Text.Json.JsonSerializer.Deserialize<string[]>(setting.VisibleColumnsJson) ?? []).ToHashSet(StringComparer.Ordinal);
            var grant = person.Grants.SingleOrDefault(value => value.ManagedTableId == table.Id);
            if (!string.IsNullOrWhiteSpace(grant?.ColumnsJson))
            {
                var columnGrant = System.Text.Json.JsonSerializer.Deserialize<string[]>(grant.ColumnsJson) ?? [];
                allowedNames.IntersectWith(columnGrant);
            }
            var columns = table.Columns.Where(column => allowedNames.Contains(column.Name)).OrderBy(column => column.Position).Select(column => column.Name).ToList();
            visible.Add(new { tableId = table.Id, tableName = table.Name, total = result.Total, columns, rows = result.Items.Select(row => row.Where(pair => allowedNames.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value)).ToList() });
        }
        var permissions = await access.CurrentForEmployeeAsync(person.Id, ct);
        await audit.WriteAsync("ACCESS_SIMULATION", null, new { employeeId, tableCount = visible.Count }, ct);
        return Ok(new { employee = $"{person.FirstName} {person.LastName}".Trim(), employeeId, department = person.Department, permissions, note = "Pokazano bieżące uprawnienia, domyślne filtry i przykładowe dane. Historia dawnych przydziałów nie jest wersjonowana.", tables = visible });
    }

    [HttpGet("audit/preview")]
    public async Task<IActionResult> AuditPreview([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? employeeId, [FromQuery] string? search, [FromQuery] string? operation, [FromQuery] string? tableName, [FromQuery] string sortBy = "createdAt", [FromQuery] bool descending = true, CancellationToken ct = default)
    {
        if (!await access.HasAsync(User, "archive.logs", ct)) return Forbid();
        if (search?.Length > 200 || operation?.Length > 80 || tableName?.Length > 100) return BadRequest(new { message = "Wartości filtrów są zbyt długie." });
        if (sortBy is not ("createdAt" or "actor" or "operation" or "tableName")) return BadRequest(new { message = "Nieobsługiwane sortowanie dziennika." });
        if (from.HasValue && to.HasValue && from.Value > to.Value) return BadRequest(new { message = "Data początkowa nie może być późniejsza od końcowej." });
        var query = await QueryAuditAsync(from, to, employeeId, search, operation, tableName, ct);
        var ordered = (sortBy, descending) switch
        {
            ("actor", true) => query.OrderByDescending(item => item.Actor),
            ("actor", false) => query.OrderBy(item => item.Actor),
            ("operation", true) => query.OrderByDescending(item => item.Operation),
            ("operation", false) => query.OrderBy(item => item.Operation),
            ("tableName", true) => query.OrderByDescending(item => item.TableName),
            ("tableName", false) => query.OrderBy(item => item.TableName),
            (_, false) => query.OrderBy(item => item.CreatedAt),
            _ => query.OrderByDescending(item => item.CreatedAt)
        };
        var rows = await ordered.ThenByDescending(item => item.Id).Take(500).ToListAsync(ct);
        var people = await LoadAuditEmployeesAsync(rows, ct);
        return Ok(rows.Select(item =>
        {
            var id = EmployeeIdFromActor(item.Actor);
            people.TryGetValue(id ?? Guid.Empty, out var person);
            return new { item.Id, item.CreatedAt, employeeId = id, actor = person is null ? "Administrator" : $"{person.FirstName} {person.LastName}".Trim(), department = person?.Department, item.Operation, item.TableName, item.Details };
        }));
    }

    [HttpGet("audit/export")]
    public async Task<IActionResult> ExportAudit([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? employeeId, [FromQuery] string? search, [FromQuery] string? operation, [FromQuery] string? tableName, CancellationToken ct)
    {
        if (!await access.HasAsync(User, "archive.logs", ct)) return Forbid();
        if (search?.Length > 200 || operation?.Length > 80 || tableName?.Length > 100) return BadRequest(new { message = "Wartości filtrów są zbyt długie." });
        if (from.HasValue && to.HasValue && from.Value > to.Value) return BadRequest(new { message = "Data początkowa nie może być późniejsza od końcowej." });
        var events = await QueryAuditAsync(from, to, employeeId, search, operation, tableName, ct);
        var rows = await events.OrderBy(e => e.CreatedAt).Take(100_001).ToListAsync(ct);
        if (rows.Count > 100_000) return BadRequest(new { message = "Eksport przekracza 100 000 wpisów. Zawęź zakres dat." });
        var employees = await LoadAuditEmployeesAsync(rows, ct);
        static string Csv(string? value)
        {
            var text = value ?? "";
            var first = text.AsSpan().TrimStart();
            if (first.Length > 0 && "=+-@\t\r".Contains(first[0])) text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
        var csv = new StringBuilder();
        csv.AppendLine("Data UTC,Operator,UUID użytkownika,Dział,Operacja,Tabela,Szczegóły");
        foreach (var item in rows)
        {
            var id = EmployeeIdFromActor(item.Actor);
            employees.TryGetValue(id ?? Guid.Empty, out var employee);
            var actor = employee is null ? "Administrator" : $"{employee.FirstName} {employee.LastName}".Trim();
            csv.AppendLine(string.Join(",", new[]
            {
                Csv(item.CreatedAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)), Csv(actor),
                Csv(id?.ToString()), Csv(employee?.Department), Csv(item.Operation), Csv(item.TableName), Csv(item.Details)
            }));
        }
        await audit.WriteAsync("AUDIT_EXPORT", null, new { count = rows.Count, from, to, employeeId, search }, ct);
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "dziennik-zdarzen.csv");
    }

    [HttpGet("audit/export/pdf")]
    public async Task<IActionResult> ExportAuditPdf([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? employeeId, [FromQuery] string? search, [FromQuery] string? operation, [FromQuery] string? tableName, CancellationToken ct)
    {
        if (!await access.HasAsync(User, "archive.logs", ct)) return Forbid();
        if (search?.Length > 200 || operation?.Length > 80 || tableName?.Length > 100) return BadRequest(new { message = "Wartości filtrów są zbyt długie." });
        if (from.HasValue && to.HasValue && from.Value > to.Value) return BadRequest(new { message = "Data początkowa nie może być późniejsza od końcowej." });
        var query = await QueryAuditAsync(from, to, employeeId, search, operation, tableName, ct);
        var events = await query.OrderBy(item => item.CreatedAt).Take(10_001).ToListAsync(ct);
        if (events.Count > 10_000) return BadRequest(new { message = "Raport PDF przekracza 10 000 zdarzeń. Zawęź daty lub wyszukaj wykonawcę." });
        var people = await LoadAuditEmployeesAsync(events, ct);
        var headers = new[] { "Data i godzina UTC", "Użytkownik", "UUID użytkownika", "Dział", "Czynność", "Tabela", "Szczegóły" };
        var rows = events.Select(item =>
        {
            var id = EmployeeIdFromActor(item.Actor);
            people.TryGetValue(id ?? Guid.Empty, out var person);
            return new[] { item.CreatedAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture), person is null ? "Administrator" : $"{person.FirstName} {person.LastName}".Trim(), id?.ToString() ?? "–", person?.Department ?? "–", item.Operation, item.TableName ?? "Aplikacja", item.Details.Length > 3000 ? item.Details[..3000] + "…" : item.Details };
        }).ToList();
        var idDocument = Guid.NewGuid();
        var created = DateTime.UtcNow;
        var signature = "LM-" + idDocument.ToString("N");
        Guid? currentEmployeeId = Guid.TryParse(User.FindFirst("employee_id")?.Value, out var parsedEmployeeId) ? parsedEmployeeId : null;
        var currentEmployee = currentEmployeeId is { } userId ? await db.Employees.AsNoTracking().SingleOrDefaultAsync(person => person.Id == userId, ct) : null;
        var settings = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, ct);
        var timeZoneId = settings?.TimeZoneId ?? "Europe/Warsaw";
        TimeZoneInfo reportZone;
        try { reportZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { reportZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw"); timeZoneId = "Europe/Warsaw"; }
        var nowUtc = DateTimeOffset.UtcNow;
        var snapshot = new { title = "Dziennik zdarzeń" + (from.HasValue || to.HasValue ? $" · {from?.ToString("dd.MM.yyyy") ?? "od początku"} – {to?.ToString("dd.MM.yyyy") ?? "teraz"}" : ""), source = "Dziennik zdarzeń bezpieczeństwa", signature, date = nowUtc.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture), localDate = TimeZoneInfo.ConvertTime(nowUtc, reportZone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture), timeZoneId, employee = currentEmployee is null ? "Administrator" : $"{currentEmployee.FirstName} {currentEmployee.LastName}".Trim(), department = currentEmployee?.Department ?? "", orientation = "landscape", paper = "A4", showHeaders = true, headers, rows, resources = Array.Empty<object>() };
        var bytes = await renderer.RenderAsync(snapshot, ct);
        await using var connection = new NpgsqlConnection(config.GetConnectionString("Default"));
        await connection.OpenAsync(ct);
        await using var insert = new NpgsqlCommand("INSERT INTO _lm_reports(id,created,title,sources,employee,pdf) VALUES (@id,@created,@title,@sources,@employee,@pdf)", connection);
        insert.Parameters.AddWithValue("id", idDocument);
        insert.Parameters.AddWithValue("created", created);
        insert.Parameters.AddWithValue("title", snapshot.title);
        insert.Parameters.AddWithValue("sources", Array.Empty<Guid>());
        insert.Parameters.AddWithValue("employee", NpgsqlDbType.Uuid, (object?)currentEmployeeId ?? DBNull.Value);
        insert.Parameters.AddWithValue("pdf", bytes);
        await insert.ExecuteNonQueryAsync(ct);
        await audit.WriteAsync("AUDIT_PDF_EXPORT", null, new { count = events.Count, from, to, employeeId, search, idDocument }, ct);
        return File(bytes, "application/pdf", signature + ".pdf");
    }

    [HttpGet("documents")]
    public async Task<IActionResult> Documents(CancellationToken ct)
    {
        var canReadDocuments = await access.HasAsync(User, "archive.documents.preview", ct)
            || await access.HasAsync(User, "archive.documents.download", ct)
            || await access.HasAsync(User, "archive.documents", ct);
        var canReadLogs = await access.HasAsync(User, "archive.logs", ct);
        if (!canReadDocuments && !canReadLogs) return Forbid();
        await using var connection = new NpgsqlConnection(config.GetConnectionString("Default"));
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT id,created,title,sources,employee FROM _lm_reports
            WHERE (cardinality(sources) > 0 AND @documents) OR (cardinality(sources) = 0 AND @logs)
            ORDER BY created DESC LIMIT 5000
            """, connection);
        command.Parameters.AddWithValue("documents", canReadDocuments);
        command.Parameters.AddWithValue("logs", canReadLogs);
        using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<(Guid Id, DateTime Created, string Title, Guid[] Sources, Guid? Employee)>();
        while (await reader.ReadAsync(ct)) rows.Add((reader.GetGuid(0), reader.GetDateTime(1), reader.GetString(2), reader.GetFieldValue<Guid[]>(3), reader.IsDBNull(4) ? null : reader.GetGuid(4)));
        var tableIds = rows.SelectMany(row => row.Sources).Distinct().ToList();
        var names = await db.ManagedTables.AsNoTracking().Where(table => tableIds.Contains(table.Id)).ToDictionaryAsync(table => table.Id, table => table.Name, ct);
        var employeeIds = rows.Where(row => row.Employee.HasValue).Select(row => row.Employee!.Value).Distinct().ToList();
        var employees = await db.Employees.AsNoTracking().Where(employee => employeeIds.Contains(employee.Id)).ToDictionaryAsync(employee => employee.Id, ct);
        return Ok(rows.Select(row => new
        {
            id = row.Id, created = row.Created, title = row.Title, signature = "LM-" + row.Id.ToString("N"),
            tables = row.Sources.Select(id => names.GetValueOrDefault(id, "Usunięta tabela")),
            isLog = row.Sources.Length == 0,
            employee = row.Employee is { } employeeId && employees.TryGetValue(employeeId, out var person) ? $"{person.FirstName} {person.LastName}".Trim() : "Administrator"
        }));
    }

    [HttpDelete("documents/{id:guid}")]
    public async Task<IActionResult> DeleteDocument(Guid id, CancellationToken ct)
    {
        RequireAdmin();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM _lm_reports WHERE id={id}", ct) == 0)
            return NotFound(new { message = "Dokument nie znajduje się już w archiwum." });
        await audit.WriteAsync("REPORT_DELETED", null, new { id, signature = "LM-" + id.ToString("N") }, ct);
        await transaction.CommitAsync(ct);
        return NoContent();
    }

    [HttpGet("documents/retention")]
    public async Task<IActionResult> DocumentRetention(CancellationToken ct)
    {
        RequireAdmin();
        var global = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, ct);
        var overrides = await db.DocumentRetentionSettings.AsNoTracking().ToDictionaryAsync(value => value.ManagedTableId, ct);
        var tables = await db.ManagedTables.AsNoTracking().OrderBy(value => value.Name).Select(value => new { value.Id, value.Name }).ToListAsync(ct);
        return Ok(new
        {
            defaultDays = global is null ? 365 : global.ReportRetentionDays,
            tables = tables.Select(table => new
            {
                tableId = table.Id, table.Name, hasOverride = overrides.ContainsKey(table.Id),
                retentionDays = overrides.TryGetValue(table.Id, out var setting) ? setting.RetentionDays : (int?)null
            })
        });
    }

    [HttpPut("documents/retention")]
    public async Task<IActionResult> SaveDocumentRetention(List<DocumentRetentionInput> input, CancellationToken ct)
    {
        RequireAdmin();
        if (input.Count > 500 || input.Select(value => value.TableId).Distinct().Count() != input.Count || input.Any(value => value.HasOverride && value.RetentionDays is not null and (< 1 or > 36500)))
            return BadRequest(new { message = "Sprawdź reguły retencji. Liczba dni musi wynosić 1–36 500 albo być ustawiona na zawsze." });
        var ids = input.Select(value => value.TableId).ToList();
        if (await db.ManagedTables.CountAsync(table => ids.Contains(table.Id), ct) != ids.Count) return BadRequest(new { message = "Jedna z wybranych tabel już nie istnieje." });
        var existing = await db.DocumentRetentionSettings.Where(setting => ids.Contains(setting.ManagedTableId)).ToListAsync(ct);
        foreach (var item in input)
        {
            var setting = existing.SingleOrDefault(value => value.ManagedTableId == item.TableId);
            if (!item.HasOverride)
            {
                if (setting is not null) db.DocumentRetentionSettings.Remove(setting);
                continue;
            }
            if (setting is null) db.DocumentRetentionSettings.Add(new DocumentRetentionSetting { ManagedTableId = item.TableId, RetentionDays = item.RetentionDays });
            else setting.RetentionDays = item.RetentionDays;
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("DOCUMENT_RETENTION_CHANGE", null, new { tables = input }, ct);
        return NoContent();
    }

    private async Task<IQueryable<AuditEvent>> QueryAuditAsync(
        DateOnly? from, DateOnly? to, Guid? employeeId, string? search, string? operation, string? tableName,
        CancellationToken ct)
    {
        // All views and exports treat the final selected UTC day as inclusive.
        var query = db.AuditEvents.AsNoTracking().AsQueryable();
        if (from is { } start) query = query.Where(item => item.CreatedAt >= new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)));
        if (to is { } end) query = query.Where(item => item.CreatedAt < new DateTimeOffset(end.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)));
        if (employeeId is { } id) query = query.Where(item => item.Actor == "employee:" + id);
        if (!string.IsNullOrWhiteSpace(operation)) query = query.Where(item => item.Operation == operation);
        if (!string.IsNullOrWhiteSpace(tableName)) query = query.Where(item => item.TableName != null && item.TableName.Contains(tableName.Trim()));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var matchingEmployeeIds = await db.Employees.AsNoTracking()
                .Where(person => (person.FirstName + " " + person.LastName).Contains(term) || person.FirstName.Contains(term) || person.LastName.Contains(term))
                .Select(person => person.Id).ToListAsync(ct);
            var matchingActors = matchingEmployeeIds.Select(id => "employee:" + id).ToList();
            query = query.Where(item => item.Operation.Contains(term)
                || (item.TableName != null && item.TableName.Contains(term))
                || item.Details.Contains(term)
                || matchingActors.Contains(item.Actor ?? ""));
        }
        return query;
    }

    private Task<Dictionary<Guid, Employee>> LoadAuditEmployeesAsync(IEnumerable<AuditEvent> events, CancellationToken ct)
    {
        // Resolve current names in one query while keeping IDs in older audit entries.
        var ids = events.Select(item => EmployeeIdFromActor(item.Actor))
            .Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        return db.Employees.AsNoTracking().Where(person => ids.Contains(person.Id))
            .ToDictionaryAsync(person => person.Id, ct);
    }

    private static Guid? EmployeeIdFromActor(string? actor) => actor is { } value && value.StartsWith("employee:", StringComparison.Ordinal) && Guid.TryParse(value[9..], out var id) ? id : null;

    internal static List<string> CleanPermissions(IEnumerable<string>? permissions)
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal) { "records.create", "records.edit", "records.archive", "records.delete", "records.restore", "records.history", "tables.structure", "tables.columns.add", "tables.columns.delete", "tables.columns.reorder", "tables.columns.rename", "tables.columns.type", "tables.columns.properties", "export.csv", "export.pdf", "export.expert", "archive.documents", "archive.documents.preview", "archive.documents.download", "archive.logs", "backups.preview", "backups.download", "backups.restore.upload", "backups.restore.saved", "notifications.view" };
        return (permissions ?? []).Where(allowed.Contains).Distinct(StringComparer.Ordinal).ToList();
    }

    private static EmployeeInput TrimEmployeeProfile(EmployeeInput input) => input with
    {
        FirstName = input.FirstName?.Trim() ?? "",
        LastName = input.LastName?.Trim() ?? "",
        Department = input.Department?.Trim() ?? "",
        Position = input.Position?.Trim() ?? "",
        Description = input.Description?.Trim() ?? ""
    };

    private static string? EmployeeProfileError(EmployeeInput input)
    {
        string[] shortFields = [input.FirstName, input.LastName, input.Department, input.Position];
        if (shortFields.Any(string.IsNullOrEmpty) || input.Description.Length == 0)
            return "Uzupełnij imię, nazwisko, dział, stanowisko i opis użytkownika.";
        return shortFields.Any(value => value.Length > 100)
            ? "Imię, nazwisko, dział i stanowisko mogą mieć maksymalnie po 100 znaków."
            : null;
    }

    private async Task<Dictionary<Guid, string?>> ValidateTableColumnAccess(List<Guid> tableIds, Dictionary<Guid, List<string>>? requested, bool requiresRecordKey, CancellationToken ct)
    {
        var result = new Dictionary<Guid, string?>();
        if (requested is null) return result;
        foreach (var tableId in tableIds)
        {
            if (!requested.TryGetValue(tableId, out var names)) continue;
            var existingColumns = await db.ManagedColumns.AsNoTracking().Where(column => column.ManagedTableId == tableId).Select(column => new { column.Name, column.IsPrimaryKey }).ToListAsync(ct);
            var existing = existingColumns.Select(column => column.Name).ToList();
            var distinct = names.Distinct(StringComparer.Ordinal).ToList();
            if (distinct.Any(name => !existing.Contains(name, StringComparer.Ordinal))) throw new ArgumentException("Wybór dostępu zawiera kolumnę spoza tabeli.");
            var primaryKey = existingColumns.SingleOrDefault(column => column.IsPrimaryKey);
            if (requiresRecordKey && primaryKey is not null && !distinct.Contains(primaryKey.Name, StringComparer.Ordinal))
                throw new ArgumentException($"Aby pracownik mógł edytować lub archiwizować rekordy tabeli, przyznaj mu także dostęp do kolumny klucza głównego „{primaryKey.Name}”.");
            result[tableId] = System.Text.Json.JsonSerializer.Serialize(distinct);
        }
        return result;
    }
}
