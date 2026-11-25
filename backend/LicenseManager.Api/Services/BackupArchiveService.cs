using System.Diagnostics;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using LicenseManager.Api.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LicenseManager.Api.Services;

public sealed record BackupFileInfo(string FileName, long Length, DateTimeOffset CreatedAt, bool IsValid = true);
public sealed record BackupRestoreChallenge(string Token, string Code, DateTimeOffset ExpiresAt);
public sealed class BackupArchiveException(string message, int statusCode = 500) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
public sealed record BackupPreviewTable(string SchemaName, string TableName, long EstimatedRows);
public sealed record BackupPreviewInfo(string Token, string FileName, DateTimeOffset ExpiresAt, string ConfirmationCode, IReadOnlyList<BackupPreviewTable> Tables);
public sealed record BackupPreviewPage(string SchemaName, string TableName, long EstimatedRows, int Page, int PageSize, bool HasMore, IReadOnlyList<Dictionary<string, object?>> Rows);
public sealed record BackupComparisonTable(string SchemaName, string TableName, string ChangeKind, long? BeforeRows, long? AfterRows, IReadOnlyList<string> AddedColumns, IReadOnlyList<string> RemovedColumns, IReadOnlyList<string> ChangedColumns);
public sealed record BackupComparison(string BeforeFileName, string AfterFileName, IReadOnlyList<BackupComparisonTable> Tables);

/// <summary>Creates and restores complete PostgreSQL custom-format dumps without a shell.</summary>
// Obsługuje pliki PostgreSQL i bazy tymczasowe tworzone do podglądu kopii.
public sealed class BackupArchiveService(IConfiguration configuration, ILogger<BackupArchiveService> logger, IServiceScopeFactory scopes)
{
    private readonly string directory = Path.GetFullPath(configuration["BACKUP_DIRECTORY"] ?? configuration["Backup:Directory"] ?? "/app/backups");
    private readonly string connectionString = configuration.GetConnectionString("Default") ?? throw new InvalidOperationException("Brak domyślnego połączenia z bazą danych.");
    // Preview databases are isolated temporary databases; the restricted app role cannot create them.
    private readonly string previewAdminConnectionString = BuildAdminConnectionString(configuration);
    private string AdminTargetConnectionString => new NpgsqlConnectionStringBuilder(previewAdminConnectionString)
    {
        Database = new NpgsqlConnectionStringBuilder(connectionString).Database
    }.ConnectionString;
    private static readonly System.Text.RegularExpressions.Regex SafeName = new("^(?:lm|zl)-backup-[0-9]{8}T[0-9]{6}Z(?:-[a-f0-9]{8,32})?(?:-safety)?\\.dump$", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly Regex PreviewDatabaseName = new("^lm_preview_[0-9]{14}_[a-f0-9]{32}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly ConcurrentDictionary<string, PreviewSession> previews = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string Code, string Purpose, DateTimeOffset ExpiresAt)> restoreChallenges = new(StringComparer.Ordinal);
    private sealed record PreviewSession(string DatabaseName, string ConnectionString, string FileName, DateTimeOffset ExpiresAt, string ConfirmationCode, IReadOnlyList<BackupPreviewTable> Tables);
    private sealed record SchemaSnapshot(long EstimatedRows, Dictionary<string, string> Columns);

    public BackupRestoreChallenge CreateRestoreChallenge(string purpose)
    {
        if (purpose is not ("upload" or "saved")) throw new ArgumentException("Nieprawidłowy rodzaj odtwarzania.");
        var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
        var code = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4));
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(10);
        restoreChallenges[token] = (code, purpose, expiresAt);
        foreach (var (key, value) in restoreChallenges.ToArray())
            if (value.ExpiresAt <= DateTimeOffset.UtcNow) restoreChallenges.TryRemove(key, out _);
        return new BackupRestoreChallenge(token, code, expiresAt);
    }

    public bool ConsumeRestoreChallenge(string token, string code, string purpose)
    {
        if (string.IsNullOrWhiteSpace(token) || !restoreChallenges.TryGetValue(token, out var challenge) ||
            challenge.Purpose != purpose || challenge.ExpiresAt <= DateTimeOffset.UtcNow) return false;
        var expected = System.Text.Encoding.ASCII.GetBytes(challenge.Code);
        var actual = System.Text.Encoding.ASCII.GetBytes((code ?? string.Empty).Trim().ToUpperInvariant());
        if (actual.Length != expected.Length || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(actual, expected)) return false;
        return restoreChallenges.TryRemove(token, out _);
    }

    private static string BuildAdminConnectionString(IConfiguration configuration)
    {
        var builder = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("Default") ?? throw new InvalidOperationException("Brak połączenia do podglądu kopii."));
        builder.Username = configuration["Backup:PreviewUsername"] ?? builder.Username;
        builder.Password = configuration["Backup:PreviewPassword"] ?? builder.Password;
        builder.Database = "postgres";
        return builder.ConnectionString;
    }

    public IReadOnlyList<BackupFileInfo> List()
    {
        Directory.CreateDirectory(directory);
        return Directory.GetFiles(directory, "*.dump")
            .Select(path => new FileInfo(path))
            .Where(file => SafeName.IsMatch(file.Name))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ThenByDescending(file => file.Name, StringComparer.Ordinal)
            .Select(file => new BackupFileInfo(file.Name, file.Length, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero)))
            .ToList();
    }

    public async Task<IReadOnlyList<BackupFileInfo>> ListValidatedAsync(CancellationToken ct)
    {
        var files = List();
        var result = new List<BackupFileInfo>(files.Count);
        foreach (var file in files)
        {
            var isValid = false;
            try { await ValidateAsync(Resolve(file.FileName), ct); isValid = true; }
            catch (BackupArchiveException ex) when (ex.StatusCode == 422)
            {
                logger.LogWarning("Ignoring invalid retained backup {BackupFile}: {Reason}", file.FileName, ex.Message);
            }
            result.Add(file with { IsValid = isValid });
        }
        return result;
    }

    public string Resolve(string fileName)
    {
        if (!SafeName.IsMatch(fileName)) throw new ArgumentException("Nieprawidłowa nazwa kopii zapasowej.");
        var path = Path.GetFullPath(Path.Combine(directory, fileName));
        if (!path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(path)) throw new FileNotFoundException("Nie znaleziono kopii zapasowej.");
        return path;
    }

    public async Task<string> CreateAsync(string? suffix = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(directory);
        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var marker = suffix == "safety" ? "-safety" : "";
        var name = $"zl-backup-{stamp}-{Guid.NewGuid():N}{marker}.dump";
        var path = Path.Combine(directory, name);
        try
        {
            var targetConnection = AdminTargetConnectionString;
            await RunPostgresToolAsync("pg_dump", BuildConnectionArgs(targetConnection).Concat(["--format=custom", "--no-owner", "--no-acl", "--exclude-table=public._zl_accounts", "--exclude-table=public._zl_account_sessions", "--file", path]), ct, targetConnection);
            await ValidateAsync(path, ct);
            logger.LogInformation("Created database backup {BackupFile}.", name);
            return name;
        }
        catch
        {
            if (File.Exists(path)) File.Delete(path);
            throw;
        }
    }

    private string TableDirectory(Guid id) => Path.Combine(directory, "tables", id.ToString("N"));
    private readonly SemaphoreSlim tableBackupLock = new(1, 1);
    private static readonly Regex SafeTableBackupName = new(@"\Azl-table-[0-9]{8}T[0-9]{6}Z-[a-f0-9]{32}\.dump\z", RegexOptions.CultureInvariant);

    public IReadOnlyList<BackupFileInfo> ListTableBackups(Guid id)
    {
        var folder = TableDirectory(id);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.dump").Select(path => new FileInfo(path))
            .Where(file => SafeTableBackupName.IsMatch(file.Name))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file => new BackupFileInfo(file.Name, file.Length, new DateTimeOffset(file.LastWriteTimeUtc))).ToList();
    }

    public string ResolveTableBackup(Guid id, string name)
    {
        if (!SafeTableBackupName.IsMatch(name)) throw new ArgumentException("Nieprawidłowa nazwa kopii tabeli.");
        var path = Path.Combine(TableDirectory(id), name);
        if (!File.Exists(path)) throw new KeyNotFoundException("Nie znaleziono kopii tabeli.");
        return path;
    }

    public async Task CreateTableBackupAsync(Guid id, string tableName, int retention, TimeSpan? interval, CancellationToken ct)
    {
        await tableBackupLock.WaitAsync(ct);
        try
        {
            var latest = ListTableBackups(id).FirstOrDefault();
            if (interval is { } delay && latest is not null && DateTimeOffset.UtcNow - latest.CreatedAt < delay) return;
            var folder = TableDirectory(id);
            Directory.CreateDirectory(folder);
            var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
            var destination = Path.Combine(folder, $"zl-table-{stamp}-{Guid.NewGuid():N}.dump");
            var temporary = destination + ".partial";
            try
            {
                var relationPattern = "public.\"" + tableName.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
                await RunPostgresToolAsync("pg_dump", BuildConnectionArgs().Concat(
                    ["--format=custom", "--no-owner", "--no-acl", "--strict-names", "--table", relationPattern, "--file", temporary]), ct);
                await ValidateAsync(temporary, ct);
                File.Move(temporary, destination);
                foreach (var expired in ListTableBackups(id).Skip(retention))
                    File.Delete(Path.Combine(folder, expired.FileName));
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { tableBackupLock.Release(); }
    }

    public async Task RequireRetainedArchiveAsync(string uploadedPath, CancellationToken ct)
    {
        await using var uploaded = File.OpenRead(uploadedPath);
        var digest = await System.Security.Cryptography.SHA256.HashDataAsync(uploaded, ct);
        foreach (var saved in List().Where(file => file.Length == uploaded.Length))
        {
            try
            {
                await using var original = File.OpenRead(Resolve(saved.FileName));
                var originalDigest = await System.Security.Cryptography.SHA256.HashDataAsync(original, ct);
                if (System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(digest, originalDigest)) return;
            }
            catch (FileNotFoundException) { }
        }
        throw new BackupArchiveException("Przesłany plik nie odpowiada kopii przechowywanej na tym serwerze.", 422);
    }

    public async Task ValidateAsync(string filePath, CancellationToken ct)
    {
        if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0) throw new BackupArchiveException("Plik kopii jest pusty albo nie istnieje.", 422);
        await RunPostgresToolAsync("pg_restore", ["--list", filePath], ct);
    }

    public async Task RestoreAsync(string filePath, CancellationToken ct)
    {
        await ValidateAsync(filePath, ct);
        await CreateAsync("safety", ct);
        await RunPostgresToolAsync("pg_restore", BuildConnectionArgs().Concat(
            ["--clean", "--if-exists", "--no-owner", "--no-acl", "--exit-on-error", "--single-transaction", filePath]), ct);
        // A dump also restores the migration history. Bring its schema up to the running version.
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync(CancellationToken.None);
        logger.LogWarning("Restored database from backup file {BackupFile}.", Path.GetFileName(filePath));
    }

    public void Prune(int keepCount)
    {
        var files = List();
        var regular = files.Where(file => !file.FileName.EndsWith("-safety.dump", StringComparison.Ordinal));
        var safety = files.Where(file => file.FileName.EndsWith("-safety.dump", StringComparison.Ordinal));
        foreach (var file in regular.Skip(Math.Clamp(keepCount, 1, 100)).Concat(safety.Skip(3)))
            File.Delete(Resolve(file.FileName));
    }

    public async Task<BackupPreviewInfo> OpenPreviewAsync(string fileName, CancellationToken ct)
    {
        await RemoveExpiredPreviewsAsync(ct);
        var filePath = Resolve(fileName);
        await ValidateAsync(filePath, ct);
        var token = Guid.NewGuid().ToString("N");
        var databaseName = $"lm_preview_{DateTimeOffset.UtcNow:yyyyMMddHHmmss}_{token}";
        await CreatePreviewDatabaseAsync(databaseName, ct);
        try
        {
            var previewConnection = new NpgsqlConnectionStringBuilder(previewAdminConnectionString) { Database = databaseName }.ConnectionString;
            await RunPostgresToolAsync("pg_restore", BuildConnectionArgs(previewConnection).Concat(["--clean", "--if-exists", "--no-owner", "--no-acl", "--exit-on-error", "--single-transaction", filePath]), ct, previewConnection);
            var tables = await ReadPreviewTablesAsync(previewConnection, ct);
            var expiresAt = DateTimeOffset.UtcNow.AddMinutes(15);
            var confirmationCode = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4));
            previews[token] = new PreviewSession(databaseName, previewConnection, fileName, expiresAt, confirmationCode, tables);
            return new BackupPreviewInfo(token, fileName, expiresAt, confirmationCode, tables);
        }
        catch
        {
            await DropPreviewDatabaseAsync(databaseName, ct);
            throw;
        }
    }

    public async Task<BackupPreviewPage> ReadPreviewPageAsync(string token, string schemaName, string tableName, int page, int pageSize, string confirmation, CancellationToken ct)
    {
        await RemoveExpiredPreviewsAsync(ct);
        if (!previews.TryGetValue(token, out var preview)) throw new KeyNotFoundException("Sesja podglądu wygasła. Otwórz kopię ponownie.");
        var expected = System.Text.Encoding.ASCII.GetBytes(preview.ConfirmationCode);
        var actual = System.Text.Encoding.ASCII.GetBytes(confirmation ?? string.Empty);
        if (actual.Length != expected.Length || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(actual, expected))
            throw new UnauthorizedAccessException("Wpisz jednorazowy kod wyświetlony dla tej sesji, aby odblokować rekordy.");
        if (!preview.Tables.Any(item => item.SchemaName == schemaName && item.TableName == tableName)) throw new ArgumentException("Tabela nie należy do wybranej kopii.");
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 30);
        await using var connection = new NpgsqlConnection(preview.ConnectionString);
        await connection.OpenAsync(ct);
        var tableRef = $"{QuoteIdentifier(schemaName)}.{QuoteIdentifier(tableName)}";
        var estimatedRows = preview.Tables.Single(item => item.SchemaName == schemaName && item.TableName == tableName).EstimatedRows;
        var rows = new List<Dictionary<string, object?>>();
        await using (var command = new NpgsqlCommand($"SELECT * FROM {tableRef} LIMIT @limit OFFSET @offset", connection))
        {
            command.Parameters.AddWithValue("limit", pageSize + 1);
            command.Parameters.AddWithValue("offset", (long)(page - 1) * pageSize);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var row = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (var index = 0; index < reader.FieldCount; index++)
                    row[reader.GetName(index)] = await reader.IsDBNullAsync(index, ct) ? null : reader.GetValue(index);
                rows.Add(row);
            }
        }
        var hasMore = rows.Count > pageSize;
        if (hasMore) rows.RemoveAt(rows.Count - 1);
        return new BackupPreviewPage(schemaName, tableName, estimatedRows, page, pageSize, hasMore, rows);
    }

    public async Task ClosePreviewAsync(string token, CancellationToken ct)
    {
        if (previews.TryRemove(token, out var preview)) await DropPreviewDatabaseAsync(preview.DatabaseName, ct);
    }

    public async Task<BackupComparison> CompareAsync(string beforeFileName, string afterFileName, CancellationToken ct)
    {
        if (string.Equals(beforeFileName, afterFileName, StringComparison.Ordinal)) throw new ArgumentException("Wybierz dwie różne kopie do porównania.");
        var beforePath = Resolve(beforeFileName);
        var afterPath = Resolve(afterFileName);
        await ValidateAsync(beforePath, ct);
        await ValidateAsync(afterPath, ct);
        await RemoveExpiredPreviewsAsync(ct);
        var beforeDatabase = $"lm_preview_{DateTimeOffset.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}";
        var afterDatabase = $"lm_preview_{DateTimeOffset.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}";
        try
        {
            await CreatePreviewDatabaseAsync(beforeDatabase, ct);
            await CreatePreviewDatabaseAsync(afterDatabase, ct);
            var beforeConnection = new NpgsqlConnectionStringBuilder(previewAdminConnectionString) { Database = beforeDatabase }.ConnectionString;
            var afterConnection = new NpgsqlConnectionStringBuilder(previewAdminConnectionString) { Database = afterDatabase }.ConnectionString;
            await RunPostgresToolAsync("pg_restore", BuildConnectionArgs(beforeConnection).Concat(["--clean", "--if-exists", "--no-owner", "--no-acl", "--exit-on-error", "--single-transaction", beforePath]), ct, beforeConnection);
            await RunPostgresToolAsync("pg_restore", BuildConnectionArgs(afterConnection).Concat(["--clean", "--if-exists", "--no-owner", "--no-acl", "--exit-on-error", "--single-transaction", afterPath]), ct, afterConnection);
            var before = await ReadSchemaSnapshotAsync(beforeConnection, ct);
            var after = await ReadSchemaSnapshotAsync(afterConnection, ct);
            var tableNames = before.Keys.Union(after.Keys, StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal);
            var result = new List<BackupComparisonTable>();
            foreach (var name in tableNames)
            {
                var parts = name.Split('\0', 2);
                before.TryGetValue(name, out var oldTable);
                after.TryGetValue(name, out var newTable);
                var oldColumns = oldTable is null ? Enumerable.Empty<string>() : oldTable.Columns.Keys;
                var newColumns = newTable is null ? Enumerable.Empty<string>() : newTable.Columns.Keys;
                var added = newTable is null ? Array.Empty<string>() : newColumns.Except(oldColumns, StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal).ToArray();
                var removed = oldTable is null ? Array.Empty<string>() : oldColumns.Except(newColumns, StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal).ToArray();
                var changed = oldTable is null || newTable is null ? Array.Empty<string>() : oldTable.Columns.Keys.Intersect(newTable.Columns.Keys, StringComparer.Ordinal).Where(column => oldTable.Columns[column] != newTable.Columns[column]).OrderBy(value => value, StringComparer.Ordinal).ToArray();
                var kind = oldTable is null ? "added" : newTable is null ? "removed" : added.Length + removed.Length + changed.Length > 0 ? "structure-changed" : oldTable.EstimatedRows != newTable.EstimatedRows ? "row-estimate-changed" : "unchanged";
                result.Add(new BackupComparisonTable(parts[0], parts[1], kind, oldTable?.EstimatedRows, newTable?.EstimatedRows, added, removed, changed));
            }
            return new BackupComparison(beforeFileName, afterFileName, result);
        }
        finally
        {
            await DropPreviewDatabaseAsync(beforeDatabase, ct);
            await DropPreviewDatabaseAsync(afterDatabase, ct);
        }
    }

    private async Task<Dictionary<string, SchemaSnapshot>> ReadSchemaSnapshotAsync(string targetConnectionString, CancellationToken ct)
    {
        var result = new Dictionary<string, SchemaSnapshot>(StringComparer.Ordinal);
        await using var connection = new NpgsqlConnection(targetConnectionString);
        await connection.OpenAsync(ct);
        const string sql = "SELECT n.nspname,c.relname,GREATEST(c.reltuples,0)::bigint,a.attname,format_type(a.atttypid,a.atttypmod)||CASE WHEN a.attnotnull THEN ' NOT NULL' ELSE '' END FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace LEFT JOIN pg_attribute a ON a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped WHERE c.relkind IN ('r','p') AND n.nspname NOT IN ('pg_catalog','information_schema') ORDER BY n.nspname,c.relname,a.attnum";
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var key = reader.GetString(0) + "\0" + reader.GetString(1);
            if (!result.TryGetValue(key, out var snapshot)) result[key] = snapshot = new SchemaSnapshot(reader.GetInt64(2), new Dictionary<string, string>(StringComparer.Ordinal));
            if (!reader.IsDBNull(3)) snapshot.Columns[reader.GetString(3)] = reader.GetString(4);
        }
        return result;
    }

    private async Task<IReadOnlyList<BackupPreviewTable>> ReadPreviewTablesAsync(string previewConnectionString, CancellationToken ct)
    {
        var tables = new List<BackupPreviewTable>();
        await using var connection = new NpgsqlConnection(previewConnectionString);
        await connection.OpenAsync(ct);
        const string sql = "SELECT n.nspname,c.relname,GREATEST(c.reltuples,0)::bigint FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind IN ('r','p') AND n.nspname NOT IN ('pg_catalog','information_schema') ORDER BY n.nspname,c.relname";
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) tables.Add(new BackupPreviewTable(reader.GetString(0), reader.GetString(1), reader.GetInt64(2)));
        return tables;
    }

    private async Task CreatePreviewDatabaseAsync(string databaseName, CancellationToken ct)
    {
        var adminConnectionString = new NpgsqlConnectionStringBuilder(previewAdminConnectionString) { Database = "postgres" }.ConnectionString;
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand($"CREATE DATABASE {QuoteIdentifier(databaseName)} TEMPLATE template0", connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task DropPreviewDatabaseAsync(string databaseName, CancellationToken ct)
    {
        if (!PreviewDatabaseName.IsMatch(databaseName)) return;
        var adminConnectionString = new NpgsqlConnectionStringBuilder(previewAdminConnectionString) { Database = "postgres" }.ConnectionString;
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(ct);
        await using (var terminate = new NpgsqlCommand("SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname=@database AND pid<>pg_backend_pid()", connection))
        {
            terminate.Parameters.AddWithValue("database", databaseName);
            await terminate.ExecuteNonQueryAsync(ct);
        }
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {QuoteIdentifier(databaseName)}", connection);
        await drop.ExecuteNonQueryAsync(ct);
    }

    private async Task RemoveExpiredPreviewsAsync(CancellationToken ct)
    {
        foreach (var (token, preview) in previews.ToArray())
        {
            if (preview.ExpiresAt > DateTimeOffset.UtcNow || !previews.TryRemove(token, out _)) continue;
            try { await DropPreviewDatabaseAsync(preview.DatabaseName, ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogWarning(ex, "Could not remove expired backup preview database."); }
        }
        var adminConnectionString = new NpgsqlConnectionStringBuilder(previewAdminConnectionString) { Database = "postgres" }.ConnectionString;
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(ct);
        var knownDatabases = previews.Values.Select(item => item.DatabaseName).ToHashSet(StringComparer.Ordinal);
        var orphaned = new List<string>();
        await using (var command = new NpgsqlCommand("SELECT datname FROM pg_database WHERE datname LIKE 'lm_preview_%'", connection))
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
            {
                var name = reader.GetString(0);
                if (!knownDatabases.Contains(name) && PreviewDatabaseName.IsMatch(name) &&
                    DateTime.TryParseExact(name[11..25], "yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var created) &&
                    created.ToUniversalTime() < DateTime.UtcNow.AddHours(-1)) orphaned.Add(name);
            }
        foreach (var name in orphaned)
        {
            try { await DropPreviewDatabaseAsync(name, ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogWarning(ex, "Could not remove orphaned backup preview database {DatabaseName}.", name); }
        }
    }

    private static string QuoteIdentifier(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private IEnumerable<string> BuildConnectionArgs(string? targetConnectionString = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(targetConnectionString ?? connectionString);
        return ["--host", builder.Host ?? "localhost", "--port", builder.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), "--username", builder.Username ?? string.Empty, "--dbname", builder.Database ?? string.Empty];
    }

    private async Task RunPostgresToolAsync(string executable, IEnumerable<string> arguments, CancellationToken ct, string? credentialConnectionString = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(credentialConnectionString ?? connectionString);
        var start = new ProcessStartInfo(executable) { RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        if (!string.IsNullOrEmpty(builder.Password)) start.Environment["PGPASSWORD"] = builder.Password;
        start.Environment["PGSSLMODE"] = builder.SslMode switch { SslMode.Disable => "disable", SslMode.Allow => "allow", SslMode.Prefer => "prefer", SslMode.Require => "require", SslMode.VerifyCA => "verify-ca", SslMode.VerifyFull => "verify-full", _ => "prefer" };
        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
            var errorTask = process.StandardError.ReadToEndAsync(ct);
            try { await process.WaitForExitAsync(ct); }
            catch (OperationCanceledException)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                await process.WaitForExitAsync(CancellationToken.None);
                throw;
            }
            var error = await errorTask;
            if (process.ExitCode != 0)
            {
                logger.LogError("PostgreSQL tool {Executable} exited with code {ExitCode}: {Error}", executable, process.ExitCode, error.Trim());
                if (error.Contains("server version mismatch", StringComparison.OrdinalIgnoreCase))
                    throw new BackupArchiveException("Wersja narzędzia PostgreSQL nie pasuje do serwera. Obraz backendu musi używać narzędzi PostgreSQL 17.");
                if (error.Contains("input file is too short", StringComparison.OrdinalIgnoreCase) || error.Contains("does not appear to be a valid archive", StringComparison.OrdinalIgnoreCase))
                    throw new BackupArchiveException("Plik kopii jest niekompletny lub uszkodzony i nie może zostać odtworzony.", 422);
                throw new BackupArchiveException($"Operacja {executable} nie powiodła się. Szczegóły zapisano w logu serwera.");
            }
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException("Brak narzędzi PostgreSQL pg_dump/pg_restore w obrazie backendu.", ex);
        }
    }
}
