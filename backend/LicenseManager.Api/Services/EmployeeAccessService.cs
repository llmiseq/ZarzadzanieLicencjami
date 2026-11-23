using System.Security.Claims;
using System.Text.Json;
using LicenseManager.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Services;

/// <summary>Reads fine-grained feature grants stored on a directory employee.</summary>
public sealed class EmployeeAccessService(AppDbContext db)
{
    public async Task<bool> HasAsync(ClaimsPrincipal user, string permission, CancellationToken ct)
    {
        // Admin remains the system-wide override; regular users need a trusted
        // employee_id claim and an explicit permission in the saved grant list.
        if (user.IsInRole("Admin")) return true;
        if (!Guid.TryParse(user.FindFirst("employee_id")?.Value, out var employeeId)) return false;
        var permissions = await db.Employees.AsNoTracking().Where(employee => employee.Id == employeeId)
            .Select(employee => employee.PermissionsJson).SingleOrDefaultAsync(ct);
        if (permissions is null) return false;
        try { return (JsonSerializer.Deserialize<string[]>(permissions) ?? []).Contains(permission, StringComparer.Ordinal); }
        catch (JsonException) { return false; }
    }

    public async Task<bool> RequireAsync(ClaimsPrincipal user, string permission, CancellationToken ct) => await HasAsync(user, permission, ct);
}
