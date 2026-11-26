using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace LicenseManager.Api.Services;

public sealed record ColumnInput(string Name, string DataType, bool IsPrimaryKey = false, bool IsAutoIncrement = false, bool IsNullable = true, bool IsUnique = false, string? DefaultValue = null, List<string>? Options = null);
public sealed record ColumnPropertiesInput(bool IsPrimaryKey, bool IsNullable, bool IsUnique, string? DefaultValue);
public sealed record CreateTableInput(string Name, string Description, List<ColumnInput> Columns);
public sealed record PageResult(List<Dictionary<string, object?>> Items, int Page, int PageSize, long Total);
public sealed record FilterInput(string Column, string Operator, string Value);
public sealed record TypeChangeResult(long ClearedValues, bool NullabilityRelaxed, bool DefaultRemoved);
public sealed record ArchiveBatchItem(string Key, JsonElement ArchivedValues, JsonElement NewValues);

/// <summary>Owns the metadata-validated PostgreSQL operations for administrator-defined tables.</summary>
// Buduje zapytania do fizycznych tabel opisanych przez metadane w katalogu.
public sealed class DynamicTableService(AppDbContext db, IConfiguration config)
{
    private sealed record StoredHistoryRelation(Guid TargetTableId, string SourceColumnName, string TargetColumnName, string Label);
    // Dynamic identifiers cannot be SQL parameters, so validate against this allow-list
    // before quoting them. Values remain parameterized separately in every query.
    private static readonly Regex Identifier = new("^[a-zA-Z][a-zA-Z0-9_]{0,62}$", RegexOptions.Compiled);
    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["VARCHAR"] = "varchar(500)", ["TEXT"] = "text", ["RESOURCE"] = "varchar(2048)", ["CHOICE"] = "varchar(500)", ["INTEGER"] = "integer", ["BIGINT"] = "bigint",
        ["DECIMAL"] = "numeric(18,4)", ["NUMERIC"] = "numeric(18,4)", ["DOUBLE PRECISION"] = "double precision", ["BOOLEAN"] = "boolean",
        ["DATE"] = "date", ["TIME"] = "time without time zone", ["TIMESTAMP"] = "timestamp with time zone", ["UUID"] = "uuid"
    };

    private NpgsqlConnection Connection => new(config.GetConnectionString("Default"));
    private static string Q(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    // Membership replaces the personal table list. Personal column limits still narrow a shared table.
    internal IQueryable<ManagedTable> ActiveTablesFor(Guid? employeeId) =>
        db.ManagedTables.Where(table => table.ArchivedAt == null && db.Employees.Any(employee =>
            employee.Id == employeeId && !employee.IsArchived &&
            (employee.WorkgroupId.HasValue
                ? db.WorkgroupTables.Any(link => link.WorkgroupId == employee.WorkgroupId && link.ManagedTableId == table.Id)
                : db.TableGrants.Any(grant => grant.EmployeeId == employee.Id && grant.ManagedTableId == table.Id))));

    public async Task<List<ManagedTable>> ListAsync(Guid? employeeId, bool isAdmin, CancellationToken ct)
    {
        // Filter table and column metadata using the current account’s grants.
        var visible = isAdmin ? db.ManagedTables.Where(table => table.ArchivedAt == null) : ActiveTablesFor(employeeId);
        var query = visible.Include(table => table.Columns.OrderBy(column => column.Position)).AsNoTracking();
        var result = await query.OrderBy(t => t.Name).ToListAsync(ct);
        if (!isAdmin && employeeId is { } personId)
        {
            var grants = await db.TableGrants.AsNoTracking().Where(grant => grant.EmployeeId == personId)
                .ToDictionaryAsync(grant => grant.ManagedTableId, grant => ParseColumnGrant(grant.ColumnsJson), ct);
            foreach (var table in result)
            {
                var allowed = grants.GetValueOrDefault(table.Id);
                if (allowed is not null) table.Columns = table.Columns.Where(column => allowed.Contains(column.Name)).ToList();
            }
        }
        return result;
    }

    public async Task<ManagedTable> CopyAsync(Guid sourceId, string name, bool includeRows, CancellationToken ct)
    {
        ValidateName(name);
        var source = await GetTable(sourceId, ct);
        if (await db.ManagedTables.AnyAsync(table => table.Name == name, ct))
            throw new ArgumentException("Tabela o tej nazwie już istnieje.");

        var copy = new ManagedTable { Name = name, Description = source.Description };
        copy.Columns = source.Columns.Select(column => new ManagedColumn
        {
            ManagedTableId = copy.Id, Name = column.Name, DataType = column.DataType, Position = column.Position,
            IsPrimaryKey = column.IsPrimaryKey, IsAutoIncrement = column.IsAutoIncrement,
            IsNullable = column.IsNullable, IsUnique = column.IsUnique, DefaultValue = column.DefaultValue,
            OptionsJson = column.OptionsJson
        }).ToList();
        var timeZone = await ConfiguredTimeZoneAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var sqlTransaction = (NpgsqlTransaction)transaction.GetDbTransaction();
        async Task Execute(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection, sqlTransaction);
            await command.ExecuteNonQueryAsync(ct);
        }

        await Execute($"CREATE TABLE {Q(copy.Name)} ({string.Join(", ", copy.Columns.Select(column => ColumnDefinition(column, timeZone)))})");
        db.ManagedTables.Add(copy);
        await db.SaveChangesAsync(ct);
        if (includeRows)
        {
            var names = string.Join(", ", copy.Columns.Select(column => Q(column.Name)));
            await Execute($"INSERT INTO {Q(copy.Name)} ({names}) SELECT {names} FROM {Q(source.Name)}");
            foreach (var identity in copy.Columns.Where(column => column.IsAutoIncrement))
            {
                await using var reseed = new NpgsqlCommand($"""
                    SELECT setval(pg_get_serial_sequence(@relation, @column)::regclass,
                        GREATEST(COALESCE(MAX({Q(identity.Name)}), 1), 1), COUNT(*) > 0)
                    FROM {Q(copy.Name)}
                    """, connection, sqlTransaction);
                reseed.Parameters.AddWithValue("relation", Q(copy.Name));
                reseed.Parameters.AddWithValue("column", identity.Name);
                await reseed.ExecuteNonQueryAsync(ct);
            }
            if (copy.Columns.SingleOrDefault(column => column.IsPrimaryKey) is { } key)
            {
                await using var attachments = new NpgsqlCommand($"""
                    INSERT INTO "_lm_record_attachments"
                    ("Id", "ManagedTableId", "RecordKey", "FileName", "ContentType", "ResourceUrl", "Length", "Content", "CreatedAt", "UploadedBy")
                    SELECT gen_random_uuid(), @destination, a."RecordKey", a."FileName", a."ContentType", a."ResourceUrl",
                           a."Length", a."Content", a."CreatedAt", a."UploadedBy"
                    FROM "_lm_record_attachments" a
                    WHERE a."ManagedTableId" = @source AND EXISTS (
                        SELECT 1 FROM {Q(copy.Name)} r
                        WHERE r.{Q(key.Name)} = CASE WHEN pg_input_is_valid(a."RecordKey", @keyType)
                            THEN a."RecordKey"::{Type(key.DataType)} END)
                    """, connection, sqlTransaction);
                attachments.Parameters.AddWithValue("destination", copy.Id);
                attachments.Parameters.AddWithValue("source", source.Id);
                attachments.Parameters.AddWithValue("keyType", Type(key.DataType));
                await attachments.ExecuteNonQueryAsync(ct);
            }
        }
        await transaction.CommitAsync(ct);
        return copy;
    }

    public async Task<ManagedTable> CreateAsync(CreateTableInput input, CancellationToken ct)
    {
        // Keep the DDL and metadata write coordinated so a failed metadata save does
        // not leave an orphan physical table behind.
        ValidateName(input.Name); ValidateColumns(input.Columns);
        if (input.Columns.Count == 0) throw new ArgumentException("Tabela musi mieć co najmniej jedną kolumnę.");
        if (await db.ManagedTables.AnyAsync(table => table.Name == input.Name, ct)) throw new ArgumentException("Tabela o tej nazwie już istnieje w Zarządzanie Licencjami. Wybierz inną nazwę.");
        await using (var connection = Connection)
        {
            await connection.OpenAsync(ct);
            await using var check = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = @name)", connection);
            check.Parameters.AddWithValue("name", input.Name);
            if (Convert.ToBoolean(await check.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture)) throw new ArgumentException("Tabela o tej nazwie już istnieje w bazie. Wybierz inną nazwę.");
        }
        if (input.Columns.Count(c => c.IsPrimaryKey) != 1) throw new ArgumentException("Tabela musi mieć dokładnie jeden klucz główny. Jest potrzebny do edycji, usuwania i archiwizacji rekordów.");
        if (input.Columns.Any(c => c.IsAutoIncrement && c.DataType.ToUpperInvariant() is not ("INTEGER" or "BIGINT"))) throw new ArgumentException("AUTO INCREMENT wymaga INTEGER lub BIGINT.");
        var table = new ManagedTable { Name = input.Name, Description = input.Description.Trim(), Columns = input.Columns.Select((c, i) => ToColumn(c, i)).ToList() };
        var timeZone = await ConfiguredTimeZoneAsync(ct);
        var ddl = $"CREATE TABLE {Q(table.Name)} ({string.Join(", ", table.Columns.Select(column => ColumnDefinition(column, timeZone)))})";
        await RunSchemaChangeAsync(ddl, async () => { db.ManagedTables.Add(table); await db.SaveChangesAsync(ct); }, ct);
        return table;
    }

    public async Task UpdateTableMetadataAsync(Guid id, string name, string description, CancellationToken ct)
    {
        ValidateName(name);
        var table = await GetTable(id, ct);
        if (await db.ManagedTables.AnyAsync(t => t.Id != id && t.Name == name, ct)) throw new ArgumentException("Tabela o tej nazwie już istnieje.");
        var oldName = table.Name;
        table.Name = name; table.Description = description.Trim();
        var ddl = oldName == name ? "" : $"ALTER TABLE {Q(oldName)} RENAME TO {Q(name)}";
        await RunSchemaChangeAsync(ddl, async () => await db.SaveChangesAsync(ct), ct);
        if (ddl.Length == 0) await db.SaveChangesAsync(ct);
    }

    public Task<PageResult> ReadAsync(Guid id, Guid? employeeId, bool isAdmin, int page, int pageSize, string? search, string? sort, bool descending, Dictionary<string, string>? filters, CancellationToken ct)
    {
        var converted = filters?.Select(pair =>
        {
            var separator = pair.Key.LastIndexOf("__", StringComparison.Ordinal);
            if (separator < 0) return new FilterInput(pair.Key, "eq", pair.Value);
            var column = pair.Key[..separator];
            var op = pair.Key[(separator + 2)..] switch { "from" or "min" => "gte", "to" or "max" => "lte", _ => "eq" };
            return new FilterInput(column, op, pair.Value);
        }).ToList();
        return ReadFilteredAsync(id, employeeId, isAdmin, page, pageSize, search, sort, descending, converted, "AND", ct);
    }

    public async Task<PageResult> ReadFilteredAsync(Guid id, Guid? employeeId, bool isAdmin, int page, int pageSize, string? search, string? sort, bool descending, List<FilterInput>? filters, string filterLogic, CancellationToken ct, bool includePrimaryKey = false)
    {
        var table = await GetTable(id, ct); await EnsureAccess(table.Id, employeeId, isAdmin, ct);
        var allowedColumns = await GetAllowedColumnsAsync(id, employeeId, isAdmin, ct);
        var readableColumns = table.Columns.Where(column => allowedColumns is null || allowedColumns.Contains(column.Name)).OrderBy(column => column.Position).ToList();
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 200);
        var where = new List<string>(); var parameters = new List<NpgsqlParameter>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchable = readableColumns;
            if (searchable.Count > 0)
            {
                where.Add("(" + string.Join(" OR ", searchable.Select(c => $"{Q(c.Name)}::text ILIKE @search")) + ")");
                parameters.Add(new NpgsqlParameter("search", "%" + search.Trim() + "%"));
            }
        }
        var filterClauses = new List<string>();
        if (filterLogic is not ("AND" or "OR")) throw new ArgumentException("Logika filtrów musi mieć wartość AND lub OR.");
        foreach (var filter in filters ?? [])
        {
            var column = filter.Operator == "systemActive"
                ? table.Columns.SingleOrDefault(c => c.Name == filter.Column)
                : readableColumns.SingleOrDefault(c => c.Name == filter.Column);
            if (column is null) throw new ArgumentException("Nieznana kolumna filtra.");
            if (filter.Operator == "systemActive")
            {
                if (column.DataType != "BOOLEAN") throw new ArgumentException("Filtr aktywności wymaga kolumny Tak/Nie.");
                where.Add($"{Q(column.Name)} = TRUE");
                continue;
            }
            var parameterName = "p" + parameters.Count;
            var sqlColumn = Q(column.Name);
            var textual = column.DataType is "VARCHAR" or "TEXT" or "RESOURCE" or "CHOICE";
            var comparable = column.DataType is "INTEGER" or "BIGINT" or "DECIMAL" or "NUMERIC" or "DOUBLE PRECISION" or "DATE" or "TIME" or "TIMESTAMP";
            string? clause = filter.Operator switch
            {
                "eq" => $"{sqlColumn} = @{parameterName}::{Type(column.DataType)}",
                "neq" => $"{sqlColumn} <> @{parameterName}::{Type(column.DataType)}",
                "gt" or "gte" or "lt" or "lte" when comparable => $"{sqlColumn} {filter.Operator switch { "gt" => ">", "gte" => ">=", "lt" => "<", _ => "<=" }} @{parameterName}::{Type(column.DataType)}",
                "contains" or "startsWith" or "endsWith" when textual => $"{sqlColumn}::text ILIKE @{parameterName} ESCAPE '!'",
                "isEmpty" => textual ? $"({sqlColumn} IS NULL OR {sqlColumn} = '')" : $"{sqlColumn} IS NULL",
                "isNotEmpty" => textual ? $"({sqlColumn} IS NOT NULL AND {sqlColumn} <> '')" : $"{sqlColumn} IS NOT NULL",
                _ => null
            };
            if (clause is null) throw new ArgumentException("Operator filtra nie jest obsługiwany dla tego typu kolumny.");
            if (filter.Operator is "contains" or "startsWith" or "endsWith")
            {
                var escaped = filter.Value.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");
                parameters.Add(new NpgsqlParameter(parameterName, filter.Operator switch { "startsWith" => escaped + "%", "endsWith" => "%" + escaped, _ => "%" + escaped + "%" }));
            }
            else if (filter.Operator is not ("isEmpty" or "isNotEmpty")) parameters.Add(new NpgsqlParameter(parameterName, filter.Value));
            filterClauses.Add(clause);
        }
        if (filterClauses.Count > 0) where.Add("(" + string.Join(filterLogic == "OR" ? " OR " : " AND ", filterClauses) + ")");
        var whereSql = where.Count == 0 ? "" : " WHERE " + string.Join(" AND ", where);
        var sortColumn = readableColumns.FirstOrDefault(c => c.Name == sort) ?? readableColumns.FirstOrDefault();
        var orderSql = sortColumn is null ? "" : $" ORDER BY {Q(sortColumn.Name)} {(descending ? "DESC" : "ASC")} NULLS LAST";
        await using var connection = Connection; await connection.OpenAsync(ct);
        await using var count = new NpgsqlCommand($"SELECT count(*) FROM {Q(table.Name)}{whereSql}", connection); foreach (var parameter in parameters) count.Parameters.Add(Clone(parameter));
        var total = (long)(await count.ExecuteScalarAsync(ct) ?? 0L);
        var selectedColumns = readableColumns.ToList();
        if (includePrimaryKey && table.Columns.SingleOrDefault(column => column.IsPrimaryKey) is { } key && selectedColumns.All(column => column.Name != key.Name)) selectedColumns.Add(key);
        var orderedColumns = selectedColumns.Select(c => Q(c.Name));
        if (selectedColumns.Count == 0) return new([], page, pageSize, total);
        await using var command = new NpgsqlCommand($"SELECT {string.Join(", ", orderedColumns)} FROM {Q(table.Name)}{whereSql}{orderSql} LIMIT @limit OFFSET @offset", connection);
        foreach (var parameter in parameters) command.Parameters.Add(parameter); command.Parameters.AddWithValue("limit", pageSize); command.Parameters.AddWithValue("offset", (page - 1) * pageSize);
        var items = new List<Dictionary<string, object?>>(); await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) { var row = new Dictionary<string, object?>(); for (var i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = await reader.IsDBNullAsync(i, ct) ? null : reader.GetValue(i); items.Add(row); }
        return new(items, page, pageSize, total);
    }

    public async Task<object?> InsertAsync(Guid id, JsonElement values, Guid? employeeId, bool isAdmin, CancellationToken ct)
    {
        var table = await GetTable(id, ct); await EnsureWritableColumnsAsync(id, values, employeeId, isAdmin, ct); var data = ValidateValues(table, values, null);
        if (data.Count == 0) throw new ArgumentException("Brak danych do zapisania.");
        var names = string.Join(", ", data.Keys.Select(Q)); var slots = string.Join(", ", data.Keys.Select((_, i) => "@p" + i));
        var key = table.Columns.SingleOrDefault(column => column.IsPrimaryKey);
        await using var connection = Connection; await connection.OpenAsync(ct);
        var returning = key is null ? "" : $" RETURNING {Q(key.Name)}";
        await using var command = new NpgsqlCommand($"INSERT INTO {Q(table.Name)} ({names}) VALUES ({slots}){returning}", connection);
        var index = 0; foreach (var value in data.Values) command.Parameters.AddWithValue("p" + index++, value ?? DBNull.Value);
        if (key is null) { await command.ExecuteNonQueryAsync(ct); return null; }
        return await command.ExecuteScalarAsync(ct);
    }

    public async Task ReseedAutoIncrementAsync(Guid id, CancellationToken ct)
    {
        var table = await GetTable(id, ct);
        var key = table.Columns.SingleOrDefault(column => column.IsPrimaryKey && column.IsAutoIncrement);
        if (key is null) return;
        await using var connection = Connection;
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand($"SELECT setval(pg_get_serial_sequence(@tableName, @columnName), GREATEST((SELECT COALESCE(MAX({Q(key.Name)}), 1) FROM {Q(table.Name)}), 1))", connection);
        command.Parameters.AddWithValue("tableName", Q(table.Name));
        command.Parameters.AddWithValue("columnName", key.Name);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task RestoreDeletedRecordAsync(Guid id, JsonElement values, CancellationToken ct, string? recordKey = null)
    {
        var table = await GetTable(id, ct);
        var data = ReadSnapshotValues(table, values);
        var key = table.Columns.Single(column => column.IsPrimaryKey);
        if (recordKey is not null) data[key.Name] = ConvertKey(recordKey, key.DataType);
        if (!data.TryGetValue(key.Name, out var originalKey) || originalKey is null)
            throw new ArgumentException("Zapis w buforze nie zawiera oryginalnego klucza rekordu.");

        var identities = table.Columns.Where(column => column.IsAutoIncrement && data.ContainsKey(column.Name)).ToList();
        var names = string.Join(", ", data.Keys.Select(Q));
        var slots = string.Join(", ", data.Keys.Select((_, index) => "@p" + index));
        var overrideIdentity = identities.Count > 0 ? " OVERRIDING SYSTEM VALUE" : "";
        await WithDataConnectionAsync(async (connection, transaction) =>
        {
            if (transaction is not null && identities.Count > 0)
            {
                await using var tableLock = new NpgsqlCommand($"LOCK TABLE {Q(table.Name)} IN SHARE ROW EXCLUSIVE MODE", connection, transaction);
                await tableLock.ExecuteNonQueryAsync(ct);
            }
            await using var command = new NpgsqlCommand(
                $"INSERT INTO {Q(table.Name)} ({names}){overrideIdentity} VALUES ({slots})", connection, transaction);
            var index = 0;
            foreach (var value in data.Values) command.Parameters.AddWithValue("p" + index++, value ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(ct);

            foreach (var identity in identities)
            {
                // PostgreSQL folds an unquoted relation name to lowercase in pg_get_serial_sequence.
                await using var reseed = new NpgsqlCommand($"""
                    SELECT setval(sequence_name, GREATEST(
                        pg_sequence_last_value(sequence_name),
                        (SELECT MAX({Q(identity.Name)}) FROM {Q(table.Name)}), 1))
                    FROM (SELECT pg_get_serial_sequence(@tableName, @columnName)::regclass AS sequence_name) AS seq
                    WHERE sequence_name IS NOT NULL
                    """, connection, transaction);
                reseed.Parameters.AddWithValue("tableName", Q(table.Name));
                reseed.Parameters.AddWithValue("columnName", identity.Name);
                await reseed.ExecuteNonQueryAsync(ct);
            }
            return true;
        }, ct);
    }

    public async Task<PageResult> ReadByKeyAsync(Guid id, string keyValue, Guid? employeeId, bool isAdmin, CancellationToken ct, bool lockRow = false)
        => await ReadRecordByKeyAsync(id, keyValue, employeeId, isAdmin, ct, lockRow, includeArchived: false);

    // Retencja musi odróżnić skasowany rekord od rekordu w odłożonej tabeli.
    internal Task<PageResult> ReadRecordForRetentionAsync(Guid id, string keyValue, CancellationToken ct)
        => ReadRecordByKeyAsync(id, keyValue, null, true, ct, lockRow: false, includeArchived: true);

    private async Task<PageResult> ReadRecordByKeyAsync(Guid id, string keyValue, Guid? employeeId, bool isAdmin, CancellationToken ct, bool lockRow, bool includeArchived)
    {
        var table = await FindTableAsync(id, ct, includeArchived);
        if (!includeArchived) await EnsureAccess(id, employeeId, isAdmin, ct);
        var key = table.Columns.SingleOrDefault(column => column.IsPrimaryKey) ?? throw new InvalidOperationException("Tabela nie ma klucza głównego.");
        var allowed = await GetAllowedColumnsAsync(id, employeeId, isAdmin, ct);
        var readable = table.Columns.Where(column => allowed is null || allowed.Contains(column.Name)).OrderBy(column => column.Position).ToList();
        if (readable.Count == 0) return new([], 1, 1, 0);
        return await WithDataConnectionAsync(async (connection, transaction) =>
        {
            var rowLock = lockRow ? " FOR UPDATE" : "";
            await using var command = new NpgsqlCommand(
                $"SELECT {string.Join(", ", readable.Select(column => Q(column.Name)))} FROM {Q(table.Name)} WHERE {Q(key.Name)} = @key LIMIT 1{rowLock}", connection, transaction);
            command.Parameters.AddWithValue("key", ConvertKey(keyValue, key.DataType));
            var items = new List<Dictionary<string, object?>>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var row = new Dictionary<string, object?>();
                for (var index = 0; index < reader.FieldCount; index++)
                    row[reader.GetName(index)] = await reader.IsDBNullAsync(index, ct) ? null : reader.GetValue(index);
                items.Add(row);
            }
            return new PageResult(items, 1, 1, items.Count);
        }, ct);
    }

    public async Task RestoreRecordValuesAsync(Guid id, string keyValue, JsonElement values, CancellationToken ct)
    {
        var table = await GetTable(id, ct);
        var key = table.Columns.Single(column => column.IsPrimaryKey);
        var data = ReadSnapshotValues(table, values, key.Name);
        if (data.Count == 0) throw new ArgumentException("Zapis w buforze nie zawiera pól do przywrócenia.");
        var set = string.Join(", ", data.Keys.Select((name, index) => $"{Q(name)} = @p{index}"));
        await ExecuteValues($"UPDATE {Q(table.Name)} SET {set} WHERE {Q(key.Name)} = @key", data, ct, ConvertKey(keyValue, key.DataType));
    }

    private static Dictionary<string, object?> ReadSnapshotValues(ManagedTable table, JsonElement values, string? ignoredKey = null)
    {
        if (values.ValueKind != JsonValueKind.Object) throw new ArgumentException("Bufor rekordu ma nieprawidłowy format.");
        var data = new Dictionary<string, object?>();
        foreach (var column in table.Columns)
        {
            if (column.Name == ignoredKey || (ignoredKey is not null && column.IsAutoIncrement)
                || !values.TryGetProperty(column.Name, out var value)) continue;
            // Replay stored text exactly, including older link values that predate HTTPS validation.
            data[column.Name] = ConvertValue(value, column.DataType == "RESOURCE" ? "TEXT" : column.DataType);
        }
        return data;
    }

    public async Task UpdateAsync(Guid id, object keyValue, JsonElement values, Guid? employeeId, bool isAdmin, CancellationToken ct)
    {
        var table = await GetTable(id, ct); var key = table.Columns.SingleOrDefault(c => c.IsPrimaryKey) ?? throw new InvalidOperationException("Tabela wymaga klucza głównego do edycji rekordów.");
        await EnsureWritableColumnsAsync(id, values, employeeId, isAdmin, ct);
        var data = ValidateValues(table, values, key.Name); if (data.Count == 0) return;
        keyValue = ConvertKey(keyValue, key.DataType);
        var set = string.Join(", ", data.Keys.Select((n, i) => $"{Q(n)} = @p{i}"));
        await ExecuteValues($"UPDATE {Q(table.Name)} SET {set} WHERE {Q(key.Name)} = @key", data, ct, keyValue);
    }

    // Each operation updates the existing row as the archived version, then inserts
    // a new row from that version. Both steps and the whole batch commit atomically.
    public async Task<List<object>> ApplyArchiveBatchAsync(Guid id, List<ArchiveBatchItem> items, Guid? employeeId, bool isAdmin, CancellationToken ct)
    {
        if (items.Count is < 1 or > 100) throw new ArgumentException("Paczka musi zawierać od 1 do 100 operacji.");
        var table = await GetTable(id, ct);
        foreach (var item in items)
        {
            await EnsureWritableColumnsAsync(id, item.ArchivedValues, employeeId, isAdmin, ct);
            await EnsureWritableColumnsAsync(id, item.NewValues, employeeId, isAdmin, ct);
        }
        var key = table.Columns.SingleOrDefault(c => c.IsPrimaryKey) ?? throw new InvalidOperationException("Tabela wymaga klucza głównego.");
        if (!key.IsAutoIncrement) throw new InvalidOperationException("Archiwizacja wymaga automatycznie numerowanego klucza głównego.");
        var prepared = items.Select(item => (Item: item, Archived: ValidateValues(table, item.ArchivedValues, key.Name), New: ValidateValues(table, item.NewValues, null), KeyValue: ConvertKey(item.Key, key.DataType))).ToList();
        if (prepared.Select(entry => entry.KeyValue).Distinct().Count() != prepared.Count) throw new ArgumentException("Ten sam rekord może wystąpić w paczce tylko raz.");

        var createdIds = new List<object>();
        return await WithDataConnectionAsync(async (connection, existingTransaction) =>
        {
            await using var ownedTransaction = existingTransaction is null ? await connection.BeginTransactionAsync(ct) : null;
            var transaction = existingTransaction ?? ownedTransaction;
            try
            {
                foreach (var entry in prepared)
                {
                    // Lock and verify the source row even when the user leaves its values unchanged.
                    await using (var source = new NpgsqlCommand($"SELECT 1 FROM {Q(table.Name)} WHERE {Q(key.Name)} = @key FOR UPDATE", connection, transaction))
                    {
                        source.Parameters.AddWithValue("key", entry.KeyValue);
                        if (await source.ExecuteScalarAsync(ct) is null) throw new KeyNotFoundException("Rekord do archiwizacji już nie istnieje.");
                    }

                    if (entry.Archived.Count > 0)
                    {
                        var setSql = string.Join(", ", entry.Archived.Keys.Select((name, i) => $"{Q(name)} = @o{i}"));
                        await using var update = new NpgsqlCommand($"UPDATE {Q(table.Name)} SET {setSql} WHERE {Q(key.Name)} = @key", connection, transaction);
                        var index = 0; foreach (var value in entry.Archived.Values) update.Parameters.AddWithValue("o" + index++, value ?? DBNull.Value);
                        update.Parameters.AddWithValue("key", entry.KeyValue); await update.ExecuteNonQueryAsync(ct);
                    }

                    var insertNames = string.Join(", ", entry.New.Keys.Select(Q));
                    var insertSlots = string.Join(", ", entry.New.Keys.Select((_, i) => "@n" + i));
                    var insertSql = entry.New.Count == 0
                        ? $"INSERT INTO {Q(table.Name)} DEFAULT VALUES RETURNING {Q(key.Name)}"
                        : $"INSERT INTO {Q(table.Name)} ({insertNames}) VALUES ({insertSlots}) RETURNING {Q(key.Name)}";
                    await using var insert = new NpgsqlCommand(insertSql, connection, transaction);
                    var valueIndex = 0; foreach (var value in entry.New.Values) insert.Parameters.AddWithValue("n" + valueIndex++, value ?? DBNull.Value);
                    createdIds.Add(await insert.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("Nie udało się utworzyć nowego rekordu."));
                }
                if (ownedTransaction is not null) await ownedTransaction.CommitAsync(ct);
                return createdIds;
            }
            catch (PostgresException ex) when (ex.SqlState is "23505" or "23502" or "22001" or "22003" or "23503")
            {
                throw new ArgumentException(ex.SqlState switch
                {
                    "23505" => "Nie zapisano paczki: jedna z wartości narusza wymóg unikalności. Popraw dane w podsumowaniu.",
                    "23502" => "Nie zapisano paczki: uzupełnij wymagane pola.",
                    "22001" => "Nie zapisano paczki: tekst jest dłuższy niż pozwala typ kolumny.",
                    "22003" => "Nie zapisano paczki: liczba wykracza poza zakres typu kolumny.",
                    _ => "Nie zapisano paczki: wskazane powiązanie narusza ograniczenie tabeli."
                });
            }
        }, ct);
    }

    public async Task DeleteRowAsync(Guid id, object keyValue, CancellationToken ct)
    {
        var table = await GetTable(id, ct); var key = table.Columns.SingleOrDefault(c => c.IsPrimaryKey) ?? throw new InvalidOperationException("Tabela wymaga klucza głównego do usuwania rekordów.");
        keyValue = ConvertKey(keyValue, key.DataType);
        await ExecuteValues($"DELETE FROM {Q(table.Name)} WHERE {Q(key.Name)} = @key", [], ct, keyValue);
    }

    public async Task AddColumnAsync(Guid id, ColumnInput input, CancellationToken ct)
    {
        var table = await GetTable(id, ct); ValidateColumns([input]);
        if (!input.IsNullable && input.DefaultValue is null) throw new ArgumentException("Nowa kolumna NOT NULL wymaga wartości DEFAULT przy istniejących rekordach.");
        var column = ToColumn(input, table.Columns.Count); column.ManagedTableId = table.Id;
        var timeZone = await ConfiguredTimeZoneAsync(ct);
        await RunSchemaChangeAsync($"ALTER TABLE {Q(table.Name)} ADD COLUMN {ColumnDefinition(column, timeZone)}", async () => { db.ChangeTracker.Clear(); db.ManagedColumns.Add(column); await db.SaveChangesAsync(ct); }, ct);
    }

    public async Task DropColumnAsync(Guid id, string columnName, CancellationToken ct)
    {
        var table = await GetTable(id, ct); var column = table.Columns.SingleOrDefault(c => c.Name == columnName) ?? throw new ArgumentException("Nieznana kolumna.");
        await RunSchemaChangeAsync($"ALTER TABLE {Q(table.Name)} DROP COLUMN {Q(column.Name)}", async () =>
        {
            db.ChangeTracker.Clear();
            await db.ArchiveFieldRules.Where(r => r.ManagedTableId == id && r.ColumnName == columnName).ExecuteDeleteAsync(ct);
            await db.ManagedColumns.Where(c => c.Id == column.Id).ExecuteDeleteAsync(ct);
            foreach (var setting in await db.TableViewSettings.ToListAsync(ct))
            {
                var visible = JsonSerializer.Deserialize<List<string>>(setting.VisibleColumnsJson) ?? [];
                setting.VisibleColumnsJson = JsonSerializer.Serialize(visible.Where(name => name != columnName).ToList());
                if (setting.ManagedTableId == id && setting.ActiveColumnName == columnName) { setting.ActiveColumnName = null; setting.ActiveOnlyByDefault = false; }
                var relations = JsonSerializer.Deserialize<List<StoredHistoryRelation>>(setting.HistoryRelationsJson) ?? [];
                setting.HistoryRelationsJson = JsonSerializer.Serialize(relations.Where(relation =>
                    !(setting.ManagedTableId == id && relation.SourceColumnName == columnName) &&
                    !(relation.TargetTableId == id && relation.TargetColumnName == columnName)).ToList());
            }
            await db.SaveChangesAsync(ct);
        }, ct);
    }

    public async Task RenameColumnAsync(Guid id, string oldName, string newName, CancellationToken ct)
    {
        ValidateName(newName); var table = await GetTable(id, ct); var column = table.Columns.SingleOrDefault(c => c.Name == oldName) ?? throw new ArgumentException("Nieznana kolumna.");
        await RunSchemaChangeAsync($"ALTER TABLE {Q(table.Name)} RENAME COLUMN {Q(oldName)} TO {Q(newName)}", async () =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"_lm_archive_field_rules\" SET \"ColumnName\" = {newName} WHERE \"ManagedTableId\" = {id} AND \"ColumnName\" = {oldName}", ct);
            column.Name = newName;
            foreach (var setting in await db.TableViewSettings.ToListAsync(ct))
            {
                var visible = JsonSerializer.Deserialize<List<string>>(setting.VisibleColumnsJson) ?? [];
                if (setting.ManagedTableId == id)
                {
                    setting.VisibleColumnsJson = JsonSerializer.Serialize(visible.Select(name => name == oldName ? newName : name).ToList());
                    if (setting.ActiveColumnName == oldName) setting.ActiveColumnName = newName;
                }
                var relations = JsonSerializer.Deserialize<List<StoredHistoryRelation>>(setting.HistoryRelationsJson) ?? [];
                setting.HistoryRelationsJson = JsonSerializer.Serialize(relations.Select(relation => relation with
                {
                    SourceColumnName = setting.ManagedTableId == id && relation.SourceColumnName == oldName ? newName : relation.SourceColumnName,
                    TargetColumnName = relation.TargetTableId == id && relation.TargetColumnName == oldName ? newName : relation.TargetColumnName
                }).ToList());
            }
            await db.SaveChangesAsync(ct);
        }, ct);
    }

    public async Task<TypeChangeResult> ChangeTypeAsync(Guid id, string name, string type, CancellationToken ct)
    {
        var table = await GetTable(id, ct);
        var column = table.Columns.SingleOrDefault(c => c.Name == name) ?? throw new ArgumentException("Nieznana kolumna.");
        var sqlType = Type(type);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var quotedType = sqlType.Replace("'", "''", StringComparison.Ordinal);
        async Task ExecuteSql(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection, (NpgsqlTransaction)transaction.GetDbTransaction());
            await command.ExecuteNonQueryAsync(ct);
        }

        // Lock before counting so the displayed conversion summary matches the rows converted.
        await ExecuteSql($"LOCK TABLE {Q(table.Name)} IN ACCESS EXCLUSIVE MODE");
        var sqlColumn = Q(name);
        var isConvertible = $"pg_input_is_valid({sqlColumn}::text, '{quotedType}')";
        var converted = $"{sqlColumn}::{sqlType}";
        await using var countCommand = new NpgsqlCommand($"SELECT count(*) FROM {Q(table.Name)} WHERE {sqlColumn} IS NOT NULL AND NOT {isConvertible}", connection, (NpgsqlTransaction)transaction.GetDbTransaction());
        var invalidValues = Convert.ToInt64(await countCommand.ExecuteScalarAsync(ct));
        long duplicateValues = 0;
        if (column.IsUnique || column.IsPrimaryKey)
        {
            await using var duplicateCommand = new NpgsqlCommand($"SELECT count(*) FROM {Q(table.Name)} WHERE {sqlColumn} IS NOT NULL AND {isConvertible} AND {converted} IN (SELECT {converted} FROM {Q(table.Name)} WHERE {sqlColumn} IS NOT NULL AND {isConvertible} GROUP BY {converted} HAVING count(*) > 1)", connection, (NpgsqlTransaction)transaction.GetDbTransaction());
            duplicateValues = Convert.ToInt64(await duplicateCommand.ExecuteScalarAsync(ct));
        }
        var clearedValues = invalidValues + duplicateValues;
        if (clearedValues > 0 && column.IsPrimaryKey) throw new ArgumentException("Nie można wyczyścić niezgodnych lub zduplikowanych wartości klucza głównego. Zmień lub usuń klucz przed konwersją.");

        string? newDefault = column.DefaultValue;
        var defaultToken = newDefault?.ToUpperInvariant();
        if (defaultToken is "CURRENT_TIMESTAMP" or "CURRENT_DATE" or "CURRENT_TIME")
        {
            var matchingType = defaultToken switch { "CURRENT_TIMESTAMP" => "TIMESTAMP", "CURRENT_DATE" => "DATE", _ => "TIME" };
            if (!type.Equals(matchingType, StringComparison.OrdinalIgnoreCase)) newDefault = null;
        }
        if (newDefault is not null && defaultToken is not ("CURRENT_TIMESTAMP" or "CURRENT_DATE" or "CURRENT_TIME"))
        {
            await using var defaultCommand = new NpgsqlCommand("SELECT pg_input_is_valid(@value, @type)", connection, (NpgsqlTransaction)transaction.GetDbTransaction());
            defaultCommand.Parameters.AddWithValue("value", newDefault);
            defaultCommand.Parameters.AddWithValue("type", sqlType);
            if (!Convert.ToBoolean(await defaultCommand.ExecuteScalarAsync(ct))) newDefault = null;
        }

        if (column.DefaultValue is not null) await ExecuteSql($"ALTER TABLE {Q(table.Name)} ALTER COLUMN {Q(name)} DROP DEFAULT");
        if (clearedValues > 0 && !column.IsNullable) await ExecuteSql($"ALTER TABLE {Q(table.Name)} ALTER COLUMN {Q(name)} DROP NOT NULL");
        if (invalidValues > 0) await ExecuteSql($"UPDATE {Q(table.Name)} SET {sqlColumn} = NULL WHERE {sqlColumn} IS NOT NULL AND NOT {isConvertible}");
        if (duplicateValues > 0) await ExecuteSql($"UPDATE {Q(table.Name)} SET {sqlColumn} = NULL WHERE {sqlColumn} IS NOT NULL AND {isConvertible} AND {converted} IN (SELECT {converted} FROM {Q(table.Name)} WHERE {sqlColumn} IS NOT NULL AND {isConvertible} GROUP BY {converted} HAVING count(*) > 1)");
        await ExecuteSql($"ALTER TABLE {Q(table.Name)} ALTER COLUMN {Q(name)} TYPE {sqlType} USING {Q(name)}::{sqlType}");
        var timeZone = await ConfiguredTimeZoneAsync(ct);
        if (newDefault is not null) await ExecuteSql($"ALTER TABLE {Q(table.Name)} ALTER COLUMN {Q(name)} SET DEFAULT {SafeDefault(newDefault, type.ToUpperInvariant(), timeZone)}");

        var nullabilityRelaxed = clearedValues > 0 && !column.IsNullable;
        var defaultRemoved = column.DefaultValue is not null && newDefault is null;
        column.DataType = type.ToUpperInvariant();
        column.DefaultValue = newDefault;
        if (column.DataType != "BOOLEAN")
        {
            var viewSettings = await db.TableViewSettings.Where(setting => setting.ManagedTableId == id && setting.ActiveColumnName == name).SingleOrDefaultAsync(ct);
            if (viewSettings is not null) { viewSettings.ActiveColumnName = null; viewSettings.ActiveOnlyByDefault = false; }
        }
        if (nullabilityRelaxed) column.IsNullable = true;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new TypeChangeResult(clearedValues, nullabilityRelaxed, defaultRemoved);
    }

    public async Task UpdateColumnPropertiesAsync(Guid id, string name, ColumnPropertiesInput input, CancellationToken ct)
    {
        var table = await GetTable(id, ct); var column = table.Columns.SingleOrDefault(c => c.Name == name) ?? throw new ArgumentException("Nieznana kolumna.");
        if (input.IsPrimaryKey && table.Columns.Any(c => c.IsPrimaryKey && c.Id != column.Id)) throw new ArgumentException("Tabela może mieć jeden klucz główny.");
        var statements = new List<string>();
        var timeZone = await ConfiguredTimeZoneAsync(ct);
        if (input.IsPrimaryKey != column.IsPrimaryKey) statements.Add(input.IsPrimaryKey
            ? $"ALTER TABLE {Q(table.Name)} ADD CONSTRAINT {Q(ConstraintName(table.Name + "_pkey"))} PRIMARY KEY ({Q(name)})"
            : $"ALTER TABLE {Q(table.Name)} DROP CONSTRAINT {Q(ConstraintName(table.Name + "_pkey"))}");
        if (input.IsNullable != column.IsNullable) statements.Add($"ALTER TABLE {Q(table.Name)} ALTER COLUMN {Q(name)} {(input.IsNullable ? "DROP NOT NULL" : "SET NOT NULL")}");
        if (input.IsUnique != column.IsUnique) statements.Add(input.IsUnique
            ? $"ALTER TABLE {Q(table.Name)} ADD CONSTRAINT {Q(ConstraintName(table.Name + "_" + name + "_key"))} UNIQUE ({Q(name)})"
            : $"ALTER TABLE {Q(table.Name)} DROP CONSTRAINT {Q(ConstraintName(table.Name + "_" + name + "_key"))}");
        if (input.DefaultValue != column.DefaultValue) statements.Add(input.DefaultValue is null
            ? $"ALTER TABLE {Q(table.Name)} ALTER COLUMN {Q(name)} DROP DEFAULT"
            : $"ALTER TABLE {Q(table.Name)} ALTER COLUMN {Q(name)} SET DEFAULT {SafeDefault(input.DefaultValue, column.DataType, timeZone)}");
        await RunSchemaChangeAsync(string.Join("; ", statements), async () => { column.IsPrimaryKey = input.IsPrimaryKey; column.IsNullable = input.IsNullable && !input.IsPrimaryKey; column.IsUnique = input.IsUnique; column.DefaultValue = input.DefaultValue; await db.SaveChangesAsync(ct); }, ct);
    }

    public async Task DeleteTableAsync(Guid id, CancellationToken ct)
    {
        var table = await GetTable(id, ct);
        await RunSchemaChangeAsync($"DROP TABLE {Q(table.Name)}", async () =>
        {
            // Let PostgreSQL cascade remove metadata dependents in one statement, without tracked child deletes racing the cascade.
            db.ChangeTracker.Clear();
            foreach (var setting in await db.TableViewSettings.ToListAsync(ct))
            {
                var relations = JsonSerializer.Deserialize<List<StoredHistoryRelation>>(setting.HistoryRelationsJson) ?? [];
                setting.HistoryRelationsJson = JsonSerializer.Serialize(relations.Where(relation => relation.TargetTableId != id).ToList());
            }
            await db.SaveChangesAsync(ct);
            await db.ManagedTables.Where(t => t.Id == id).ExecuteDeleteAsync(ct);
        }, ct);
    }

    public async Task ReorderColumnsAsync(Guid id, List<string> names, CancellationToken ct)
    {
        var table = await GetTable(id, ct);
        if (names.Count != table.Columns.Count || names.Distinct(StringComparer.Ordinal).Count() != names.Count || names.Any(name => table.Columns.All(c => c.Name != name)))
            throw new ArgumentException("Kolejność musi zawierać każdą kolumnę tabeli dokładnie raz.");
        var positions = names.Select((name, index) => (name, index)).ToDictionary(x => x.name, x => x.index, StringComparer.Ordinal);
        foreach (var column in table.Columns) column.Position = positions[column.Name];
        await db.SaveChangesAsync(ct);
    }

    public Task<ManagedTable> GetTable(Guid id, CancellationToken ct) => FindTableAsync(id, ct, includeArchived: false);

    private async Task<ManagedTable> FindTableAsync(Guid id, CancellationToken ct, bool includeArchived) =>
        await db.ManagedTables.Include(table => table.Columns.OrderBy(column => column.Position))
            .SingleOrDefaultAsync(table => table.Id == id && (includeArchived || table.ArchivedAt == null), ct)
        ?? throw new KeyNotFoundException("Nie znaleziono aktywnej tabeli.");

    public async Task EnsureAccess(Guid tableId, Guid? employeeId, bool isAdmin, CancellationToken ct)
    {
        if (!await db.ManagedTables.AnyAsync(table => table.Id == tableId && table.ArchivedAt == null, ct))
            throw new KeyNotFoundException("Nie znaleziono aktywnej tabeli.");
        if (!isAdmin && !await ActiveTablesFor(employeeId).AnyAsync(table => table.Id == tableId, ct))
            throw new UnauthorizedAccessException("Brak dostępu do tabeli.");
    }

    private static void ValidateName(string name) { if (string.IsNullOrWhiteSpace(name) || !Identifier.IsMatch(name) || name.StartsWith("_lm_", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Dozwolone są identyfikatory zaczynające się literą, zawierające litery, cyfry i podkreślenia (maks. 63 znaki). Prefiks _lm_ jest zarezerwowany."); }
    private static string Type(string type) => Types.TryGetValue(type, out var sql) ? sql : throw new ArgumentException("Niedozwolony typ danych.");
    private static ManagedColumn ToColumn(ColumnInput c, int position) { ValidateName(c.Name); Type(c.DataType); if (c.IsAutoIncrement && c.DataType.ToUpperInvariant() is not ("INTEGER" or "BIGINT")) throw new ArgumentException("AUTO INCREMENT wymaga typu INTEGER lub BIGINT."); var options=NormalizeOptions(c); return new() { Name = c.Name, DataType = c.DataType.ToUpperInvariant(), IsPrimaryKey = c.IsPrimaryKey, IsAutoIncrement = c.IsAutoIncrement, IsNullable = c.IsNullable && !c.IsPrimaryKey, IsUnique = c.IsUnique, DefaultValue = c.DefaultValue, OptionsJson=options is null?null:JsonSerializer.Serialize(options), Position = position }; }
    private static List<string>? NormalizeOptions(ColumnInput column) { if (!column.DataType.Equals("CHOICE",StringComparison.OrdinalIgnoreCase)) return null; var values=(column.Options??[]).Select(value=>value.Trim()).Where(value=>value.Length>0).Distinct(StringComparer.Ordinal).ToList(); if(values.Count<1||values.Count>100||values.Any(value=>value.Length>200))throw new ArgumentException("Lista rozwijana wymaga od 1 do 100 opcji, maksymalnie 200 znaków każda."); return values; }
    private static void ValidateColumns(List<ColumnInput> columns) { if (columns.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != columns.Count) throw new ArgumentException("Nazwy kolumn muszą być unikalne."); foreach (var c in columns) { ValidateName(c.Name); Type(c.DataType); _=NormalizeOptions(c); if (c.DefaultValue?.Contains(';') == true || c.DefaultValue?.Contains("--", StringComparison.Ordinal) == true) throw new ArgumentException("Wartość DEFAULT nie może zawierać poleceń SQL."); } }
    private async Task<string> ConfiguredTimeZoneAsync(CancellationToken ct) => await db.ApplicationSettings.AsNoTracking().Where(setting => setting.Id == 1).Select(setting => setting.TimeZoneId).SingleOrDefaultAsync(ct) ?? "Europe/Warsaw";
    private static string ColumnDefinition(ManagedColumn c, string timeZone) { var type = Type(c.DataType); var sql = $"{Q(c.Name)} {(c.IsAutoIncrement ? c.DataType == "BIGINT" ? "bigint GENERATED BY DEFAULT AS IDENTITY" : "integer GENERATED BY DEFAULT AS IDENTITY" : type)}"; if (!c.IsNullable || c.IsPrimaryKey) sql += " NOT NULL"; if (c.IsPrimaryKey) sql += " PRIMARY KEY"; if (c.IsUnique && !c.IsPrimaryKey) sql += " UNIQUE"; if (c.DefaultValue is not null && !c.IsAutoIncrement) sql += " DEFAULT " + SafeDefault(c.DefaultValue, c.DataType, timeZone); return sql; }
    private static string SafeDefault(string value, string type, string timeZone) { if (type == "RESOURCE" && (!Uri.TryCreate(value, UriKind.Absolute, out var resourceUri) || resourceUri.Scheme != Uri.UriSchemeHttps)) throw new ArgumentException("Link zasobu DEFAULT musi być adresem HTTPS."); if (type is "INTEGER" or "BIGINT" or "DECIMAL" or "NUMERIC") return decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out _) ? value : throw new ArgumentException("Nieprawidłowa liczbowa wartość DEFAULT."); if (type == "DOUBLE PRECISION") return double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? value : throw new ArgumentException("Nieprawidłowa liczbowa wartość DEFAULT."); if (type == "BOOLEAN") return bool.TryParse(value, out var b) ? (b ? "TRUE" : "FALSE") : throw new ArgumentException("Nieprawidłowa wartość boolean DEFAULT."); var zone = "'" + timeZone.Replace("'", "''") + "'"; if (value.Equals("CURRENT_TIMESTAMP", StringComparison.OrdinalIgnoreCase) && type == "TIMESTAMP") return "CURRENT_TIMESTAMP"; if (value.Equals("CURRENT_DATE", StringComparison.OrdinalIgnoreCase) && type == "DATE") return $"((CURRENT_TIMESTAMP AT TIME ZONE {zone})::date)"; if (value.Equals("CURRENT_TIME", StringComparison.OrdinalIgnoreCase) && type == "TIME") return $"((CURRENT_TIMESTAMP AT TIME ZONE {zone})::time)"; return "'" + value.Replace("'", "''") + "'"; }
    private static string ConstraintName(string name) => name.Length <= 63 ? name : name[..63];
    private Dictionary<string, object?> ValidateValues(ManagedTable table, JsonElement input, string? ignored)
    {
        if (input.ValueKind != JsonValueKind.Object) throw new ArgumentException("Wartości muszą być obiektem JSON.");
        var result = new Dictionary<string, object?>();
        foreach (var property in input.EnumerateObject())
        {
            var column = table.Columns.SingleOrDefault(c => c.Name == property.Name)
                ?? throw new ArgumentException("Nieznana kolumna: " + property.Name);
            if (property.Name == ignored || column.IsAutoIncrement) continue;
            object? converted;
            try { converted = ConvertValue(property.Value, column.DataType); }
            catch (Exception error) when (error is FormatException or OverflowException or InvalidOperationException)
            {
                throw new ArgumentException($"Pole {column.Name}: nieprawidłowa wartość typu {column.DataType}.", error);
            }
            if (converted is null && (!column.IsNullable || column.IsPrimaryKey))
                throw new ArgumentException($"Pole {column.Name} jest wymagane.");
            if (column.DataType == "CHOICE" && converted is string choice && !column.Options.Contains(choice, StringComparer.Ordinal))
                throw new ArgumentException($"Wybierz jedną z dostępnych opcji dla pola {column.Name}.");
            result[property.Name] = converted;
        }
        return result;
    }

    private static object? ConvertValue(JsonElement value, string type)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        // Pola formularza z dynamicznym typem mogą przesłać liczbę jako tekst.
        // Parsowanie na serwerze zachowuje również dokładność BIGINT i NUMERIC.
        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        if (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(text)
            && type is not ("VARCHAR" or "TEXT")) return null;
        if (type == "RESOURCE")
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new ArgumentException("Link zasobu musi być pełnym adresem HTTPS.");
            return uri.ToString();
        }
        return type switch
        {
            "VARCHAR" or "TEXT" or "CHOICE" => value.GetString() ?? value.ToString(),
            "INTEGER" => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
            "BIGINT" => long.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
            "DECIMAL" or "NUMERIC" => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture),
            "DOUBLE PRECISION" => ParseFiniteDouble(text),
            "BOOLEAN" => value.GetBoolean(),
            "DATE" => DateOnly.Parse(value.GetString()!, CultureInfo.InvariantCulture),
            "TIME" => TimeOnly.Parse(value.GetString()!, CultureInfo.InvariantCulture),
            "TIMESTAMP" => DateTimeOffset.Parse(value.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUniversalTime(),
            "UUID" => Guid.Parse(value.GetString()!),
            _ => throw new ArgumentException("Nieobsługiwany typ.")
        };
    }

    private static double ParseFiniteDouble(string text)
    {
        var number = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        return double.IsFinite(number) ? number : throw new FormatException("Liczba musi być skończona.");
    }
    private static object ConvertKey(object key, string type) => type switch
    {
        "INTEGER" => int.Parse(Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture)!, System.Globalization.CultureInfo.InvariantCulture), "BIGINT" => long.Parse(Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture)!, System.Globalization.CultureInfo.InvariantCulture),
        "DECIMAL" or "NUMERIC" => decimal.Parse(Convert.ToString(key)!, System.Globalization.CultureInfo.InvariantCulture), "DOUBLE PRECISION" => double.Parse(Convert.ToString(key)!, System.Globalization.CultureInfo.InvariantCulture),
        "BOOLEAN" => bool.Parse(Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture)!), "DATE" => DateOnly.Parse(Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture)!, System.Globalization.CultureInfo.InvariantCulture),
        "TIME" => TimeOnly.Parse(Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture)!, System.Globalization.CultureInfo.InvariantCulture), "TIMESTAMP" => DateTimeOffset.Parse(Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture)!, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal), "UUID" => Guid.Parse(Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture)!),
        "VARCHAR" or "TEXT" or "RESOURCE" or "CHOICE" => Convert.ToString(key)!, _ => throw new ArgumentException("Nieobsługiwany typ klucza głównego dla operacji rekordu.")
    };
    private static NpgsqlParameter Clone(NpgsqlParameter parameter) => new(parameter.ParameterName, parameter.Value);
    private async Task<T> WithDataConnectionAsync<T>(Func<NpgsqlConnection, NpgsqlTransaction?, Task<T>> action, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is { } active)
            return await action((NpgsqlConnection)db.Database.GetDbConnection(), (NpgsqlTransaction)active.GetDbTransaction());

        await using var connection = Connection;
        await connection.OpenAsync(ct);
        return await action(connection, null);
    }

    private Task<int> ExecuteValues(string sql, Dictionary<string, object?> values, CancellationToken ct, object? key = null)
        => WithDataConnectionAsync(async (connection, transaction) =>
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            var index = 0;
            foreach (var value in values.Values) command.Parameters.AddWithValue("p" + index++, value ?? DBNull.Value);
            if (key is not null) command.Parameters.AddWithValue("key", key);
            return await command.ExecuteNonQueryAsync(ct);
        }, ct);

    private async Task RunSchemaChangeAsync(string sql, Func<Task> saveMetadata, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(sql)) return;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await using (var command = new NpgsqlCommand(sql, connection, (NpgsqlTransaction)transaction.GetDbTransaction())) await command.ExecuteNonQueryAsync(ct);
        await saveMetadata();
        await transaction.CommitAsync(ct);
    }

    public async Task<HashSet<string>?> GetAllowedColumnsAsync(Guid tableId, Guid? employeeId, bool isAdmin, CancellationToken ct)
    {
        if (isAdmin) return null;
        if (employeeId is null || !await ActiveTablesFor(employeeId).AnyAsync(table => table.Id == tableId, ct)) return [];
        var json = await db.TableGrants.AsNoTracking().Where(grant => grant.ManagedTableId == tableId && grant.EmployeeId == employeeId)
            .Select(grant => grant.ColumnsJson).SingleOrDefaultAsync(ct);
        return ParseColumnGrant(json);
    }

    private static HashSet<string>? ParseColumnGrant(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return (JsonSerializer.Deserialize<string[]>(json) ?? []).ToHashSet(StringComparer.Ordinal); }
        catch (JsonException) { return []; }
    }

    private async Task EnsureWritableColumnsAsync(Guid tableId, JsonElement values, Guid? employeeId, bool isAdmin, CancellationToken ct)
    {
        if (isAdmin) return;
        var allowed = await GetAllowedColumnsAsync(tableId, employeeId, false, ct);
        if (allowed is null) return;
        if (values.ValueKind != JsonValueKind.Object || values.EnumerateObject().Any(property => !allowed.Contains(property.Name)))
            throw new UnauthorizedAccessException("Nie masz dostępu do zmiany jednej lub kilku wybranych kolumn.");
    }
}
