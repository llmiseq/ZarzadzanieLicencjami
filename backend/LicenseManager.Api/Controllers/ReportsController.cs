using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LicenseManager.Api.Controllers;

public record ReportJoin(Guid TableId, string SourceKey, string TargetKey, string[] Columns);
public record ReportRequest(
    Guid TableId, string Title, string[] Columns, string? Search, ReportJoin? Join,
    List<FilterInput>? Filters = null, string FilterLogic = "AND", bool ShowHeaders = true,
    string Orientation = "landscape", string Paper = "A4", string? ReportDateTimeLocal = null, bool IncludeResources = false, bool OnlyCurrent = true, string[]? SelectedKeys = null);

[Authorize, ApiController, Route("api/reports")]
public sealed class ReportsController(DynamicTableService tables, IConfiguration config, AuditService audit, AppDbContext db, EmployeeAccessService access) : ControllerBase
{
    private bool Admin => User.IsInRole("Admin");
    private Guid? Employee => Guid.TryParse(User.FindFirst("employee_id")?.Value, out var id) ? id : null;
    private NpgsqlConnection Connection() => new(config.GetConnectionString("Default"));
    private static string Q(string name) => new NpgsqlCommandBuilder().QuoteIdentifier(name);
    private static ManagedColumn Field(ManagedTable table, string name) =>
        table.Columns.SingleOrDefault(c => c.Name == name) ?? throw new ArgumentException("Wybrana kolumna już nie istnieje.");
    private static string Signature(Guid id) => $"LM-{id:N}";
    private static string PgType(string type) => type switch
    {
        "VARCHAR" => "varchar", "TEXT" => "text", "RESOURCE" => "varchar", "INTEGER" => "integer", "BIGINT" => "bigint",
        "DECIMAL" or "NUMERIC" => "numeric", "DOUBLE PRECISION" => "double precision", "BOOLEAN" => "boolean",
        "DATE" => "date", "TIME" => "time without time zone", "TIMESTAMP" => "timestamp with time zone", "UUID" => "uuid",
        _ => throw new ArgumentException("Nieobsługiwany typ pola filtra.")
    };
    private static NpgsqlParameter TypedParameter(string name, string value, string type) => type switch
    {
        "INTEGER" => new(name, NpgsqlDbType.Integer) { Value = int.Parse(value, CultureInfo.InvariantCulture) },
        "BIGINT" => new(name, NpgsqlDbType.Bigint) { Value = long.Parse(value, CultureInfo.InvariantCulture) },
        "DECIMAL" or "NUMERIC" => new(name, NpgsqlDbType.Numeric) { Value = decimal.Parse(value, CultureInfo.InvariantCulture) },
        "DOUBLE PRECISION" => new(name, NpgsqlDbType.Double) { Value = double.Parse(value, CultureInfo.InvariantCulture) },
        "DATE" => new(name, NpgsqlDbType.Date) { Value = DateOnly.Parse(value, CultureInfo.InvariantCulture) },
        "TIME" => new(name, NpgsqlDbType.Time) { Value = TimeOnly.Parse(value, CultureInfo.InvariantCulture) },
        "TIMESTAMP" => new(name, NpgsqlDbType.TimestampTz) { Value = DateTimeOffset.Parse(value, CultureInfo.InvariantCulture).ToUniversalTime() },
        "BOOLEAN" => new(name, NpgsqlDbType.Boolean) { Value = bool.Parse(value) },
        "UUID" => new(name, NpgsqlDbType.Uuid) { Value = Guid.Parse(value) },
        _ => new(name, NpgsqlDbType.Text) { Value = value }
    };

    [HttpPost]
    public async Task<IActionResult> Create(ReportRequest request, CancellationToken ct)
    {
        if (!await access.HasAsync(User, request.Join is null ? "export.pdf" : "export.expert", ct)) return Forbid();
        var allowed = await tables.ListAsync(Employee, Admin, ct);
        var source = allowed.Find(t => t.Id == request.TableId);
        if (source is null) return Forbid();
        if (request.Columns is not { Length: > 0 } || request.Title?.Trim().Length is not (> 0 and <= 100)
            || request.Search?.Length > 200 || request.Columns.Length + (request.Join?.Columns?.Length ?? 0) > 50
            || request.Orientation is not ("landscape" or "portrait") || request.Paper is not ("A4" or "A3")
            || request.FilterLogic is not ("AND" or "OR") || (request.Filters?.Count ?? 0) > 30 || (request.SelectedKeys?.Length ?? 0) > 1000)
            return BadRequest(new { message = "Sprawdź tytuł, filtry i ustawienia dokumentu. Raport może zawierać do 50 kolumn." });

        var generalSettings = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, ct);
        var timeZoneId = generalSettings?.TimeZoneId ?? "Europe/Warsaw";
        var locationName = generalSettings?.LocationName ?? "Warszawa";
        TimeZoneInfo reportZone;
        try { reportZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { reportZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw"); timeZoneId = "Europe/Warsaw"; locationName = "Warszawa"; }
        var generatedAtUtc = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(request.ReportDateTimeLocal))
        {
            if (!DateTime.TryParseExact(request.ReportDateTimeLocal, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var selectedLocal))
                return BadRequest(new { message = "Podaj prawidłową datę i godzinę raportu." });
            selectedLocal = DateTime.SpecifyKind(selectedLocal, DateTimeKind.Unspecified);
            if (reportZone.IsInvalidTime(selectedLocal))
                return BadRequest(new { message = $"Ta godzina nie istnieje w strefie {locationName} z powodu zmiany czasu. Wybierz inną godzinę." });
            var selectedOffset = reportZone.IsAmbiguousTime(selectedLocal)
                ? reportZone.GetAmbiguousTimeOffsets(selectedLocal).Max()
                : reportZone.GetUtcOffset(selectedLocal);
            generatedAtUtc = new DateTimeOffset(selectedLocal, selectedOffset).ToUniversalTime();
        }

        var headers = new List<string>();
        var selected = new List<(ManagedTable Table, ManagedColumn Column)>();
        var sources = new List<Guid> { source.Id };
        void AddFields(ManagedTable table, string[] names)
        {
            foreach (var name in names)
            {
                var column = Field(table, name);
                if (selected.Any(x => x.Table.Id == table.Id && x.Column.Name == name))
                    throw new ArgumentException("To samo pole wybrano więcej niż raz.");
                selected.Add((table, column));
                headers.Add(request.Join is null ? column.Name : table.Name + "." + column.Name);
            }
        }
        try { AddFields(source, request.Columns); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }

        var clauses = new List<string>();
        var from = Q(source.Name) + " s";
        if (request.SelectedKeys is { Length: > 0 } selectedKeys)
        {
            var primaryKey = source.Columns.SingleOrDefault(column => column.IsPrimaryKey);
            if (primaryKey is null) return BadRequest(new { message = "Aby wybrać pojedyncze rekordy, tabela musi udostępniać klucz główny." });
            clauses.Add($"s.{Q(primaryKey.Name)}::text = ANY(@selectedRecordKeys)");
        }
        var activeSetting = await db.TableViewSettings.AsNoTracking().SingleOrDefaultAsync(item => item.ManagedTableId == source.Id, ct);
        var activeSource = source.Columns.SingleOrDefault(column => column.Name == activeSetting?.ActiveColumnName && column.DataType == "BOOLEAN")
            ?? source.Columns.FirstOrDefault(column => column.DataType == "BOOLEAN" && new[] { "czy_aktualne", "is_current", "active", "is_active", "aktywne" }.Contains(column.Name, StringComparer.OrdinalIgnoreCase));
        if (request.OnlyCurrent && activeSource is not null) clauses.Add($"s.{Q(activeSource.Name)} = TRUE");
        if (request.Join is { } join)
        {
            var target = allowed.Find(t => t.Id == join.TableId);
            if (target is null) return Forbid();
            if (target.Id == source.Id || join.Columns is not { Length: > 0 })
                return BadRequest(new { message = "Wybierz inną tabelę i przynajmniej jedno pole do raportu." });
            ManagedColumn left, right;
            try { left = Field(source, join.SourceKey); right = Field(target, join.TargetKey); AddFields(target, join.Columns); }
            catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
            if (left.DataType != right.DataType || !(right.IsUnique || right.IsPrimaryKey))
                return BadRequest(new { message = "Pola łączące muszą mieć zgodny typ, a pole drugiej tabeli musi być unikalne." });
            sources.Add(target.Id);
            var targetActiveSetting = await db.TableViewSettings.AsNoTracking().SingleOrDefaultAsync(item => item.ManagedTableId == target.Id, ct);
            var activeTarget = target.Columns.SingleOrDefault(column => column.Name == targetActiveSetting?.ActiveColumnName && column.DataType == "BOOLEAN")
                ?? target.Columns.FirstOrDefault(column => column.DataType == "BOOLEAN" && new[] { "czy_aktualne", "is_current", "active", "is_active", "aktywne" }.Contains(column.Name, StringComparer.OrdinalIgnoreCase));
            from += $" LEFT JOIN {Q(target.Name)} t ON s.{Q(left.Name)} = t.{Q(right.Name)}" + (request.OnlyCurrent && activeTarget is not null ? $" AND t.{Q(activeTarget.Name)} = TRUE" : "");
        }

        var resourceTables = new List<ManagedTable> { source };
        if (request.Join is { } resourceJoin && allowed.FirstOrDefault(t => t.Id == resourceJoin.TableId) is { } resourceTarget) resourceTables.Add(resourceTarget);
        var keyColumns = resourceTables.Select(table => (Table: table, Column: table.Columns.SingleOrDefault(column => column.IsPrimaryKey)))
            .Where(item => item.Column is not null).Select(item => (item.Table, Column: item.Column!)).ToList();
        if (request.IncludeResources && keyColumns.Count != resourceTables.Count)
            return BadRequest(new { message = "Do dołączania zasobów każda wybrana tabela musi mieć klucz główny." });

        if (!string.IsNullOrWhiteSpace(request.Search))
            clauses.Add("(" + string.Join(" OR ", source.Columns.Select(c => $"strpos(lower(s.{Q(c.Name)}::text),lower(@term)) > 0")) + ")");
        var filterSql = new List<string>();
        var filterParams = new List<NpgsqlParameter>();
        try
        {
            foreach (var (filter, index) in (request.Filters ?? []).Select((item, index) => (item, index)))
            {
                var column = Field(source, filter.Column);
                var name = "f" + index;
                var expression = $"s.{Q(column.Name)}";
                string condition;
                switch (filter.Operator)
                {
                    case "isEmpty": condition = column.DataType is "VARCHAR" or "TEXT" or "RESOURCE" ? $"({expression} IS NULL OR {expression} = '')" : $"{expression} IS NULL"; break;
                    case "isNotEmpty": condition = column.DataType is "VARCHAR" or "TEXT" or "RESOURCE" ? $"({expression} IS NOT NULL AND {expression} <> '')" : $"{expression} IS NOT NULL"; break;
                    case "contains" when column.DataType is "VARCHAR" or "TEXT" or "RESOURCE":
                        condition = $"{expression}::text ILIKE @{name} ESCAPE '!'";
                        var escaped = filter.Value.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");
                        filterParams.Add(new NpgsqlParameter(name, NpgsqlDbType.Text) { Value = "%" + escaped + "%" });
                        break;
                    case "eq" or "neq":
                        condition = $"{expression} {(filter.Operator == "eq" ? "=" : "<>")} @{name}::{PgType(column.DataType)}";
                        filterParams.Add(TypedParameter(name, filter.Value, column.DataType));
                        break;
                    case "gt" or "gte" or "lt" or "lte" when column.DataType is "INTEGER" or "BIGINT" or "DECIMAL" or "NUMERIC" or "DOUBLE PRECISION" or "DATE" or "TIME" or "TIMESTAMP":
                        var op = filter.Operator switch { "gt" => ">", "gte" => ">=", "lt" => "<", _ => "<=" };
                        condition = $"{expression} {op} @{name}::{PgType(column.DataType)}";
                        filterParams.Add(TypedParameter(name, filter.Value, column.DataType));
                        break;
                    default: throw new ArgumentException("Operator filtra nie pasuje do typu wybranej kolumny.");
                }
                filterSql.Add(condition);
            }
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (FormatException) { return BadRequest(new { message = "Jedna z wartości filtra ma nieprawidłowy format." }); }
        catch (OverflowException) { return BadRequest(new { message = "Jedna z wartości filtra wykracza poza obsługiwany zakres." }); }
        if (filterSql.Count > 0) clauses.Add("(" + string.Join(request.FilterLogic == "OR" ? " OR " : " AND ", filterSql) + ")");
        var where = clauses.Count == 0 ? "" : " WHERE " + string.Join(" AND ", clauses);
        var order = source.Columns.FirstOrDefault(c => c.IsPrimaryKey)?.Name ?? request.Columns[0];
        var select = string.Join(",", selected.Select((item, i) => $"{(item.Table.Id == source.Id ? "s" : "t")}.{Q(item.Column.Name)} AS {Q("c" + i)}"));
        var keySelect = string.Join(",", keyColumns.Select((item, i) => $"{(item.Table.Id == source.Id ? "s" : "t")}.{Q(item.Column.Name)} AS {Q("rk" + i)}"));
        var selectWithKeys = select + (keySelect.Length > 0 ? "," + keySelect : "");
        var rows = new List<string[]>();
        var selectedRecordKeys = resourceTables.ToDictionary(table => table.Id, _ => new HashSet<string>(StringComparer.Ordinal));
        var resources = new List<Dictionary<string, string>>();
        await using var conn = Connection();
        await conn.OpenAsync(ct);
        await using (var cmd = new NpgsqlCommand($"SELECT {selectWithKeys} FROM {from}{where} ORDER BY s.{Q(order)} LIMIT 1001", conn))
        {
            if (request.SelectedKeys is { Length: > 0 } keysFilter) cmd.Parameters.AddWithValue("selectedRecordKeys", keysFilter.Distinct(StringComparer.Ordinal).ToArray());
            if (!string.IsNullOrWhiteSpace(request.Search)) cmd.Parameters.AddWithValue("term", request.Search.Trim());
            foreach (var parameter in filterParams) cmd.Parameters.Add(parameter);
            using var reader = await cmd.ExecuteReaderAsync(ct);
            var chars = 0;
            while (await reader.ReadAsync(ct))
            {
                var row = Enumerable.Range(0, selected.Count).Select(i => reader.GetValue(i) switch
                {
                    DBNull => "–", bool b => b ? "Tak" : "Nie", var value => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
                }).ToArray();
                if (request.IncludeResources)
                {
                    for (var i = 0; i < keyColumns.Count; i++)
                    {
                        var keyValue = reader.GetValue(selected.Count + i);
                        if (keyValue is not DBNull) selectedRecordKeys[keyColumns[i].Table.Id].Add(Convert.ToString(keyValue, CultureInfo.InvariantCulture)!);
                    }
                }
                chars += row.Sum(v => v.Length);
                if (rows.Count == 1000 || chars > 250000 || row.Any(v => v.Length > 8000))
                    return BadRequest(new { message = "Raport jest zbyt obszerny. Zawęź warunki lub wybierz mniej pól." });
                rows.Add(row);
            }
        }

        if (request.IncludeResources)
        {
            foreach (var table in resourceTables)
            {
                var keys = selectedRecordKeys[table.Id].ToArray();
                if (keys.Length == 0) continue;
                var primaryKey = table.Columns.Single(column => column.IsPrimaryKey);
                var resourceColumns = table.Columns.Where(column => column.DataType == "RESOURCE").ToList();
                if (resourceColumns.Count > 0)
                {
                    var linkSelect = string.Join(",", resourceColumns.Select(column => Q(column.Name) + "::text"));
                    await using var linkCommand = new NpgsqlCommand($"SELECT {Q(primaryKey.Name)}::text,{linkSelect} FROM {Q(table.Name)} WHERE {Q(primaryKey.Name)}::text = ANY(@keys)", conn);
                    linkCommand.Parameters.Add(new NpgsqlParameter("keys", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = keys });
                    using var linkReader = await linkCommand.ExecuteReaderAsync(ct);
                    while (await linkReader.ReadAsync(ct))
                        for (var columnIndex = 0; columnIndex < resourceColumns.Count; columnIndex++)
                            if (!linkReader.IsDBNull(columnIndex + 1) && Uri.TryCreate(linkReader.GetString(columnIndex + 1), UriKind.Absolute, out var link) && link.Scheme == Uri.UriSchemeHttps)
                                resources.Add(new Dictionary<string, string> { ["name"] = table.Name + "." + resourceColumns[columnIndex].Name, ["url"] = link.ToString(), ["contentType"] = "link", ["content"] = "" });
                }
                var attachments = await db.RecordAttachments.AsNoTracking()
                    .Where(item => item.ManagedTableId == table.Id && keys.Contains(item.RecordKey))
                    .OrderBy(item => item.CreatedAt)
                    .Select(item => new { item.FileName, item.ContentType, item.ResourceUrl, item.Content, item.Length })
                    .ToListAsync(ct);
                foreach (var attachment in attachments)
                {
                    if (resources.Count >= 50) return BadRequest(new { message = "Wybrane rekordy mają ponad 50 zasobów. Zawęź filtry i przygotuj mniejszy raport." });
                    if (attachment.ResourceUrl is { } url)
                        resources.Add(new Dictionary<string, string> { ["name"] = attachment.FileName, ["url"] = url, ["contentType"] = "link", ["content"] = "" });
                    else if (attachment.Length > 0)
                        resources.Add(new Dictionary<string, string> { ["name"] = attachment.FileName, ["url"] = "", ["contentType"] = attachment.ContentType, ["content"] = Convert.ToBase64String(attachment.Content) });
                }
            }
            if (resources.Count > 50) return BadRequest(new { message = "Wybrane rekordy mają ponad 50 zasobów. Zawęź filtry i przygotuj mniejszy raport." });
            var resourceBytes = resources.Sum(item => item["content"].Length * 3L / 4L);
            if (resourceBytes > 30 * 1024 * 1024) return BadRequest(new { message = "Załączone pliki przekraczają 30 MB. Zawęź filtry raportu." });
        }

        var id = Guid.NewGuid();
        var created = DateTime.UtcNow;
        var employee = Employee.HasValue ? await db.Employees.AsNoTracking().SingleOrDefaultAsync(e => e.Id == Employee.Value, ct) : null;
        var snapshot = new
        {
            title = request.Title.Trim(), source = string.Join(" + ", allowed.Where(t => sources.Contains(t.Id)).Select(t => t.Name)),
            signature = Signature(id), date = generatedAtUtc.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture),
            localDate = TimeZoneInfo.ConvertTime(generatedAtUtc, reportZone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + " " + locationName,
            timeZoneId,
            employee = employee is null ? "Administrator" : $"{employee.FirstName} {employee.LastName}".Trim(),
            department = employee?.Department ?? "", orientation = request.Orientation, paper = request.Paper,
            showHeaders = request.ShowHeaders, headers, rows, resources
        };
        var start = new ProcessStartInfo(config["ReportPython"] ?? "python3") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Reports", "render.py"));
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Nie można uruchomić generatora PDF.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        using var stop = timeout.Token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } });
        using var bytes = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(bytes, timeout.Token);
        await JsonSerializer.SerializeAsync(process.StandardInput.BaseStream, snapshot, cancellationToken: timeout.Token);
        process.StandardInput.Close();
        await Task.WhenAll(copy, process.WaitForExitAsync(timeout.Token));
        if (process.ExitCode != 0) throw new InvalidOperationException("PDF generation failed.");
        await using var insert = new NpgsqlCommand("INSERT INTO _lm_reports(id,created,title,sources,employee,pdf) VALUES (@id,@created,@title,@sources,@employee,@pdf)", conn);
        insert.Parameters.AddWithValue("id", id);
        insert.Parameters.AddWithValue("created", created);
        insert.Parameters.AddWithValue("title", snapshot.title);
        insert.Parameters.AddWithValue("sources", sources.ToArray());
        insert.Parameters.AddWithValue("employee", NpgsqlDbType.Uuid, (object?)Employee ?? DBNull.Value);
        insert.Parameters.AddWithValue("pdf", bytes.ToArray());
        await insert.ExecuteNonQueryAsync(ct);
        await audit.WriteAsync("REPORT_CREATED", source.Name, new { id, count = rows.Count }, ct);
        return File(bytes.ToArray(), "application/pdf", Signature(id) + ".pdf");
    }

    [HttpGet]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Archive(Guid? id, CancellationToken ct)
    {
        if (id.HasValue)
        {
            if (!await access.HasAsync(User, "archive.documents.download", ct) && !await access.HasAsync(User, "archive.documents", ct)) return Forbid();
        }
        else if (!await access.HasAsync(User, "archive.documents.preview", ct) && !await access.HasAsync(User, "archive.documents.download", ct) && !await access.HasAsync(User, "archive.documents", ct)) return Forbid();
        await using var conn = Connection();
        await conn.OpenAsync(ct);
        var select = id.HasValue ? "pdf" : "id,created,title";
        await using var cmd = new NpgsqlCommand($"SELECT {select} FROM _lm_reports WHERE TRUE " + (id.HasValue ? "AND id=@id" : "ORDER BY created DESC"), conn);
        if (id.HasValue) cmd.Parameters.AddWithValue("id", id.Value);
        using var reader = await cmd.ExecuteReaderAsync(ct);
        if (id.HasValue) return await reader.ReadAsync(ct) ? File(reader.GetFieldValue<byte[]>(0), "application/pdf", Signature(id.Value) + ".pdf") : NotFound();
        var list = new List<object>();
        while (await reader.ReadAsync(ct)) list.Add(new { id = reader.GetGuid(0), created = reader.GetDateTime(1), title = reader.GetString(2), signature = Signature(reader.GetGuid(0)) });
        return Ok(list);
    }

    [HttpGet("{id:guid}/preview")]
    public async Task<IActionResult> Preview(Guid id, CancellationToken ct)
    {
        if (!await access.HasAsync(User, "archive.documents.preview", ct) && !await access.HasAsync(User, "archive.documents.download", ct) && !await access.HasAsync(User, "archive.documents", ct)) return Forbid();
        await using var conn = Connection();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT pdf FROM _lm_reports WHERE id=@id", conn);
        cmd.Parameters.AddWithValue("id", id);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is byte[] pdf ? File(pdf, "application/pdf") : NotFound();
    }
}
