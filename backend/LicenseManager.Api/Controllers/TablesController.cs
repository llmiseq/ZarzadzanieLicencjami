using System.Text;
using System.Text.Json;
using System.Globalization;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using LicenseManager.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LicenseManager.Api.Controllers;

public sealed record NewRecordAction(string Mode, Guid? SourceColumnId, JsonElement? Value);
public sealed record ArchiveFieldRuleDto(string ColumnName, bool IsEditable, bool IsAutomated,
    JsonElement? DefaultValue, Guid? SourceColumnId = null, NewRecordAction? NewRecordAction = null, bool IsNewEditable = false);
public sealed record HistoryRelationDto(Guid TargetTableId, string SourceColumnName, string TargetColumnName, string Label,
    string? ConditionColumnName = null, string? ConditionOperator = null, string? ConditionValue = null,
    string? ConditionSourceColumnName = null);
public sealed record HistoryGroupResult(string Label, Guid TableId, string TableName, List<HistoryItemResult> Items);
public sealed record HistoryItemResult(string Key, Dictionary<string, object?> Values, List<HistoryGroupResult> Children);
public sealed record TableViewSettingDto(string? ActiveColumnName, bool ActiveOnlyByDefault, List<string> VisibleColumns, List<HistoryRelationDto> HistoryRelations, List<string>? PersonalVisibleColumns = null, string? Warning = null);
public sealed record RecordResourceLinkRequest(string Name, string Url);

// Sprawdza dostęp do tabel i kolumn przed wykonaniem operacji na rekordach.
[ApiController, Route("api/tables"), Authorize]
// This controller is the HTTP boundary for dynamic tables. It delegates SQL work
// to DynamicTableService and checks grants before exposing rows, attachments or history.
public sealed class TablesController(DynamicTableService tables, AuditService audit, AppDbContext db, EmployeeAccessService access, ILogger<TablesController> logger) : ControllerBase
{
    private static string[] FieldNames(JsonElement values) => values.ValueKind == JsonValueKind.Object ? values.EnumerateObject().Select(p => p.Name).ToArray() : [];
    private static List<FilterInput>? ParseFilters(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind == JsonValueKind.Array)
            return JsonSerializer.Deserialize<List<FilterInput>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Filtry muszą być listą warunków.");

        // Saved links may still use the original simple filter format.
        var legacy = new List<FilterInput>();
        foreach (var item in document.RootElement.EnumerateObject())
        {
            var separator = item.Name.LastIndexOf("__", StringComparison.Ordinal);
            var column = separator < 0 ? item.Name : item.Name[..separator];
            var operation = separator < 0 ? "eq" : item.Name[(separator + 2)..] switch
            {
                "from" or "min" => "gte", "to" or "max" => "lte", _ => "eq"
            };
            legacy.Add(new FilterInput(column, operation, item.Value.ToString()));
        }
        return legacy;
    }

    private bool IsAdmin => User.IsInRole("Admin");
    private Guid? EmployeeId => Guid.TryParse(User.FindFirst("employee_id")?.Value, out var id) ? id : null;
    private void RequireAdmin() { if (!IsAdmin) throw new UnauthorizedAccessException("Wymagana rola Admin."); }
    private async Task<bool> CanManageStructure(Guid id, string permission, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        return IsAdmin || await access.HasAsync(User, "tables.structure", ct) || await access.HasAsync(User, permission, ct);
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await tables.ListAsync(EmployeeId, IsAdmin, ct));

    [HttpPost]
    public async Task<IActionResult> Create(CreateTableInput input, CancellationToken ct)
    {
        RequireAdmin(); var table = await tables.CreateAsync(input, ct); await audit.WriteAsync("TABLE_CREATE", table.Name, new { table.Id }, ct); return CreatedAtAction(nameof(List), new { id = table.Id }, table);
    }

    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> UpdateTable(Guid id, [FromBody] UpdateTableInput input, CancellationToken ct)
    {
        RequireAdmin(); await tables.UpdateTableMetadataAsync(id, input.Name, input.Description, ct);
        await audit.WriteAsync("TABLE_UPDATE", input.Name, new { id }, ct); return NoContent();
    }

    [HttpGet("{id:guid}/rows")]
    public async Task<IActionResult> Rows(Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sort = null, [FromQuery] bool descending = false, [FromQuery] string? filters = null, [FromQuery] string filterLogic = "AND", [FromQuery] bool includeInactive = false, CancellationToken ct = default)
    {
        var userFilters = ParseFilters(filters);
        var parsed = await AddDefaultActiveFilter(id, userFilters, includeInactive, ct);
        var table = await tables.GetTable(id, ct);
        var result = await tables.ReadFilteredAsync(id, EmployeeId, IsAdmin, page, pageSize, search, sort, descending, parsed, filterLogic, ct, includePrimaryKey: true);
        if (table.Columns.SingleOrDefault(column => column.IsPrimaryKey) is { } keyColumn)
        {
            var keys = result.Items.Select(row => row.GetValueOrDefault(keyColumn.Name)).Where(value => value is not null)
                .Select(value => Convert.ToString(value, CultureInfo.InvariantCulture)!).Distinct(StringComparer.Ordinal).ToList();
            var attachments = await db.RecordAttachments.AsNoTracking()
                .Where(item => item.ManagedTableId == id && keys.Contains(item.RecordKey))
                .Select(item => new { item.RecordKey, item.Id, item.FileName, item.ContentType, item.Length, item.ResourceUrl })
                .ToListAsync(ct);
            var byRecord = attachments.GroupBy(item => item.RecordKey).ToDictionary(group => group.Key, group => group.Select(item => new { item.Id, item.FileName, item.ContentType, item.Length, item.ResourceUrl }).ToList(), StringComparer.Ordinal);
            var allowed = await tables.GetAllowedColumnsAsync(id, EmployeeId, IsAdmin, ct);
            foreach (var row in result.Items)
            {
                var key = Convert.ToString(row.GetValueOrDefault(keyColumn.Name), CultureInfo.InvariantCulture) ?? "";
                if (byRecord.TryGetValue(key, out var rowResources)) row["_lmResources"] = rowResources;
                else row["_lmResources"] = Array.Empty<object>();
                if (allowed is not null && !allowed.Contains(keyColumn.Name)) row.Remove(keyColumn.Name);
            }
        }
        await audit.WriteAsync(search is null && userFilters is null ? "READ" : "SEARCH", table.Name, new { search = search is null ? null : "[redacted value]", filters = userFilters?.Select(f => f.Column), returned = result.Items.Count, total = result.Total }, ct);
        return Ok(result);
    }

    [HttpGet("{id:guid}/view-settings")]
    public async Task<IActionResult> GetViewSettings(Guid id, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        var table = await tables.GetTable(id, ct);
        var setting = await db.TableViewSettings.AsNoTracking().SingleOrDefaultAsync(item => item.ManagedTableId == id, ct);
        var inferredActive = table.Columns.FirstOrDefault(column => column.DataType == "BOOLEAN" &&
            new[] { "czy_aktualne", "is_current", "active", "is_active", "aktywne" }.Contains(column.Name, StringComparer.OrdinalIgnoreCase));
        string? warning = null;
        List<HistoryRelationDto> historyRelations = [];
        if (setting is not null)
        {
            try { historyRelations = ReadHistoryRelations(setting); }
            catch (ArgumentException ex)
            {
                // Keep the settings editor reachable so an administrator can repair
                // malformed persisted JSON instead of being locked out by the bad row.
                warning = ex.Message;
            }
        }
        var result = setting is null
            ? new TableViewSettingDto(inferredActive?.Name, inferredActive is not null, table.Columns.OrderBy(column => column.Position).Select(column => column.Name).ToList(), [])
            : new TableViewSettingDto(setting.ActiveColumnName, setting.ActiveOnlyByDefault,
                JsonSerializer.Deserialize<List<string>>(setting.VisibleColumnsJson) ?? [],
                historyRelations, Warning: warning);
        if (!IsAdmin && EmployeeId is { } employeeId)
        {
            var allowedSource = await tables.GetAllowedColumnsAsync(id, employeeId, false, ct);
            var visible = result.VisibleColumns.Where(name => allowedSource is null || allowedSource.Contains(name)).ToList();
            var personalSetting = await db.EmployeeTableViewSettings.AsNoTracking().SingleOrDefaultAsync(item => item.EmployeeId == employeeId && item.ManagedTableId == id, ct);
            var personalVisible = personalSetting is null ? null : (JsonSerializer.Deserialize<List<string>>(personalSetting.VisibleColumnsJson) ?? [])
                .Where(name => table.Columns.Any(column => column.Name == name) && (allowedSource is null || allowedSource.Contains(name)))
                .Distinct(StringComparer.Ordinal).ToList();
            var safeRelations = new List<HistoryRelationDto>();
            foreach (var relation in result.HistoryRelations)
            {
                if (allowedSource is not null && (!allowedSource.Contains(relation.SourceColumnName) || relation.ConditionColumnName is { } condition && !allowedSource.Contains(condition))) continue;
                var targetGrant = await db.TableGrants.AsNoTracking().SingleOrDefaultAsync(grant => grant.EmployeeId == employeeId && grant.ManagedTableId == relation.TargetTableId, ct);
                if (targetGrant is null) continue;
                if (!string.IsNullOrWhiteSpace(targetGrant.ColumnsJson) && !(JsonSerializer.Deserialize<string[]>(targetGrant.ColumnsJson) ?? []).Contains(relation.TargetColumnName, StringComparer.Ordinal)) continue;
                safeRelations.Add(relation);
            }
            result = result with { VisibleColumns = visible, HistoryRelations = safeRelations, PersonalVisibleColumns = personalVisible };
        }
        return Ok(result);
    }

    [HttpPut("{id:guid}/personal-columns")]
    public async Task<IActionResult> SavePersonalColumns(Guid id, [FromBody] List<string>? names, CancellationToken ct)
    {
        if (IsAdmin || EmployeeId is not { } employeeId) return Forbid();
        await tables.EnsureAccess(id, employeeId, false, ct);
        var table = await tables.GetTable(id, ct);
        if (names is null || names.Distinct(StringComparer.Ordinal).Count() != names.Count || names.Any(name => table.Columns.All(column => column.Name != name)))
            return BadRequest(new { message = "Widok zawiera powtórzone albo nieznane kolumny." });
        var allowed = await tables.GetAllowedColumnsAsync(id, employeeId, false, ct);
        if (allowed is not null && names.Any(name => !allowed.Contains(name))) return Forbid();
        var setting = await db.EmployeeTableViewSettings.FindAsync([employeeId, id], ct);
        if (setting is null)
        {
            setting = new EmployeeTableViewSetting { EmployeeId = employeeId, ManagedTableId = id };
            db.EmployeeTableViewSettings.Add(setting);
        }
        setting.VisibleColumnsJson = JsonSerializer.Serialize(names);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}/personal-columns")]
    public async Task<IActionResult> ClearPersonalColumns(Guid id, CancellationToken ct)
    {
        if (IsAdmin || EmployeeId is not { } employeeId) return Forbid();
        await tables.EnsureAccess(id, employeeId, false, ct);
        var setting = await db.EmployeeTableViewSettings.FindAsync([employeeId, id], ct);
        if (setting is not null) { db.EmployeeTableViewSettings.Remove(setting); await db.SaveChangesAsync(ct); }
        return NoContent();
    }

    [HttpPut("{id:guid}/view-settings")]
    public async Task<IActionResult> SaveViewSettings(Guid id, [FromBody] TableViewSettingDto input, CancellationToken ct)
    {
        RequireAdmin();
        if (input is null) return BadRequest(new { message = "Brak konfiguracji widoku." });
        var table = await tables.GetTable(id, ct);
        if (input.VisibleColumns is null || input.HistoryRelations is null) return BadRequest(new { message = "Brak listy kolumn albo powiązań." });
        if (input.VisibleColumns.Distinct(StringComparer.Ordinal).Count() != input.VisibleColumns.Count || input.VisibleColumns.Any(name => table.Columns.All(column => column.Name != name)))
            return BadRequest(new { message = "Widoczne kolumny zawierają powtórzenie albo nieznaną nazwę." });
        if (input.ActiveOnlyByDefault && (input.ActiveColumnName is null || table.Columns.All(column => column.Name != input.ActiveColumnName || column.DataType != "BOOLEAN")))
            return BadRequest(new { message = "Domyślny filtr aktywności wymaga wskazania kolumny Tak/Nie." });
        if (input.HistoryRelations.Count > 20 || input.HistoryRelations.Any(relation => relation.Label is not null && relation.Label.Length > 100))
            return BadRequest(new { message = "Nieprawidłowa lista powiązań historii." });
        foreach (var relation in input.HistoryRelations)
        {
            var target = await tables.GetTable(relation.TargetTableId, ct);
            var sourceColumn = table.Columns.SingleOrDefault(column => column.Name == relation.SourceColumnName);
            var targetColumn = target.Columns.SingleOrDefault(column => column.Name == relation.TargetColumnName);
            if (sourceColumn is null || targetColumn is null || sourceColumn.DataType != targetColumn.DataType)
                return BadRequest(new { message = "Pola powiązania muszą istnieć i mieć ten sam typ danych." });
            if (!string.IsNullOrWhiteSpace(relation.ConditionColumnName))
            {
                if (table.Columns.All(column => column.Name != relation.ConditionColumnName) ||
                    relation.ConditionOperator is not ("eq" or "neq" or "isEmpty" or "isNotEmpty") ||
                    (relation.ConditionOperator is "eq" or "neq") && string.IsNullOrWhiteSpace(relation.ConditionValue) && string.IsNullOrWhiteSpace(relation.ConditionSourceColumnName))
                    return BadRequest(new { message = "Warunek wyświetlania historii jest nieprawidłowy." });
                if (relation.ConditionSourceColumnName is { } conditionSourceName)
                {
                    var conditionColumn = table.Columns.SingleOrDefault(column => column.Name == relation.ConditionColumnName);
                    var conditionSource = table.Columns.SingleOrDefault(column => column.Name == conditionSourceName);
                    if (conditionColumn is null || conditionSource is null || conditionColumn.Name == conditionSource.Name || conditionColumn.DataType != conditionSource.DataType || relation.ConditionOperator is not ("eq" or "neq"))
                        return BadRequest(new { message = "Pole porównawcze warunku musi mieć ten sam typ danych." });
                }
            }
        }
        var setting = await db.TableViewSettings.FindAsync([id], ct);
        if (setting is null) { setting = new TableViewSetting { ManagedTableId = id }; db.TableViewSettings.Add(setting); }
        setting.ActiveColumnName = input.ActiveColumnName;
        setting.ActiveOnlyByDefault = input.ActiveOnlyByDefault;
        setting.VisibleColumnsJson = JsonSerializer.Serialize(input.VisibleColumns);
        setting.HistoryRelationsJson = JsonSerializer.Serialize(input.HistoryRelations.Select(NormalizeHistoryRelation));
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("TABLE_VIEW_SETTINGS_CHANGE", table.Name, new { input.ActiveColumnName, input.ActiveOnlyByDefault, visibleCount = input.VisibleColumns.Count, relationCount = input.HistoryRelations.Count }, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/rows/{key}/history")]
    public async Task<IActionResult> RowHistory(Guid id, string key, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        if (!IsAdmin && !await access.HasAsync(User, "records.history", ct)) return Forbid();
        var source = await tables.GetTable(id, ct);
        var primaryKey = source.Columns.SingleOrDefault(column => column.IsPrimaryKey);
        if (primaryKey is null) return BadRequest(new { message = "Historia wymaga klucza głównego." });
        var sourcePage = await tables.ReadFilteredAsync(id, EmployeeId, IsAdmin, 1, 1, null, null, false,
            [new FilterInput(primaryKey.Name, "eq", key)], "AND", ct);
        if (sourcePage.Items.Count == 0) return NotFound();
        var rootSetting = await db.TableViewSettings.AsNoTracking().SingleOrDefaultAsync(item => item.ManagedTableId == id, ct);
        var inferredActive = source.Columns.FirstOrDefault(column => column.DataType == "BOOLEAN" &&
            new[] { "czy_aktualne", "is_current", "active", "is_active", "aktywne" }.Contains(column.Name, StringComparer.OrdinalIgnoreCase));
        var activeColumn = rootSetting?.ActiveColumnName is { } configuredName && source.Columns.Any(column => column.Name == configuredName && column.DataType == "BOOLEAN")
            ? configuredName : inferredActive?.Name;
        var rootRow = sourcePage.Items[0];
        if (activeColumn is null || rootRow.GetValueOrDefault(activeColumn) is not true)
            return Ok(new { sourceTable = source.Name, sourceKey = key, groups = Array.Empty<HistoryGroupResult>(), truncated = false, visitedItems = 1 });
        const int maximumDepth = 1000;
        const int maximumItems = 1000;
        var visited = new HashSet<string>(StringComparer.Ordinal) { HistoryIdentity(source, rootRow) };
        var rootRelations = ReadHistoryRelations(rootSetting);
        var settingsCache = new Dictionary<Guid, List<HistoryRelationDto>> { [id] = rootRelations };
        var visitedItems = 1;
        var truncated = false;

        async Task<List<HistoryGroupResult>> FindRelatedAsync(ManagedTable currentTable, Dictionary<string, object?> currentRow, int depth)
        {
            if (depth >= maximumDepth || visitedItems >= maximumItems) { truncated = true; return []; }
            if (!settingsCache.TryGetValue(currentTable.Id, out var relations))
            {
                var setting = await db.TableViewSettings.AsNoTracking().SingleOrDefaultAsync(item => item.ManagedTableId == currentTable.Id, ct);
                relations = ReadHistoryRelations(setting);
                settingsCache[currentTable.Id] = relations;
            }

            var groups = new List<HistoryGroupResult>();
            foreach (var relation in relations)
            {
                if (visitedItems >= maximumItems) { truncated = true; break; }
                var sourceColumn = currentTable.Columns.SingleOrDefault(column => column.Name == relation.SourceColumnName);
                // Visibility conditions govern the entry point only. Archived rows can continue the chain.
                if (sourceColumn is null || (depth == 0 && !HistoryConditionMatches(currentRow, relation))) continue;
                var sourceValue = currentRow.GetValueOrDefault(relation.SourceColumnName);
                if (sourceValue is null || sourceValue is string { Length: 0 }) continue;

                ManagedTable target;
                try { target = await tables.GetTable(relation.TargetTableId, ct); }
                catch (KeyNotFoundException) { continue; }
                var targetColumn = target.Columns.SingleOrDefault(column => column.Name == relation.TargetColumnName);
                if (targetColumn is null || sourceColumn.DataType != targetColumn.DataType) continue;

                PageResult matches;
                try
                {
                    matches = await tables.ReadFilteredAsync(target.Id, EmployeeId, IsAdmin, 1, 100, null, null, false,
                        [new FilterInput(relation.TargetColumnName, "eq", Convert.ToString(sourceValue, System.Globalization.CultureInfo.InvariantCulture) ?? "")], "AND", ct);
                }
                catch (UnauthorizedAccessException) { continue; }
                if (matches.Total > matches.Items.Count) truncated = true;

                var targetPrimaryKey = target.Columns.SingleOrDefault(column => column.IsPrimaryKey);
                var items = new List<HistoryItemResult>();
                foreach (var match in matches.Items)
                {
                    var identity = HistoryIdentity(target, match);
                    if (!visited.Add(identity)) continue; // Prevent cycles and repeated records in the tree.
                    visitedItems++;
                    var matchKey = targetPrimaryKey is null ? "" : Convert.ToString(match.GetValueOrDefault(targetPrimaryKey.Name), System.Globalization.CultureInfo.InvariantCulture) ?? "";
                    var children = await FindRelatedAsync(target, match, depth + 1);
                    items.Add(new HistoryItemResult(matchKey, match, children));
                    if (visitedItems >= maximumItems) { truncated = true; break; }
                }
                if (items.Count > 0) groups.Add(new HistoryGroupResult(relation.Label, target.Id, target.Name, items));
            }
            return groups;
        }

        var result = await FindRelatedAsync(source, rootRow, 0);
        return Ok(new { sourceTable = source.Name, sourceKey = key, groups = result, truncated, visitedItems });
    }

    private List<HistoryRelationDto> ReadHistoryRelations(TableViewSetting? setting)
    {
        if (setting is null) return [];
        try { return (JsonSerializer.Deserialize<List<HistoryRelationDto>>(setting.HistoryRelationsJson) ?? []).Select(NormalizeHistoryRelation).ToList(); }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Invalid history relation configuration for table {TableId}.", setting.ManagedTableId);
            throw new ArgumentException("Konfiguracja powiązań historii jest nieprawidłowa. Otwórz Ustawienia → Wyświetlanie → Powiązania historii i zapisz poprawną konfigurację.");
        }
    }

    private static HistoryRelationDto NormalizeHistoryRelation(HistoryRelationDto relation) =>
        // An empty lookup field cannot match anything. Repair existing contradictory rules on read.
        relation.ConditionOperator == "isEmpty" && relation.ConditionColumnName == relation.SourceColumnName
            ? relation with { ConditionOperator = "isNotEmpty", ConditionValue = null, ConditionSourceColumnName = null }
            : relation;

    private static string HistoryIdentity(ManagedTable table, Dictionary<string, object?> row)
    {
        var key = table.Columns.SingleOrDefault(column => column.IsPrimaryKey);
        var stableValue = key is null
            ? JsonSerializer.Serialize(row.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            : Convert.ToString(row.GetValueOrDefault(key.Name), System.Globalization.CultureInfo.InvariantCulture) ?? "";
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(stableValue)));
        return table.Id.ToString("N") + ":" + fingerprint;
    }

    private static bool HistoryConditionMatches(Dictionary<string, object?> row, HistoryRelationDto relation)
    {
        if (string.IsNullOrWhiteSpace(relation.ConditionColumnName)) return true;
        var value = row.GetValueOrDefault(relation.ConditionColumnName);
        return relation.ConditionOperator switch
        {
            "isEmpty" => value is null || value is string text && string.IsNullOrEmpty(text),
            "isNotEmpty" => value is not null && (value is not string text || !string.IsNullOrEmpty(text)),
            "eq" => string.Equals(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "", ConditionExpected(row, relation) ?? "", StringComparison.OrdinalIgnoreCase),
            "neq" => !string.Equals(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "", ConditionExpected(row, relation) ?? "", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static string? ConditionExpected(Dictionary<string, object?> row, HistoryRelationDto relation) =>
        relation.ConditionSourceColumnName is { } sourceName
            ? Convert.ToString(row.GetValueOrDefault(sourceName), System.Globalization.CultureInfo.InvariantCulture)
            : relation.ConditionValue;

    [HttpGet("{id:guid}/export")]
    public async Task<IActionResult> Export(Guid id, [FromQuery] string? search, [FromQuery] string? sort, [FromQuery] bool descending = false, [FromQuery] string? filters = null, [FromQuery] string filterLogic = "AND", [FromQuery] bool includeInactive = false, [FromQuery] bool onlyCurrent = true, CancellationToken ct = default)
    {
        if (!await access.HasAsync(User, "export.csv", ct)) return Forbid();
        var table = await tables.GetTable(id, ct); var parsed = await AddDefaultActiveFilter(id, ParseFilters(filters), includeInactive, ct, onlyCurrent);
        var first = await tables.ReadFilteredAsync(id, EmployeeId, IsAdmin, 1, 200, search, sort, descending, parsed, filterLogic, ct);
        if (first.Total > 100_000) return BadRequest(new { message = "Eksport przekracza limit 100 000 wierszy. Zastosuj filtry." });
        var rows = new List<Dictionary<string, object?>>(first.Items); var pages = (int)Math.Ceiling(first.Total / 200d);
        for (var current = 2; current <= pages; current++) rows.AddRange((await tables.ReadFilteredAsync(id, EmployeeId, IsAdmin, current, 200, search, sort, descending, parsed, filterLogic, ct)).Items);
        static string Cell(object? value) { var text = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""; var firstNonSpace = text.AsSpan().TrimStart(); if (firstNonSpace.Length > 0 && "=+-@\t\r".Contains(firstNonSpace[0])) text = "'" + text; return "\"" + text.Replace("\"", "\"\"") + "\""; }
        var csv = new StringBuilder(); csv.AppendLine(string.Join(",", table.Columns.OrderBy(c => c.Position).Select(c => Cell(c.Name))));
        foreach (var row in rows) csv.AppendLine(string.Join(",", table.Columns.OrderBy(c => c.Position).Select(c => Cell(row.GetValueOrDefault(c.Name)))));
        await audit.WriteAsync("EXPORT", table.Name, new { first.Total, exported = rows.Count, filters = parsed?.Select(f => f.Column) }, ct);
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", table.Name + ".csv");
    }

    private async Task<List<FilterInput>?> AddDefaultActiveFilter(Guid tableId, List<FilterInput>? filters, bool includeInactive, CancellationToken ct, bool forceCurrent = false)
    {
        if (includeInactive) return filters;
        var setting = await db.TableViewSettings.AsNoTracking().SingleOrDefaultAsync(item => item.ManagedTableId == tableId, ct);
        if (!forceCurrent && setting is not { ActiveOnlyByDefault: true, ActiveColumnName: not null }) return filters;
        var table = await tables.GetTable(tableId, ct);
        var activeColumn = setting?.ActiveColumnName is { } configured && table.Columns.Any(column => column.Name == configured && column.DataType == "BOOLEAN")
            ? configured
            : forceCurrent ? table.Columns.FirstOrDefault(column => column.DataType == "BOOLEAN" && new[] { "czy_aktualne", "is_current", "active", "is_active", "aktywne" }.Contains(column.Name, StringComparer.OrdinalIgnoreCase))?.Name : null;
        if (activeColumn is null || !forceCurrent && setting?.ActiveOnlyByDefault != true) return filters;
        var result = filters is null ? new List<FilterInput>() : [.. filters];
        result.Add(new FilterInput(activeColumn, "systemActive", "true"));
        return result;
    }

    [HttpPost("{id:guid}/rows")]
    public async Task<IActionResult> Insert(Guid id, [FromBody] JsonElement values, CancellationToken ct) { await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct); if (!await access.HasAsync(User, "records.create", ct)) return Forbid(); var t = await tables.GetTable(id, ct); var key=await tables.InsertAsync(id, values, EmployeeId, IsAdmin, ct); var recordKey=key is null ? null : Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture); if (recordKey is not null) { var staleAttachments=await db.RecordAttachments.Where(item=>item.ManagedTableId==id&&item.RecordKey==recordKey).ToListAsync(ct); if(staleAttachments.Count>0){db.RecordAttachments.RemoveRange(staleAttachments);await db.SaveChangesAsync(ct);} } await audit.WriteAsync("ROW_CREATE", t.Name, new { recordKey, fields = FieldNames(values) }, ct); return Ok(new { key = recordKey }); }
    [HttpGet("{id:guid}/record/{key}")]
    public async Task<IActionResult> Record(Guid id, string key, CancellationToken ct) { await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct); return Ok(await tables.ReadByKeyAsync(id, key, EmployeeId, IsAdmin, ct)); }
    [HttpPut("{id:guid}/rows/{key}")]
    public async Task<IActionResult> Update(Guid id, string key, [FromBody] JsonElement values, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        if (!await access.HasAsync(User, "records.edit", ct)) return Forbid();
        var table = await tables.GetTable(id, ct);
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            // Blokada wiersza spina odczyt, zapis i migawkę. Bufor potrzebuje pełnych wartości z bazy,
            // choć sam zapis nadal respektuje uprawnienia do kolumn przekazane w UpdateAsync.
            var before = await tables.ReadByKeyAsync(id, key, null, true, ct, lockRow: true);
            if (before.Items.FirstOrDefault() is not { } oldRow) return NotFound();
            await tables.UpdateAsync(id, key, values, EmployeeId, IsAdmin, ct);
            var after = await tables.ReadByKeyAsync(id, key, null, true, ct);
            await SaveChangeBuffer(id, table.Name, key, "UPDATE", new { before = oldRow, after = after.Items.Single() }, ct);
            await transaction.CommitAsync(ct);
        }
        await audit.WriteAsync("ROW_UPDATE", table.Name, new { recordKey = key, fields = FieldNames(values) }, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/rows/{key}/activity")]
    public async Task<IActionResult> RecordActivity(Guid id, string key, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        if (!IsAdmin && !await access.HasAsync(User, "records.history", ct)) return Forbid();
        if ((await tables.ReadByKeyAsync(id, key, EmployeeId, IsAdmin, ct)).Total == 0) return NotFound();
        var table = await tables.GetTable(id, ct);
        var events = await db.AuditEvents.AsNoTracking().Where(item => item.TableName == table.Name)
            .OrderByDescending(item => item.CreatedAt).Take(2000).ToListAsync(ct);
        var matchingEvents = events.Where(item =>
        {
            try
            {
                using var details = System.Text.Json.JsonDocument.Parse(item.Details);
                static bool EqualsKey(System.Text.Json.JsonElement value, string expected) =>
                    string.Equals(value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() : value.ToString(), expected, StringComparison.Ordinal);
                var root = details.RootElement;
                if (root.TryGetProperty("recordKey", out var value) && EqualsKey(value, key)) return true;
                if (root.TryGetProperty("records", out var records) && records.ValueKind == System.Text.Json.JsonValueKind.Array)
                    return records.EnumerateArray().Any(record =>
                        record.TryGetProperty("recordKey", out var oldKey) && EqualsKey(oldKey, key) ||
                        record.TryGetProperty("newRecordKey", out var newKey) && EqualsKey(newKey, key));
                return false;
            }
            catch (System.Text.Json.JsonException) { return false; }
        }).Take(100).ToList();
        var employeeIds = matchingEvents.Select(item => item.Actor is { } actor && actor.StartsWith("employee:", StringComparison.Ordinal) && Guid.TryParse(actor[9..], out var employeeId) ? (Guid?)employeeId : null).Where(value => value.HasValue).Select(value => value!.Value).Distinct().ToList();
        var employees = await db.Employees.AsNoTracking().Where(employee => employeeIds.Contains(employee.Id)).ToDictionaryAsync(employee => employee.Id, ct);
        var matching = matchingEvents.Select(item =>
        {
            var employeeId = item.Actor is { } actor && actor.StartsWith("employee:", StringComparison.Ordinal) && Guid.TryParse(actor[9..], out var parsedId) ? parsedId : Guid.Empty;
            employees.TryGetValue(employeeId, out var employee);
            return new { item.Id, Actor = employee is null ? "Administrator" : $"{employee.FirstName} {employee.LastName}".Trim(), item.Operation, item.Details, item.CreatedAt };
        }).ToList();
        var attachments = await db.RecordAttachments.AsNoTracking().Where(item => item.ManagedTableId == id && item.RecordKey == key)
            .OrderByDescending(item => item.CreatedAt).Select(item => new { item.Id, item.FileName, item.CreatedAt, item.ResourceUrl }).ToListAsync(ct);
        return Ok(new { events = matching, attachments });
    }

    [HttpGet("{id:guid}/rows/{key}/attachments")]
    public async Task<IActionResult> Attachments(Guid id, string key, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        var record = await tables.ReadByKeyAsync(id, key, EmployeeId, IsAdmin, ct);
        if (record.Total == 0) return NotFound();
        var items = await db.RecordAttachments.AsNoTracking().Where(item => item.ManagedTableId == id && item.RecordKey == key)
            .OrderByDescending(item => item.CreatedAt).Select(item => new { item.Id, item.FileName, item.ContentType, item.Length, item.CreatedAt, item.ResourceUrl }).ToListAsync(ct);
        return Ok(items);
    }

    [HttpPost("{id:guid}/rows/{key}/attachments/link")]
    public async Task<IActionResult> AddResourceLink(Guid id, string key, [FromBody] RecordResourceLinkRequest request, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        if (!await access.HasAsync(User, "records.edit", ct) && !await access.HasAsync(User, "records.create", ct)) return Forbid();
        var record = await tables.ReadByKeyAsync(id, key, EmployeeId, IsAdmin, ct);
        if (record.Total == 0) return NotFound();
        var name = (request.Name ?? "").Trim();
        if (name.Length is < 1 or > 255) return BadRequest(new { message = "Podaj nazwę zasobu (maksymalnie 255 znaków)." });
        if (!Uri.TryCreate(request.Url?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(uri.Host))
            return BadRequest(new { message = "Wklej pełny, bezpieczny link HTTPS do zasobu." });
        var item = new RecordAttachment { ManagedTableId = id, RecordKey = key, FileName = name, ContentType = "application/octet-stream", Length = 0, Content = [], ResourceUrl = uri.ToString(), UploadedBy = EmployeeId };
        db.RecordAttachments.Add(item); await db.SaveChangesAsync(ct);
        var table = await tables.GetTable(id, ct); await audit.WriteAsync("ATTACHMENT_LINK", table.Name, new { recordKey = key, name, item.Id }, ct);
        return CreatedAtAction(nameof(Attachments), new { id, key }, new { item.Id, item.FileName, item.ContentType, item.Length, item.CreatedAt, item.ResourceUrl });
    }

    [HttpPost("{id:guid}/rows/{key}/attachments")]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> UploadAttachment(Guid id, string key, IFormFile file, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        if (!await access.HasAsync(User, "records.edit", ct) && !await access.HasAsync(User, "records.create", ct)) return Forbid();
        var record = await tables.ReadByKeyAsync(id, key, EmployeeId, IsAdmin, ct);
        if (record.Total == 0) return NotFound();
        if (file is null || file.Length is <= 0 or > 15 * 1024 * 1024) return BadRequest(new { message = "Plik musi mieć od 1 B do 15 MB." });
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var allowed = new Dictionary<string, (string ContentType, byte[] Signature)>
        {
            [".pdf"] = ("application/pdf", [0x25,0x50,0x44,0x46]),
            [".jpg"] = ("image/jpeg", [0xff,0xd8,0xff]), [".jpeg"] = ("image/jpeg", [0xff,0xd8,0xff]),
            [".png"] = ("image/png", [0x89,0x50,0x4e,0x47,0x0d,0x0a,0x1a,0x0a])
        };
        if (!allowed.TryGetValue(extension, out var type)) return BadRequest(new { message = "Dozwolone formaty: PDF, JPG, JPEG i PNG." });
        await using var stream = new MemoryStream(); await file.CopyToAsync(stream, ct); var content = stream.ToArray();
        if (content.Length < type.Signature.Length || !content.AsSpan(0, type.Signature.Length).SequenceEqual(type.Signature))
            return BadRequest(new { message = "Zawartość pliku nie odpowiada jego rozszerzeniu." });
        var name = Path.GetFileName(file.FileName.Replace('\\', '/')).Replace("\r", "").Replace("\n", "").Trim();
        if (name.Length > 255) name = name[^255..];
        var item = new RecordAttachment { ManagedTableId = id, RecordKey = key, FileName = name, ContentType = type.ContentType, Length = content.Length, Content = content, UploadedBy = EmployeeId };
        db.RecordAttachments.Add(item); await db.SaveChangesAsync(ct);
        var table = await tables.GetTable(id, ct); await audit.WriteAsync("ATTACHMENT_UPLOAD", table.Name, new { recordKey = key, fileName = name, item.Id }, ct);
        return CreatedAtAction(nameof(DownloadAttachment), new { id, key, attachmentId = item.Id }, new { item.Id, item.FileName, item.ContentType, item.Length, item.CreatedAt });
    }

    [HttpGet("{id:guid}/rows/{key}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(Guid id, string key, Guid attachmentId, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        if ((await tables.ReadByKeyAsync(id, key, null, true, ct)).Total == 0) return NotFound();
        var item = await db.RecordAttachments.AsNoTracking().SingleOrDefaultAsync(value => value.Id == attachmentId && value.ManagedTableId == id && value.RecordKey == key, ct);
        if (item is null) return NotFound();
        if (item.ResourceUrl is not null) return BadRequest(new { message = "Ten zasób jest dostępny przez link." });
        return File(item.Content, item.ContentType, item.FileName);
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> PreviewAttachment(Guid id, Guid attachmentId, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        var item = await db.RecordAttachments.AsNoTracking().SingleOrDefaultAsync(value => value.Id == attachmentId && value.ManagedTableId == id, ct);
        if (item is null) return NotFound();
        if ((await tables.ReadByKeyAsync(id, item.RecordKey, null, true, ct)).Total == 0) return NotFound();
        if (item.ResourceUrl is not null) return Redirect(item.ResourceUrl);
        return File(item.Content, item.ContentType, enableRangeProcessing: true);
    }

    [HttpDelete("{id:guid}/rows/{key}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DeleteAttachment(Guid id, string key, Guid attachmentId, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        if (!await access.HasAsync(User, "records.edit", ct)) return Forbid();
        if ((await tables.ReadByKeyAsync(id, key, null, true, ct)).Total == 0) return NotFound();
        var item = await db.RecordAttachments.SingleOrDefaultAsync(value => value.Id == attachmentId && value.ManagedTableId == id && value.RecordKey == key, ct);
        if (item is null) return NotFound();
        db.RecordAttachments.Remove(item); await db.SaveChangesAsync(ct); var table = await tables.GetTable(id, ct); await audit.WriteAsync("ATTACHMENT_DELETE", table.Name, new { recordKey = key, fileName = item.FileName, item.Id }, ct); return NoContent();
    }

    [HttpPost("{id:guid}/rows/archive-batch")]
    public async Task<IActionResult> ArchiveBatch(Guid id, [FromBody] List<ArchiveBatchItem> items, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct); if (!await access.HasAsync(User, "records.archive", ct)) return Forbid(); var table = await tables.GetTable(id, ct);
        if (!table.Columns.Any(column => column.IsPrimaryKey)) throw new InvalidOperationException("Tabela wymaga klucza głównego.");
        List<object> createdIds;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var beforeRows = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
            // Pary mogą przyjść w różnej kolejności. Zakładamy blokady według klucza, żeby paczki
            // z tymi samymi wierszami nie zajmowały ich w odwrotnej kolejności.
            foreach (var archiveItem in items.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                var current = await tables.ReadByKeyAsync(id, archiveItem.Key, null, true, ct, lockRow: true);
                if (current.Items.FirstOrDefault() is not { } row) return NotFound(new { message = $"Rekord {archiveItem.Key} nie istnieje." });
                beforeRows[archiveItem.Key] = row;
            }
            // Po zmianie odczytujemy obie wersje, aby migawka zawierała wartości nadane przez bazę.
            createdIds = await tables.ApplyArchiveBatchAsync(id, items, EmployeeId, IsAdmin, ct);
            var setting = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(item => item.Id == 1, ct);
            var retentionDays = setting?.DataBufferDays ?? 3;
            var now = DateTimeOffset.UtcNow;
            foreach (var (archiveItem, index) in items.Select((value, index) => (value, index)))
            {
                var newKey = Convert.ToString(createdIds[index], System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
                var archived = await tables.ReadByKeyAsync(id, archiveItem.Key, null, true, ct);
                var successor = await tables.ReadByKeyAsync(id, newKey, null, true, ct);
                db.RecordChangeSnapshots.Add(new RecordChangeSnapshot
                {
                    ManagedTableId = id, TableName = table.Name, RecordKey = archiveItem.Key, Operation = "ARCHIVE",
                    ValuesJson = JsonSerializer.Serialize(new { before = beforeRows[archiveItem.Key], archived = archived.Items.Single(), newRecordKey = newKey, newRecord = successor.Items.Single() }),
                    Actor = User.FindFirst("employee_id")?.Value is { } employeeId ? "employee:" + employeeId : "Administrator",
                    CreatedAt = now, ExpiresAt = now.AddDays(retentionDays)
                });
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await audit.WriteAsync("ROW_ARCHIVE_BATCH", table.Name, new { count = items.Count, records = items.Select((item, index) => new { recordKey = item.Key, newRecordKey = Convert.ToString(createdIds.ElementAtOrDefault(index), System.Globalization.CultureInfo.InvariantCulture) }) }, ct); return Ok(new { createdIds });
    }
    [HttpDelete("{id:guid}/rows/{key}")]
    public async Task<IActionResult> Delete(Guid id, string key, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct);
        if (!await access.HasAsync(User, "records.delete", ct)) return Forbid();
        var table = await tables.GetTable(id, ct);
        DateTimeOffset recoverableUntil;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var before = await tables.ReadByKeyAsync(id, key, null, true, ct, lockRow: true);
            if (before.Items.FirstOrDefault() is not { } row) return NotFound();
            await tables.DeleteRowAsync(id, key, ct);
            recoverableUntil = await SaveChangeBuffer(id, table.Name, key, "DELETE", row, ct);
            await transaction.CommitAsync(ct);
        }
        await audit.WriteAsync("ROW_DELETE", table.Name,
            new { recordKey = key, keyField = table.Columns.SingleOrDefault(column => column.IsPrimaryKey)?.Name, recoverableUntil }, ct);
        return NoContent();
    }

    private async Task<DateTimeOffset> SaveChangeBuffer(Guid tableId, string tableName, string key, string operation, object values, CancellationToken ct)
    {
        var settings = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(item => item.Id == 1, ct);
        var days = operation is "DELETE" or "RESTORE_UNDO" ? settings?.DataBufferDays ?? 3 : settings?.ModificationBufferDays ?? 3;
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddDays(days);
        var employeeId = User.FindFirst("employee_id")?.Value;
        db.RecordChangeSnapshots.Add(new RecordChangeSnapshot { ManagedTableId = tableId, TableName = tableName, RecordKey = key, Operation = operation,
            ValuesJson = System.Text.Json.JsonSerializer.Serialize(values), Actor = employeeId is null ? "Administrator" : "employee:" + employeeId,
            CreatedAt = now, ExpiresAt = expiresAt });
        await db.SaveChangesAsync(ct);
        return expiresAt;
    }

    [HttpGet("{id:guid}/archive-config")]
    public async Task<IActionResult> GetArchiveConfig(Guid id, CancellationToken ct)
    {
        await tables.EnsureAccess(id, EmployeeId, IsAdmin, ct); if (!await access.HasAsync(User, "records.archive", ct)) return Forbid(); var table = await tables.GetTable(id, ct);
        var rules = await db.ArchiveFieldRules.AsNoTracking().Where(rule => rule.ManagedTableId == id).ToDictionaryAsync(rule => rule.ColumnName, ct);
        var allowedColumns = await tables.GetAllowedColumnsAsync(id, EmployeeId, IsAdmin, ct);
        var result = table.Columns.Where(column => !column.IsPrimaryKey && !column.IsAutoIncrement && (allowedColumns is null || allowedColumns.Contains(column.Name))).Select(column =>
        {
            rules.TryGetValue(column.Name, out var rule);
            JsonElement? defaultValue = null;
            if (rule?.DefaultValueJson is { } json) { using var document = JsonDocument.Parse(json); defaultValue = document.RootElement.Clone(); }
            var newAction = rule?.NewRecordActionJson is { } action ? JsonSerializer.Deserialize<NewRecordAction>(action) : null;
            return new ArchiveFieldRuleDto(column.Name, rule?.IsEditable ?? false,
                rule?.IsAutomated ?? false, defaultValue, rule?.SourceColumnId, newAction, rule?.IsNewEditable ?? false);
        });
        return Ok(result);
    }

    [HttpPut("{id:guid}/archive-config")]
    public async Task<IActionResult> SaveArchiveConfig(Guid id, [FromBody] List<ArchiveFieldRuleDto> input, CancellationToken ct)
    {
        RequireAdmin(); var table = await tables.GetTable(id, ct);
        if (input is null) return BadRequest(new { message = "Brak konfiguracji archiwizacji." });
        var available = table.Columns.Where(column => !column.IsPrimaryKey && !column.IsAutoIncrement).ToDictionary(column => column.Name, StringComparer.Ordinal);
        if (input.Select(rule => rule.ColumnName).Distinct(StringComparer.Ordinal).Count() != input.Count || input.Any(rule => !available.ContainsKey(rule.ColumnName)))
            return BadRequest(new { message = "Konfiguracja zawiera powtórzone albo nieistniejące pola." });
        if (input.Count != available.Count)
            return BadRequest(new { message = "Struktura tabeli uległa zmianie. Wczytaj ponownie jej ustawienia." });

        foreach (var rule in input)
        {
            var column = available[rule.ColumnName];
            if (rule.IsAutomated)
                ValidateAction(column, rule.SourceColumnId.HasValue ? "copy" : "set", rule.SourceColumnId, rule.DefaultValue, table.Columns);
            if (rule.NewRecordAction is { } action)
                ValidateAction(column, action.Mode, action.SourceColumnId, action.Value, table.Columns);
        }

        var existing = await db.ArchiveFieldRules.Where(rule => rule.ManagedTableId == id).ToDictionaryAsync(rule => rule.ColumnName, ct);
        foreach (var inputRule in input)
        {
            if (!existing.Remove(inputRule.ColumnName, out var rule))
            {
                rule = new ArchiveFieldRule { ManagedTableId = id, ColumnName = inputRule.ColumnName };
                db.ArchiveFieldRules.Add(rule);
            }
            rule.IsEditable = inputRule.IsEditable;
            rule.IsNewEditable = inputRule.IsNewEditable;
            rule.IsAutomated = inputRule.IsAutomated;
            rule.SourceColumnId = rule.IsAutomated ? inputRule.SourceColumnId : null;
            rule.DefaultValueJson = rule.IsAutomated && rule.SourceColumnId == null ? inputRule.DefaultValue?.GetRawText() : null;
            rule.NewRecordActionJson = inputRule.NewRecordAction is null ? null : JsonSerializer.Serialize(inputRule.NewRecordAction);
        }
        db.ArchiveFieldRules.RemoveRange(existing.Values);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("ARCHIVE_CONFIG_CHANGE", table.Name, new { fields = input.Count }, ct);
        return NoContent();
    }

    private static void ValidateAction(ManagedColumn target, string mode, Guid? sourceId, JsonElement? value, List<ManagedColumn> columns)
    {
        if (mode == "copy")
        {
            var source = columns.Find(c => c.Id == sourceId && !c.IsPrimaryKey && !c.IsAutoIncrement);
            if (source == null || !CompatibleArchiveTypes(source.DataType, target.DataType))
                throw new ArgumentException($"Wybierz zgodne pole źródłowe dla {target.Name}.");
            return;
        }
        if (mode != "set") throw new ArgumentException("Nieznana czynność archiwizacji.");
        if (value is null || value.Value.ValueKind == JsonValueKind.Null)
        {
            if (!target.IsNullable) throw new ArgumentException($"Podaj wartość dla wymaganego pola {target.Name}.");
            return;
        }
        if (value.Value.ValueKind == JsonValueKind.String)
        {
            var token = value.Value.GetString();
            if (token == "CURRENT_DATE" && target.DataType == "DATE" || token == "CURRENT_TIME" && target.DataType == "TIME" || token == "CURRENT_TIMESTAMP" && target.DataType == "TIMESTAMP") return;
        }
        try { ValidateArchiveDefault(value.Value, target.DataType); }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or OverflowException or ArgumentException)
        {
            throw new ArgumentException($"Wartość nie pasuje do pola {target.Name}.");
        }
    }

    private static bool CompatibleArchiveTypes(string source, string target)
    {
        // PostgreSQL can safely assign between the two text types; other conversions
        // stay explicit until the UI can preview and validate them for a real record.
        static string Group(string type) => type.ToUpperInvariant() switch
        {
            "VARCHAR" or "TEXT" or "RESOURCE" => "TEXT",
            var other => other
        };
        return Group(source) == Group(target);
    }

    private static void ValidateArchiveDefault(JsonElement value, string type)
    {
        switch (type.ToUpperInvariant())
        {
            case "VARCHAR": case "TEXT": _ = value.GetString() ?? throw new ArgumentException(); break;
            case "RESOURCE": var link=value.GetString()??throw new ArgumentException(); if(!Uri.TryCreate(link,UriKind.Absolute,out var uri)||uri.Scheme!=Uri.UriSchemeHttps)throw new ArgumentException(); break;
            case "INTEGER": _ = value.GetInt32(); break;
            case "BIGINT": _ = value.GetInt64(); break;
            case "DECIMAL": case "NUMERIC": _ = value.GetDecimal(); break;
            case "DOUBLE PRECISION": _ = value.GetDouble(); break;
            case "BOOLEAN": _ = value.GetBoolean(); break;
            case "DATE": _ = DateOnly.Parse(value.GetString()!); break;
            case "TIME": _ = TimeOnly.Parse(value.GetString()!); break;
            case "TIMESTAMP": _ = DateTimeOffset.Parse(value.GetString()!); break;
            case "UUID": _ = Guid.Parse(value.GetString()!); break;
            default: throw new ArgumentException();
        }
    }

    [HttpPost("{id:guid}/columns")]
    public async Task<IActionResult> AddColumn(Guid id, ColumnInput input, CancellationToken ct) { if (!await CanManageStructure(id, "tables.columns.add", ct)) return Forbid(); await tables.AddColumnAsync(id, input, ct); await audit.WriteAsync("SCHEMA_ADD_COLUMN", (await tables.GetTable(id, ct)).Name, new { input.Name }, ct); return NoContent(); }
    [HttpPatch("{id:guid}/columns/order")]
    public async Task<IActionResult> ReorderColumns(Guid id, [FromBody] List<string> names, CancellationToken ct) { if (!await CanManageStructure(id, "tables.columns.reorder", ct)) return Forbid(); await tables.ReorderColumnsAsync(id, names, ct); await audit.WriteAsync("SCHEMA_REORDER_COLUMNS", (await tables.GetTable(id, ct)).Name, new { count = names.Count }, ct); return NoContent(); }
    [HttpDelete("{id:guid}/columns/{name}")]
    public async Task<IActionResult> DropColumn(Guid id, string name, [FromQuery] bool confirmDataLoss, CancellationToken ct) { if (!await CanManageStructure(id, "tables.columns.delete", ct)) return Forbid(); if (!confirmDataLoss) return BadRequest(new { message = "Operacja usuwa wartości tej kolumny. Ustaw confirmDataLoss=true po potwierdzeniu." }); await tables.DropColumnAsync(id, name, ct); await audit.WriteAsync("SCHEMA_DROP_COLUMN", null, new { name }, ct); return NoContent(); }
    [HttpPatch("{id:guid}/columns/{name}/rename")]
    public async Task<IActionResult> RenameColumn(Guid id, string name, [FromBody] RenameRequest body, CancellationToken ct) { if (!await CanManageStructure(id, "tables.columns.rename", ct)) return Forbid(); await tables.RenameColumnAsync(id, name, body.NewName, ct); await audit.WriteAsync("SCHEMA_RENAME_COLUMN", null, new { name, body.NewName }, ct); return NoContent(); }
    [HttpPatch("{id:guid}/columns/{name}/type")]
    public async Task<IActionResult> ChangeType(Guid id, string name, [FromBody] TypeRequest body, CancellationToken ct) { if (!await CanManageStructure(id, "tables.columns.type", ct)) return Forbid(); var result = await tables.ChangeTypeAsync(id, name, body.DataType, ct); await audit.WriteAsync("SCHEMA_CHANGE_TYPE", null, new { name, body.DataType, result.ClearedValues, result.NullabilityRelaxed, result.DefaultRemoved }, ct); return Ok(result); }
    [HttpPatch("{id:guid}/columns/{name}/properties")]
    public async Task<IActionResult> UpdateColumnProperties(Guid id, string name, [FromBody] ColumnPropertiesInput body, CancellationToken ct) { if (!await CanManageStructure(id, "tables.columns.properties", ct)) return Forbid(); await tables.UpdateColumnPropertiesAsync(id, name, body, ct); await audit.WriteAsync("SCHEMA_COLUMN_PROPERTIES", null, new { name }, ct); return NoContent(); }
    [HttpGet("archive"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> ArchivedTables(CancellationToken ct) =>
        Ok(await db.ManagedTables.AsNoTracking().Where(table => table.ArchivedAt != null)
            .OrderByDescending(table => table.ArchivedAt).Select(table => new {
                table.Id, table.Name, table.Description, table.ArchivedAt, ColumnCount = table.Columns.Count
            }).ToListAsync(ct));

    [HttpPost("{id:guid}/archive"), Authorize(Roles = "Admin")]
    public Task<IActionResult> ArchiveTable(Guid id, CancellationToken ct) => SetTableArchiveAsync(id, true, ct);

    [HttpPost("{id:guid}/restore"), Authorize(Roles = "Admin")]
    public Task<IActionResult> RestoreTable(Guid id, CancellationToken ct) => SetTableArchiveAsync(id, false, ct);

    private async Task<IActionResult> SetTableArchiveAsync(Guid id, bool archive, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var table = await db.ManagedTables.Where(item => item.Id == id)
            .Select(item => new { item.Name }).SingleOrDefaultAsync(ct);
        if (table is null) return NotFound();

        // Zmieniamy katalog, więc identyfikator tabeli, relacja PostgreSQL i przydziały pozostają te same.
        DateTimeOffset? archivedAt = archive ? DateTimeOffset.UtcNow : null;
        var changed = await db.ManagedTables.Where(item => item.Id == id && (item.ArchivedAt == null) == archive)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.ArchivedAt, archivedAt), ct);
        if (changed > 0)
            await audit.WriteAsync(archive ? "TABLE_ARCHIVE" : "TABLE_RESTORE", table.Name, new { Id = id }, ct);
        await transaction.CommitAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteTable(Guid id, [FromQuery] bool confirmDataLoss, CancellationToken ct) { RequireAdmin(); if (!confirmDataLoss) return BadRequest(new { message = "Operacja usuwa tabelę i wszystkie rekordy. Wymagane confirmDataLoss=true." }); var t = await tables.GetTable(id, ct); await tables.DeleteTableAsync(id, ct); await audit.WriteAsync("TABLE_DELETE", t.Name, new { t.Id }, ct); return NoContent(); }

}
public sealed record RenameRequest(string NewName);
public sealed record UpdateTableInput(string Name, string Description);
public sealed record TypeRequest(string DataType);
