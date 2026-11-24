using System.Text.Json;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace LicenseManager.Api.IntegrationTests;

public sealed class DynamicTablePostgresTests
{
    [Fact]
    public async Task AcceptsFormNumbersAndReportsInvalidFields()
    {
        var connectionString = Environment.GetEnvironmentVariable("LICENSE_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString)
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)).Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        var service = new DynamicTableService(db, new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:Default"] = connectionString }).Build());
        var table = await service.CreateAsync(new CreateTableInput("test_form_" + Guid.NewGuid().ToString("N")[..12], "", [
            new ColumnInput("id", "BIGINT", IsPrimaryKey: true, IsAutoIncrement: true),
            new ColumnInput("count", "INTEGER", IsNullable: false),
            new ColumnInput("large", "BIGINT"),
            new ColumnInput("amount", "NUMERIC"),
            new ColumnInput("ratio", "DOUBLE PRECISION"),
            new ColumnInput("date", "DATE")
        ]), CancellationToken.None);
        try
        {
            using var values = JsonDocument.Parse("""{"count":"12","large":"9007199254740993","amount":"123.45","ratio":"1.25e2","date":""}""");
            var key = await service.InsertAsync(table.Id, values.RootElement, null, true, CancellationToken.None);
            var rows = await service.ReadFilteredAsync(table.Id, null, true, 1, 25, null, "id", false, null, "AND", CancellationToken.None);
            Assert.Equal(12, rows.Items[0]["count"]);
            Assert.Equal(9007199254740993L, rows.Items[0]["large"]);
            Assert.Equal(123.45m, rows.Items[0]["amount"]);
            Assert.Equal(125d, rows.Items[0]["ratio"]);
            Assert.Null(rows.Items[0]["date"]);
            using var update = JsonDocument.Parse("""{"count":"13"}""");
            await service.UpdateAsync(table.Id, key!, update.RootElement, null, true, CancellationToken.None);
            foreach (var invalid in new[] { "1.5", "abc", "2147483648", "" })
            {
                using var bad = JsonDocument.Parse(JsonSerializer.Serialize(new { count = invalid }));
                var error = await Assert.ThrowsAsync<ArgumentException>(() => service.InsertAsync(table.Id, bad.RootElement, null, true, CancellationToken.None));
                Assert.Contains("count", error.Message);
            }
            rows = await service.ReadFilteredAsync(table.Id, null, true, 1, 25, null, "id", false, null, "AND", CancellationToken.None);
            Assert.Single(rows.Items);
            Assert.Equal(13, rows.Items[0]["count"]);
        }
        finally { await service.DeleteTableAsync(table.Id, CancellationToken.None); }
    }

    [Fact]
    public async Task CreatesWritesSearchesFiltersAndDropsPhysicalTable()
    {
        var connectionString = Environment.GetEnvironmentVariable("LICENSE_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString), "Set LICENSE_TEST_CONNECTION to a disposable PostgreSQL database.");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        var service = new DynamicTableService(db, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = connectionString }).Build());
        var tableName = "test_license_" + Guid.NewGuid().ToString("N")[..12];
        ManagedTable? table = null;
        Employee? employee = null;
        try
        {
            // This check runs after database name validation in the normal create flow.
            var unsupportedIdentity = new CreateTableInput(tableName, "", [
                new ColumnInput("id", "UUID", IsPrimaryKey: true, IsAutoIncrement: true)
            ]);
            var validation = await Assert.ThrowsAsync<ArgumentException>(
                () => service.CreateAsync(unsupportedIdentity, CancellationToken.None));
            Assert.Equal("AUTO INCREMENT wymaga INTEGER lub BIGINT.", validation.Message);

            table = await service.CreateAsync(new CreateTableInput(tableName, "integration test", [
                new ColumnInput("id", "BIGINT", IsPrimaryKey: true, IsAutoIncrement: true, IsNullable: false),
                new ColumnInput("license_key", "TEXT", IsNullable: false),
                new ColumnInput("expires_on", "DATE"),
                new ColumnInput("seats", "INTEGER"),
                new ColumnInput("archive_reference", "BIGINT"),
                new ColumnInput("is_current", "BOOLEAN", IsNullable: false, DefaultValue: "true")
            ]), CancellationToken.None);
            Assert.Empty(await service.ListAsync(null, false, CancellationToken.None));
            employee = new Employee { FirstName = "Test", LastName = "Reader" };
            db.Employees.Add(employee);
            db.TableGrants.Add(new TableGrant { EmployeeId = employee.Id, ManagedTableId = table.Id });
            await db.SaveChangesAsync();
            var visibleTables = await service.ListAsync(employee.Id, false, CancellationToken.None);
            Assert.Single(visibleTables);
            Assert.Equal(table.Id, visibleTables[0].Id);
            using var values = JsonDocument.Parse("{\"license_key\":\"integration-smoke\",\"expires_on\":\"2026-12-31\",\"seats\":42}");
            await service.InsertAsync(table.Id, values.RootElement, employeeId: null, isAdmin: true, ct: CancellationToken.None);
            await service.UpdateColumnPropertiesAsync(table.Id, "license_key", new ColumnPropertiesInput(false, false, true, null), CancellationToken.None);
            await service.AddColumnAsync(table.Id, new ColumnInput("enabled", "BOOLEAN", IsNullable: false, DefaultValue: "false"), CancellationToken.None);
            await service.AddColumnAsync(table.Id, new ColumnInput("converted_value", "TEXT", IsNullable: false, DefaultValue: "not-a-number"), CancellationToken.None);
            var typeChange = await service.ChangeTypeAsync(table.Id, "converted_value", "INTEGER", CancellationToken.None);
            Assert.Equal(1, typeChange.ClearedValues);
            Assert.True(typeChange.NullabilityRelaxed);
            Assert.True(typeChange.DefaultRemoved);
            await service.ChangeTypeAsync(table.Id, "seats", "BIGINT", CancellationToken.None);
            await service.RenameColumnAsync(table.Id, "seats", "seat_count", CancellationToken.None);
            var columnOrder = new List<string> { "seat_count", "id", "license_key", "expires_on", "enabled", "converted_value", "archive_reference", "is_current" };
            await service.ReorderColumnsAsync(table.Id, columnOrder, CancellationToken.None);
            var result = await service.ReadFilteredAsync(table.Id, null, true, 1, 25, "smoke", "seat_count", true, [
                new FilterInput("license_key", "contains", "smoke"),
                new FilterInput("expires_on", "gte", "2026-01-01"),
                new FilterInput("seat_count", "gte", "40")
            ], "AND", CancellationToken.None);
            Assert.Equal(1, result.Total);
            Assert.Equal(42, Convert.ToInt32(result.Items[0]["seat_count"]));
            Assert.Equal(false, result.Items[0]["enabled"]);
            Assert.Null(result.Items[0]["converted_value"]);
            Assert.Equal(columnOrder, result.Items[0].Keys);

            using var archivedValues = JsonDocument.Parse("{\"license_key\":\"integration-archived\",\"expires_on\":\"2025-12-31\",\"seat_count\":42,\"is_current\":false}");
            using var newValues = JsonDocument.Parse("{\"license_key\":\"integration-current\",\"expires_on\":\"2027-12-31\",\"seat_count\":42,\"is_current\":true}");
            var newIds = await service.ApplyArchiveBatchAsync(table.Id, [new ArchiveBatchItem("1", archivedValues.RootElement, newValues.RootElement)], employeeId: null, isAdmin: true, ct: CancellationToken.None);
            var afterArchive = await service.ReadFilteredAsync(table.Id, null, true, 1, 25, null, "id", false, null, "AND", CancellationToken.None);
            Assert.Equal(2, afterArchive.Total);
            Assert.Equal(2L, Convert.ToInt64(newIds[0]));
            Assert.Equal("integration-archived", afterArchive.Items[0]["license_key"]);
            Assert.False(Convert.ToBoolean(afterArchive.Items[0]["is_current"]));
            Assert.Equal("integration-current", afterArchive.Items[1]["license_key"]);
            using var rollbackOld = JsonDocument.Parse("{\"license_key\":\"must-roll-back\",\"is_current\":false}");
            using var duplicateNew = JsonDocument.Parse("{\"license_key\":\"integration-current\"}");
            await Assert.ThrowsAsync<ArgumentException>(() => service.ApplyArchiveBatchAsync(table.Id, [new ArchiveBatchItem("1", rollbackOld.RootElement, duplicateNew.RootElement)], employeeId: null, isAdmin: true, ct: CancellationToken.None));
            var afterRollback = await service.ReadFilteredAsync(table.Id, null, true, 1, 25, null, "id", false, null, "AND", CancellationToken.None);
            Assert.Equal(2, afterRollback.Total);
            Assert.Equal("integration-archived", afterRollback.Items[0]["license_key"]);
            await service.UpdateTableMetadataAsync(table.Id, tableName + "_renamed", "updated description", CancellationToken.None);
            Assert.Equal(tableName + "_renamed", (await service.GetTable(table.Id, CancellationToken.None)).Name);
        }
        finally
        {
            if (table is not null) await service.DeleteTableAsync(table.Id, CancellationToken.None);
            // Dropping the table already deletes its grants from the database.
            if (employee is not null) await db.Employees.Where(person => person.Id == employee.Id).ExecuteDeleteAsync();
        }
    }
}
