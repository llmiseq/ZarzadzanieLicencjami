using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LicenseManager.Api.Controllers;

// Zwraca uprawnienia bieżącej sesji do budowy menu i widoków.
[ApiController, Route("api/access"), Authorize]
public sealed class AccessController(EmployeeAccessService access) : ControllerBase
{
    [HttpGet("me")]
    public async Task<IActionResult> Current(CancellationToken ct)
    {
        var isAdmin = User.IsInRole("Admin");
        return Ok(new { permissions = isAdmin ? Array.Empty<string>() : await access.CurrentAsync(User, ct), isAdmin });
    }
}
