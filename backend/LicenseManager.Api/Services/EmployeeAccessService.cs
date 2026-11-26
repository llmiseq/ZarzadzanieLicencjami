using System.Security.Claims;
using System.Text.Json;
using LicenseManager.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Services;

/// <summary>Reads fine-grained feature grants stored on a directory employee.</summary>
public sealed class EmployeeAccessService(AppDbContext db)
{
    public async Task<bool> HasAsync(ClaimsPrincipal user, string permission, CancellationToken ct) =>
        user.IsInRole("Admin") || (await CurrentAsync(user, ct)).Contains(permission, StringComparer.Ordinal);

    public Task<string[]> CurrentAsync(ClaimsPrincipal user, CancellationToken ct) =>
        Guid.TryParse(user.FindFirst("employee_id")?.Value, out var employeeId)
            ? CurrentForEmployeeAsync(employeeId, ct) : Task.FromResult(Array.Empty<string>());

    internal async Task<string[]> CurrentForEmployeeAsync(Guid employeeId, CancellationToken ct)
    {
        var permissions = await db.Employees.AsNoTracking().Where(item => item.Id == employeeId && !item.IsArchived)
            .Select(item => item.PermissionsJson).SingleOrDefaultAsync(ct);
        return permissions is null ? [] : ReadList(permissions);
    }

    private static string[] ReadList(string value)
    {
        try { return JsonSerializer.Deserialize<string[]>(value) ?? []; }
        catch (JsonException) { return []; }
    }

    public Task<bool> RequireAsync(ClaimsPrincipal user, string permission, CancellationToken ct) => HasAsync(user, permission, ct);
}
