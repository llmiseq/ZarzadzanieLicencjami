using System.Globalization;
using System.Text.Json.Serialization;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Controllers;

public sealed record NotificationConditionInput(string ColumnName, string Operator, string? Value);
public sealed record NotificationLevelInput(string Label, string Color, int? LessThanDays);
public sealed record NotificationRuleInput(Guid? Id, Guid TableId, string DateColumnName, string Label,
    int CriticalDays, int WarningDays, bool Enabled, List<NotificationConditionInput>? Conditions = null,
    string? CriticalColor = null, string? WarningColor = null, string? ConditionColumnName = null,
    string? ConditionOperator = null, string? ConditionValue = null, string? Icon = null, int Priority = 3,
    List<NotificationLevelInput>? Levels = null);
public sealed record NotificationItem(Guid TableId, string TableName, string? Key, string Label, string? DateColumn,
    object? DueDate, int? DaysRemaining, string Severity, string LevelLabel, string Color, string Icon, int Priority,
    string Explanation, [property: JsonIgnore] decimal SortValue);
public sealed record NotificationSettingsInput(string SortMode);
public sealed record InteractionRuleInput(Guid? Id, string Category, string Operation, string Label, int MinimumOccurrences, int MinimumRecords, int WindowMinutes, string Color, string Icon, bool Enabled);

// Rule definitions are administrator-managed. The current feed is evaluated
// on demand and restricted to tables the requesting user is allowed to read.
// Ocenia reguły powiadomień i zwraca wyniki ograniczone do dostępnych danych.
[ApiController, Authorize, Route("api/notifications")]
public sealed class NotificationsController(AppDbContext db, DynamicTableService tables, EmployeeAccessService access) : ControllerBase
{
    private bool IsAdmin => User.IsInRole("Admin");
    private Guid? EmployeeId => Guid.TryParse(User.FindFirst("employee_id")?.Value, out var id) ? id : null;

    [HttpGet("rules")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Rules(CancellationToken ct)
    {
        var managedTables = await tables.ListAsync(EmployeeId, true, ct);
        var rules = await db.NotificationRules.AsNoTracking().OrderBy(rule => rule.ManagedTableId).ThenBy(rule => rule.DateColumnName).ToListAsync(ct);
        return Ok(rules.Select(rule => new { id = rule.Id, tableId = rule.ManagedTableId, dateColumnName = rule.DateColumnName, label = rule.Label,
            conditionColumnName = rule.ConditionColumnName, conditionOperator = rule.ConditionOperator, conditionValue = rule.ConditionValue,
            conditions = ReadConditions(rule), criticalDays = rule.CriticalDays, warningDays = rule.WarningDays, enabled = rule.Enabled,
            criticalColor = rule.CriticalColor, warningColor = rule.WarningColor, icon = rule.Icon, priority = rule.Priority,
            levels = ReadLevels(rule),
            tableName = managedTables.FirstOrDefault(table => table.Id == rule.ManagedTableId)?.Name }));
    }

    [HttpGet("settings")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetSettings(CancellationToken ct)
    {
        var setting = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, ct);
        return Ok(new { sortMode = setting?.NotificationSortMode ?? "algorithm" });
    }

    [HttpPut("settings")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveSettings([FromBody] NotificationSettingsInput input, CancellationToken ct)
    {
        if (input.SortMode is not ("algorithm" or "priorities" or "none")) return BadRequest(new { message = "Wybierz algorytm, priorytety albo brak sortowania." });
        var setting = await db.ApplicationSettings.SingleOrDefaultAsync(value => value.Id == 1, ct);
        if (setting is null) { setting = new ApplicationSetting { Id = 1 }; db.ApplicationSettings.Add(setting); }
        setting.NotificationSortMode = input.SortMode;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("password-reset-requests/settings"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> PasswordResetNoticeSettings(CancellationToken ct)
    {
        var setting = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, ct);
        return Ok(new { color = setting?.PasswordResetNoticeColor ?? "#d83b4b" });
    }

    [HttpPut("password-reset-requests/settings"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> SavePasswordResetNoticeSettings(PasswordResetNoticeSettingsInput input, CancellationToken ct)
    {
        if (!ValidColor(input.Color)) return BadRequest(new { message = "Wybierz prawidłowy kolor powiadomienia." });
        var setting = await db.ApplicationSettings.SingleOrDefaultAsync(value => value.Id == 1, ct);
        if (setting is null) { setting = new ApplicationSetting(); db.ApplicationSettings.Add(setting); }
        setting.PasswordResetNoticeColor = input.Color;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("interaction-rules")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> InteractionRules(CancellationToken ct) => Ok(await db.InteractionNotificationRules.AsNoTracking().OrderBy(x => x.Category).ThenBy(x => x.Label).ToListAsync(ct));

    [HttpPut("interaction-rules")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveInteractionRules([FromBody] List<InteractionRuleInput> input, CancellationToken ct)
    {
        var allowedOperations = new HashSet<string>(StringComparer.Ordinal)
        { "READ", "SEARCH", "ROW_CREATE", "ROW_UPDATE", "ROW_DELETE", "ROW_ARCHIVE_BATCH", "ROW_BUFFER_RESTORE", "EXPORT", "AUDIT_EXPORT", "AUDIT_PDF_EXPORT", "EMPLOYEE_CREATE", "EMPLOYEE_ACCESS_CHANGE", "EMPLOYEE_CREDENTIAL_RESET", "EMPLOYEE_RECOVERY_RENEW", "EMPLOYEE_ARCHIVE", "EMPLOYEE_RESTORE", "EMPLOYEE_DELETE", "PASSWORD_RESET_REQUEST_CREATED", "PASSWORD_RESET_REQUEST_HANDLED", "PASSWORD_RESET_REQUEST_REJECTED", "SUPPORT_MODULE_SETTING_CHANGE", "SUPPORT_TICKET_CREATE", "SUPPORT_MESSAGE_REPLY", "SUPPORT_TICKET_STATE", "ACCESS_DENIED", "TABLE_CREATE", "SCHEMA_ADD_COLUMN", "SCHEMA_DROP_COLUMN", "SCHEMA_CHANGE_TYPE", "SCHEMA_RENAME_COLUMN", "SCHEMA_REORDER_COLUMNS", "SCHEMA_COLUMN_PROPERTIES", "TABLE_DELETE" };
        var activityOperations = new HashSet<string>(["READ", "SEARCH", "EXPORT", "AUDIT_EXPORT", "AUDIT_PDF_EXPORT", "SUPPORT_TICKET_CREATE", "SUPPORT_MESSAGE_REPLY"], StringComparer.Ordinal);
        var dataOperations = new HashSet<string>(["ROW_CREATE", "ROW_UPDATE", "ROW_DELETE", "ROW_ARCHIVE_BATCH", "ROW_BUFFER_RESTORE"], StringComparer.Ordinal);
        var securityOperations = new HashSet<string>(["EMPLOYEE_CREATE", "EMPLOYEE_ACCESS_CHANGE", "EMPLOYEE_CREDENTIAL_RESET", "EMPLOYEE_RECOVERY_RENEW", "EMPLOYEE_ARCHIVE", "EMPLOYEE_RESTORE", "EMPLOYEE_DELETE", "PASSWORD_RESET_REQUEST_CREATED", "PASSWORD_RESET_REQUEST_HANDLED", "PASSWORD_RESET_REQUEST_REJECTED", "SUPPORT_MODULE_SETTING_CHANGE", "SUPPORT_TICKET_STATE", "ACCESS_DENIED", "TABLE_CREATE", "TABLE_DELETE", "SCHEMA_ADD_COLUMN", "SCHEMA_DROP_COLUMN", "SCHEMA_CHANGE_TYPE", "SCHEMA_RENAME_COLUMN", "SCHEMA_REORDER_COLUMNS", "SCHEMA_COLUMN_PROPERTIES"], StringComparer.Ordinal);
        if (input.Count > 100 || input.Any(x => string.IsNullOrWhiteSpace(x.Label) || x.Label.Trim().Length > 100 || !allowedOperations.Contains(x.Operation) ||
            x.Category is not ("activity" or "security" or "data") || !(x.Category == "activity" && activityOperations.Contains(x.Operation) || x.Category == "data" && dataOperations.Contains(x.Operation) || x.Category == "security" && securityOperations.Contains(x.Operation)) ||
            x.MinimumOccurrences is < 1 or > 100000 || x.MinimumRecords is < 1 or > 1000000 || x.WindowMinutes is < 1 or > 10080 || !ValidColor(x.Color) || !IconChoices.Contains(x.Icon, StringComparer.Ordinal)))
            return BadRequest(new { message = "Sprawdź nazwę, kategorię, zdarzenie, progi i wygląd reguł. Okres może wynosić od 1 do 10 080 minut." });
        if (input.Where(x => x.Id.HasValue).Select(x => x.Id).Distinct().Count() != input.Count(x => x.Id.HasValue))
            return BadRequest(new { message = "Lista zawiera powtórzone identyfikatory reguł." });
        var existing = await db.InteractionNotificationRules.ToListAsync(ct);
        var ids = input.Where(x => x.Id.HasValue).Select(x => x.Id!.Value).ToHashSet();
        db.InteractionNotificationRules.RemoveRange(existing.Where(x => !ids.Contains(x.Id)));
        foreach (var item in input)
        {
            var rule = item.Id is { } id ? existing.SingleOrDefault(x => x.Id == id) : null;
            if (rule is null) { rule = new InteractionNotificationRule { Id = item.Id ?? Guid.NewGuid(), Category = item.Category, Operation = item.Operation, Label = item.Label.Trim() }; db.InteractionNotificationRules.Add(rule); }
            rule.Category = item.Category; rule.Operation = item.Operation; rule.Label = item.Label.Trim(); rule.MinimumOccurrences = item.MinimumOccurrences;
            rule.MinimumRecords = item.MinimumRecords; rule.WindowMinutes = item.WindowMinutes; rule.Color = item.Color; rule.Icon = item.Icon; rule.Enabled = item.Enabled;
        }
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("interactions")]
    public async Task<IActionResult> Interactions(CancellationToken ct)
    {
        if (!IsAdmin) return Ok(Array.Empty<object>());
        var rules = await db.InteractionNotificationRules.AsNoTracking().Where(x => x.Enabled).ToListAsync(ct);
        if (rules.Count == 0) return Ok(Array.Empty<object>());
        var now = DateTimeOffset.UtcNow;
        var since = now.AddMinutes(-rules.Max(x => x.WindowMinutes));
        var events = await db.AuditEvents.AsNoTracking().Where(x => x.CreatedAt >= since).OrderByDescending(x => x.CreatedAt).Take(10000).ToListAsync(ct);
        var notices = new List<object>();
        foreach (var rule in rules)
        {
            var matching = events.Where(x => x.Operation == rule.Operation && x.CreatedAt >= now.AddMinutes(-rule.WindowMinutes)).ToList();
            foreach (var actorGroup in matching.GroupBy(x => x.Actor ?? "unknown"))
            {
                var actorEvents = actorGroup.ToList();
                var recordCount = actorEvents.Sum(ReadRecordCount);
                if (actorEvents.Count < rule.MinimumOccurrences && recordCount < rule.MinimumRecords) continue;
                var employeeId = actorGroup.Key.StartsWith("employee:", StringComparison.Ordinal) && Guid.TryParse(actorGroup.Key[9..], out var parsed) ? parsed : Guid.Empty;
                var employee = employeeId == Guid.Empty ? null : await db.Employees.AsNoTracking().Where(x => x.Id == employeeId).Select(x => new { x.FirstName, x.LastName }).SingleOrDefaultAsync(ct);
                var actor = employee is null ? actorGroup.Key == "unknown" ? "Nieznany użytkownik" : actorGroup.Key == "role:Admin" ? "Administrator" : actorGroup.Key : $"{employee.FirstName} {employee.LastName}".Trim();
                notices.Add(new { id = rule.Id, category = rule.Category, label = rule.Label, operation = rule.Operation, color = rule.Color, icon = rule.Icon, actor,
                    occurrenceCount = actorEvents.Count, recordCount, windowMinutes = rule.WindowMinutes, latestAt = actorEvents[0].CreatedAt,
                    explanation = $"Użytkownik {actor}: w ciągu ostatnich {rule.WindowMinutes} min wykonał {actorEvents.Count} zdarzeń {rule.Operation}, obejmujących {recordCount} rekordów." });
            }
        }
        return Ok(notices);
    }

    private static int ReadRecordCount(AuditEvent item)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(item.Details);
            foreach (var name in new[] { "returned", "Returned", "count", "Count", "exported", "Exported", "total", "Total" })
                if (document.RootElement.TryGetProperty(name, out var value) && value.TryGetInt32(out var count)) return Math.Max(0, count);
        }
        catch (System.Text.Json.JsonException) { }
        return 1;
    }

    [HttpPut("rules")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveRules([FromBody] List<NotificationRuleInput> input, CancellationToken ct)
    {
        if (input.Count > 200 || input.Where(rule => rule.Id.HasValue).Select(rule => rule.Id).Distinct().Count() != input.Count(rule => rule.Id.HasValue))
            return BadRequest(new { message = "Lista reguł zawiera powtórzenie albo przekracza limit 200." });
        var managedTables = await tables.ListAsync(EmployeeId, true, ct);
        var byId = managedTables.ToDictionary(table => table.Id);
        foreach (var rule in input)
        {
            if (!byId.TryGetValue(rule.TableId, out var table)) return BadRequest(new { message = "Wybrana tabela już nie istnieje." });
            if (rule.Levels?.Any(level => level is null) == true) return BadRequest(new { message = "Poziom powiadomienia nie może być pusty." });
            var dateColumnName = rule.DateColumnName ?? "";
            var dateColumn = string.IsNullOrWhiteSpace(dateColumnName) ? null : table.Columns.SingleOrDefault(column => column.Name == dateColumnName);
            if (!string.IsNullOrWhiteSpace(dateColumnName) && (dateColumn is null || dateColumn.DataType is not ("DATE" or "TIMESTAMP"))) return BadRequest(new { message = "Pole daty musi mieć typ Data albo Data i godzina." });
            var levels = ReadLevels(rule);
            if (string.IsNullOrWhiteSpace(rule.Label) || rule.Label.Trim().Length > 100 || levels.Count is < 1 or > 12 ||
                levels.Any(level => string.IsNullOrWhiteSpace(level.Label) || level.Label.Trim().Length > 50 || !ValidColor(level.Color)) ||
                dateColumn is not null && (levels.Any(level => !level.LessThanDays.HasValue || level.LessThanDays is < 1 or > 3650) || levels.Select(level => level.LessThanDays).Distinct().Count() != levels.Count) ||
                dateColumn is null && (levels.Count != 1 || levels[0].LessThanDays is not null))
                return BadRequest(new { message = "Sprawdź nazwy, kolory i progi poziomów. Poziomy daty muszą mieć unikalne progi od 1 do 3650 dni; reguła bez daty ma jeden poziom." });
            var conditions = ReadConditions(rule);
            if (dateColumn is null && conditions.Count == 0) return BadRequest(new { message = "Reguła bez daty musi zawierać co najmniej jeden warunek." });
            if (conditions.Count > 20) return BadRequest(new { message = "Jedna reguła może mieć maksymalnie 20 dodatkowych warunków." });
            foreach (var condition in conditions)
            {
                var conditionColumn = table.Columns.SingleOrDefault(column => column.Name == condition.ColumnName);
                var textual = conditionColumn?.DataType is "VARCHAR" or "TEXT" or "RESOURCE";
                var comparable = conditionColumn?.DataType is "INTEGER" or "BIGINT" or "DECIMAL" or "NUMERIC" or "DOUBLE PRECISION" or "DATE" or "TIME" or "TIMESTAMP";
                var takesValue = condition.Operator is not ("isEmpty" or "isNotEmpty");
                var supported = condition.Operator is ("eq" or "neq" or "isEmpty" or "isNotEmpty") || textual && condition.Operator == "contains" || comparable && condition.Operator is ("gt" or "gte" or "lt" or "lte");
                if (conditionColumn is null || !supported || takesValue && string.IsNullOrWhiteSpace(condition.Value) || condition.Value?.Length > 200)
                    return BadRequest(new { message = "Wybierz poprawne pole warunku i jego wartość." });
                if (takesValue && !ValidConditionValue(conditionColumn.DataType, condition.Value!)) return BadRequest(new { message = "Wartość warunku nie pasuje do rodzaju wybranego pola." });
            }
            if (!IconChoices.Contains(rule.Icon ?? "bell", StringComparer.Ordinal) || rule.Priority is < 1 or > 5)
                return BadRequest(new { message = "Sprawdź kolor, ikonę i pilność powiadomienia." });
        }
        var existing = await db.NotificationRules.ToListAsync(ct);
        var desiredIds = input.Where(rule => rule.Id.HasValue).Select(rule => rule.Id!.Value).ToHashSet();
        db.NotificationRules.RemoveRange(existing.Where(rule => !desiredIds.Contains(rule.Id)));
        foreach (var rule in input)
        {
            var dateColumnName = rule.DateColumnName ?? "";
            var entity = rule.Id is { } ruleId ? existing.SingleOrDefault(value => value.Id == ruleId) : null;
            if (entity is null)
            {
                entity = new NotificationRule { Id = rule.Id ?? Guid.NewGuid(), ManagedTableId = rule.TableId, DateColumnName = dateColumnName };
                db.NotificationRules.Add(entity);
            }
            else { entity.ManagedTableId = rule.TableId; entity.DateColumnName = dateColumnName; }
            entity.Label = rule.Label.Trim();
            var conditions = ReadConditions(rule);
            entity.ConditionsJson = System.Text.Json.JsonSerializer.Serialize(conditions);
            entity.ConditionColumnName = conditions.FirstOrDefault()?.ColumnName;
            entity.ConditionOperator = conditions.FirstOrDefault()?.Operator ?? "none";
            entity.ConditionValue = conditions.FirstOrDefault()?.Value;
            var levels = ReadLevels(rule).OrderBy(level => level.LessThanDays ?? int.MaxValue).ToList();
            entity.CriticalDays = levels.Where(level => level.LessThanDays.HasValue).Select(level => level.LessThanDays!.Value).DefaultIfEmpty(rule.CriticalDays).Min();
            entity.WarningDays = levels.Where(level => level.LessThanDays.HasValue).Select(level => level.LessThanDays!.Value).DefaultIfEmpty(rule.WarningDays).Max();
            entity.Enabled = rule.Enabled;
            entity.LevelsJson = System.Text.Json.JsonSerializer.Serialize(levels);
            entity.CriticalColor = levels.FirstOrDefault()?.Color ?? rule.CriticalColor ?? "#dc3545";
            entity.WarningColor = levels.LastOrDefault()?.Color ?? rule.WarningColor ?? "#e3a048";
            entity.Icon = rule.Icon ?? "bell";
            entity.Priority = rule.Priority;
        }
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet]
    public async Task<IActionResult> Current(CancellationToken ct, [FromQuery] Guid? groupId = null)
    {
        if (!await access.HasAsync(User, "notifications.view", ct)) return Forbid();
        var allowedTables = await tables.ListAsync(EmployeeId, IsAdmin, ct);
        if (IsAdmin && groupId.HasValue)
        {
            var groupTables = await db.TableGrants.AsNoTracking().Where(grant => db.Employees.Any(employee =>
                    employee.Id == grant.EmployeeId && !employee.IsArchived && employee.WorkgroupId == groupId))
                .Select(grant => grant.ManagedTableId).Distinct().ToListAsync(ct);
            allowedTables = allowedTables.Where(table => groupTables.Contains(table.Id)).ToList();
        }
        if (!IsAdmin && EmployeeId is null) return Ok(Array.Empty<object>());
        var allowedIds = allowedTables.Select(table => table.Id).ToHashSet();
        var rules = await db.NotificationRules.AsNoTracking().Where(rule => rule.Enabled && allowedIds.Contains(rule.ManagedTableId)).ToListAsync(ct);
        var settings = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, ct);
        TimeZoneInfo timeZone;
        try { timeZone = TimeZoneInfo.FindSystemTimeZoneById(settings?.TimeZoneId ?? "Europe/Warsaw"); }
        catch (TimeZoneNotFoundException) { timeZone = TimeZoneInfo.Utc; }
        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone);
        var result = new List<NotificationItem>();
        foreach (var rule in rules)
        {
            var table = allowedTables.SingleOrDefault(item => item.Id == rule.ManagedTableId);
            if (table is null) continue;
            var dateColumn = string.IsNullOrWhiteSpace(rule.DateColumnName) ? null : table.Columns.SingleOrDefault(column => column.Name == rule.DateColumnName);
            if (rule.DateColumnName.Length > 0 && (dateColumn is null || dateColumn.DataType is not ("DATE" or "TIMESTAMP"))) continue;
            var levels = ReadLevels(rule).Where(level => level.LessThanDays.HasValue).OrderByDescending(level => level.LessThanDays).ToList();
            var filters = new List<FilterInput>();
            if (dateColumn is not null)
            {
                filters.Add(new(rule.DateColumnName, "isNotEmpty", ""));
                var furthestThreshold = levels.FirstOrDefault()?.LessThanDays ?? rule.WarningDays;
                if (dateColumn.DataType == "DATE") filters.Add(new(rule.DateColumnName, "lte", now.Date.AddDays(furthestThreshold).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                else filters.Add(new(rule.DateColumnName, "lte", now.AddDays(furthestThreshold).ToString("O", CultureInfo.InvariantCulture)));
            }
            foreach (var condition in ReadConditions(rule)) filters.Add(new(condition.ColumnName, condition.Operator, condition.Value ?? ""));
            var viewSetting = await db.TableViewSettings.AsNoTracking().SingleOrDefaultAsync(value => value.ManagedTableId == table.Id, ct);
            var activeColumn = viewSetting?.ActiveColumnName;
            if (activeColumn is null) activeColumn = table.Columns.FirstOrDefault(column => column.DataType == "BOOLEAN" &&
                new[] { "czy_aktualne", "is_current", "active", "is_active", "aktywne" }.Contains(column.Name, StringComparer.OrdinalIgnoreCase))?.Name;
            if (activeColumn is not null && table.Columns.Any(column => column.Name == activeColumn && column.DataType == "BOOLEAN")) filters.Add(new(activeColumn, "systemActive", "true"));
            var page = await tables.ReadFilteredAsync(table.Id, EmployeeId, IsAdmin, 1, 200, null, null, false, filters, "AND", ct, includePrimaryKey: true);
            var keyColumn = (await tables.GetTable(table.Id, ct)).Columns.SingleOrDefault(column => column.IsPrimaryKey);
            foreach (var row in page.Items)
            {
                object? value = null;
                int? days = null;
                var severity = "condition";
                NotificationLevelInput? selectedLevel = null;
                if (dateColumn is not null)
                {
                    value = row.GetValueOrDefault(rule.DateColumnName);
                    DateTimeOffset due = value switch
                    {
                        DateOnly date => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), timeZone.GetUtcOffset(date.ToDateTime(TimeOnly.MinValue))),
                        DateTimeOffset timestamp => timestamp,
                        DateTime timestamp => new DateTimeOffset(timestamp),
                        _ => DateTimeOffset.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) ? parsed : DateTimeOffset.MaxValue
                    };
                    days = dateColumn.DataType == "DATE" ? (int)Math.Floor((due.Date - now.Date).TotalDays) : (int)Math.Floor((due - now).TotalDays);
                    selectedLevel = levels.OrderBy(level => level.LessThanDays).FirstOrDefault(level => days < level.LessThanDays);
                    if (selectedLevel is null) continue;
                    severity = selectedLevel.LessThanDays == levels.Min(level => level.LessThanDays) ? "critical" : "warning";
                }
                else selectedLevel = ReadLevels(rule).FirstOrDefault();
                if (selectedLevel is null) continue;
                var urgency = GetUrgencyScore(table, row, ReadConditions(rule), days);
                var explanation = new List<string>();
                if (dateColumn is not null) explanation.Add(days is < 0 ? $"Pole „{dateColumn.Name}” wskazuje termin po czasie o {Math.Abs(days.Value)} dni." : $"Pole „{dateColumn.Name}” wskazuje termin za {days} dni. Poziom „{selectedLevel.Label}” obejmuje terminy krótsze niż {selectedLevel.LessThanDays} dni.");
                foreach (var condition in ReadConditions(rule))
                {
                    var operatorLabel = condition.Operator switch { "eq" => "równa się wartości reguły", "neq" => "jest różne od wartości reguły", "gt" => "jest większe od wartości reguły", "gte" => "jest co najmniej równe wartości reguły", "lt" => "jest mniejsze od wartości reguły", "lte" => "jest nie większe od wartości reguły", "contains" => "zawiera tekst reguły", "isEmpty" => "jest puste", "isNotEmpty" => "jest wypełnione", _ => "spełnia warunek reguły" };
                    explanation.Add($"Pole „{condition.ColumnName}” {operatorLabel}.");
                }
                result.Add(new NotificationItem(table.Id, table.Name, keyColumn is null ? null : Convert.ToString(row.GetValueOrDefault(keyColumn.Name), CultureInfo.InvariantCulture),
                    rule.Label, dateColumn?.Name, value, days, severity, selectedLevel.Label, selectedLevel.Color, rule.Icon, rule.Priority, string.Join(" ", explanation), urgency));
            }
        }
        var sortMode = settings?.NotificationSortMode ?? "algorithm";
        return Ok(sortMode switch
        {
            "none" => result.OrderBy(item => item.TableName, StringComparer.Ordinal).ThenBy(item => item.Key, StringComparer.Ordinal).ToArray(),
            "priorities" => result.OrderBy(item => item.Priority).ThenBy(item => item.SortValue).ToArray(),
            _ => result.OrderBy(item => item.SortValue).ToArray()
        });
    }

    private static List<NotificationConditionInput> ReadConditions(NotificationRuleInput rule)
    {
        if (rule.Conditions is { Count: > 0 }) return rule.Conditions;
        if ((rule.ConditionOperator is "eq" or "isNotEmpty") && rule.ConditionColumnName is { Length: > 0 } column)
            return [new NotificationConditionInput(column, rule.ConditionOperator, rule.ConditionValue)];
        return [];
    }

    private static List<NotificationConditionInput> ReadConditions(NotificationRule rule)
    {
        if (!string.IsNullOrWhiteSpace(rule.ConditionsJson))
        {
            try
            {
                var values = System.Text.Json.JsonSerializer.Deserialize<List<NotificationConditionInput>>(rule.ConditionsJson,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (values is { Count: > 0 }) return values;
            }
            catch (System.Text.Json.JsonException) { }
        }
        if ((rule.ConditionOperator is "eq" or "isNotEmpty") && rule.ConditionColumnName is { Length: > 0 } column)
            return [new NotificationConditionInput(column, rule.ConditionOperator, rule.ConditionValue)];
        return [];
    }

    private static List<NotificationLevelInput> ReadLevels(NotificationRuleInput rule)
    {
        if (rule.Levels is { Count: > 0 }) return rule.Levels;
        if (string.IsNullOrWhiteSpace(rule.DateColumnName))
            return [new NotificationLevelInput("Wymaga sprawdzenia", rule.WarningColor ?? "#e3a048", null)];
        return [
            new NotificationLevelInput("Wymaga szybkiej reakcji", rule.CriticalColor ?? "#dc3545", rule.CriticalDays),
            new NotificationLevelInput("Zaplanować działanie", rule.WarningColor ?? "#e3a048", rule.WarningDays)
        ];
    }

    private static List<NotificationLevelInput> ReadLevels(NotificationRule rule)
    {
        if (!string.IsNullOrWhiteSpace(rule.LevelsJson))
        {
            try
            {
                var levels = System.Text.Json.JsonSerializer.Deserialize<List<NotificationLevelInput>>(rule.LevelsJson,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (levels is { Count: > 0 }) return levels;
            }
            catch (System.Text.Json.JsonException) { }
        }
        if (string.IsNullOrWhiteSpace(rule.DateColumnName))
            return [new NotificationLevelInput("Wymaga sprawdzenia", rule.WarningColor, null)];
        return [
            new NotificationLevelInput("Wymaga szybkiej reakcji", rule.CriticalColor, rule.CriticalDays),
            new NotificationLevelInput("Zaplanować działanie", rule.WarningColor, rule.WarningDays)
        ];
    }

    private static bool ValidColor(string color) => System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$");
    private static readonly string[] IconChoices = ["bell", "clock", "calendar", "warning", "check", "cross", "info", "shield", "license", "computer", "user", "key", "package", "settings"];
    private static decimal GetUrgencyScore(ManagedTable table, Dictionary<string, object?> row, List<NotificationConditionInput> conditions, int? daysRemaining)
    {
        var scores = new List<decimal>();
        if (daysRemaining is { } days) scores.Add(days);
        foreach (var condition in conditions)
        {
            var column = table.Columns.SingleOrDefault(item => item.Name == condition.ColumnName);
            var value = row.GetValueOrDefault(condition.ColumnName);
            if (column?.DataType == "BOOLEAN" && value is bool flag) scores.Add(flag ? 1_000_000m : -1_000_000m);
            else if (column?.DataType is ("INTEGER" or "BIGINT" or "DECIMAL" or "NUMERIC" or "DOUBLE PRECISION") && decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) scores.Add(number);
            else if (column?.DataType == "DATE" && value is DateOnly date) scores.Add((decimal)(date.ToDateTime(TimeOnly.MinValue) - DateTime.UtcNow.Date).TotalDays);
            else if (column?.DataType == "TIMESTAMP" && value is DateTimeOffset timestamp) scores.Add((decimal)(timestamp - DateTimeOffset.UtcNow).TotalDays);
            else if (column?.DataType == "TIMESTAMP" && value is DateTime timestampValue) scores.Add((decimal)(timestampValue - DateTime.UtcNow).TotalDays);
        }
        return scores.Count > 0 ? scores.Min() : decimal.MaxValue;
    }
    private static bool ValidConditionValue(string dataType, string value) => dataType switch
    {
        "BOOLEAN" => bool.TryParse(value, out _),
        "INTEGER" => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        "BIGINT" => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        "DECIMAL" or "NUMERIC" => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _),
        "DOUBLE PRECISION" => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number),
        "DATE" => DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        "TIME" => TimeOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        "TIMESTAMP" => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _),
        "UUID" => Guid.TryParse(value, out _),
        "VARCHAR" or "TEXT" or "RESOURCE" => true,
        _ => false
    };
}
