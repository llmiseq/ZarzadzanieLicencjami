using LicenseManager.Api.Data;
using LicenseManager.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace LicenseManager.Api.Tests;

public sealed class DynamicTableValidationTests
{
    private static DynamicTableService CreateService()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=localhost;Database=unused").Options;
        return new DynamicTableService(new AppDbContext(options), new ConfigurationBuilder().Build());
    }

    [Theory]
    [InlineData("licenses; DROP TABLE users")]
    [InlineData("_lm_tables")]
    [InlineData("9bad_name")]
    public async Task RejectsUnsafeTableIdentifiersBeforeConnecting(string name)
    {
        var service = CreateService();
        var input = new CreateTableInput(name, "", [new ColumnInput("id", "INTEGER", IsPrimaryKey: true)]);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(input, CancellationToken.None));
    }

    [Fact]
    public async Task RejectsUnlistedColumnTypesBeforeConnecting()
    {
        var service = CreateService();
        var input = new CreateTableInput("safe_table", "", [new ColumnInput("id", "INTEGER", IsPrimaryKey: true), new ColumnInput("payload", "JSONB")]);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(input, CancellationToken.None));
    }

    [Fact]
    public async Task RejectsAutoIncrementOnNonIntegerTypes()
    {
        var service = CreateService();
        var input = new CreateTableInput("safe_table", "", [new ColumnInput("id", "UUID", IsPrimaryKey: true, IsAutoIncrement: true)]);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(input, CancellationToken.None));
    }
}
