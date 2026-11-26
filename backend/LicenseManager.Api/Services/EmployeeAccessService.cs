using System.Security.Claims;
using System.Text.Json;
using LicenseManager.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Services;

/// <summary>Reads fine-grained feature grants stored on a directory employee.</summary>
public sealed class EmployeeAccessService(AppDbContext db)
{
    // Grupy zarządzają rekordami i raportami swoich tabel. Uprawnienia do zasobów całej instalacji
    // (kopie zapasowe, dziennik i archiwum PDF) nie są częścią grupowego profilu.
    internal static readonly HashSet<string> WorkgroupPermissions = new(StringComparer.Ordinal)
    {
        "records.create", "records.edit", "records.archive", "records.delete", "records.restore", "records.history",
        "export.csv", "export.pdf", "export.expert", "notifications.view"
    };

    public async Task<bool> HasAsync(ClaimsPrincipal user, string permission, CancellationToken ct) =>
        user.IsInRole("Admin") || (await CurrentAsync(user, ct)).Contains(permission, StringComparer.Ordinal);

    public Task<string[]> CurrentAsync(ClaimsPrincipal user, CancellationToken ct) =>
        Guid.TryParse(user.FindFirst("employee_id")?.Value, out var employeeId)
            ? CurrentForEmployeeAsync(employeeId, ct) : Task.FromResult(Array.Empty<string>());

    internal async Task<string[]> CurrentForEmployeeAsync(Guid employeeId, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking().Where(item => item.Id == employeeId && !item.IsArchived)
            .Select(item => new { item.PermissionsJson, item.WorkgroupId }).SingleOrDefaultAsync(ct);
        if (employee is null) return [];
        if (employee.WorkgroupId is null) return ReadList(employee.PermissionsJson);

        var group = await db.Workgroups.AsNoTracking().Where(item => item.Id == employee.WorkgroupId)
            .Select(item => new { item.PermissionsJson, item.HiddenModulesJson }).SingleOrDefaultAsync(ct);
        if (group is null) return [];
        var hidden = ReadList(group.HiddenModulesJson).ToHashSet(StringComparer.Ordinal);
        return ReadList(group.PermissionsJson).Where(permission => WorkgroupPermissions.Contains(permission)
            && !(hidden.Contains("buffer") && permission == "records.restore")
            && !(hidden.Contains("notifications") && permission == "notifications.view")
            && !(hidden.Contains("reports") && permission.StartsWith("export.", StringComparison.Ordinal))).ToArray();
    }

    private static string[] ReadList(string value)
    {
        try { return JsonSerializer.Deserialize<string[]>(value) ?? []; }
        catch (JsonException) { return []; }
    }

    public Task<bool> RequireAsync(ClaimsPrincipal user, string permission, CancellationToken ct) => HasAsync(user, permission, ct);
}
