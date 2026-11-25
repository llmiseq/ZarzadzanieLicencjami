using System.Text.Json;
using LicenseManager.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Controllers;

// Zwraca uprawnienia bieżącej sesji do budowy menu i widoków.
[ApiController, Route("api/access"), Authorize]
public sealed class AccessController(AppDbContext db) : ControllerBase
{
    [HttpGet("me")]
    public async Task<IActionResult> Current(CancellationToken ct)
    {
        if (User.IsInRole("Admin")) return Ok(new { permissions = Array.Empty<string>(), isAdmin = true });
        if (!Guid.TryParse(User.FindFirst("employee_id")?.Value, out var id)) return Ok(new { permissions = Array.Empty<string>(), isAdmin = false });
        var json = await db.Employees.AsNoTracking().Where(employee => employee.Id == id).Select(employee => employee.PermissionsJson).SingleOrDefaultAsync(ct);
        try { return Ok(new { permissions = json is null ? Array.Empty<string>() : JsonSerializer.Deserialize<string[]>(json) ?? [], isAdmin = false }); }
        catch (JsonException) { return Ok(new { permissions = Array.Empty<string>(), isAdmin = false }); }
    }
}
