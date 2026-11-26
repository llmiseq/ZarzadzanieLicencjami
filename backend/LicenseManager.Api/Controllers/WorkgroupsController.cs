using System.Text.Json;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Controllers;

public sealed record WorkgroupInput(string Name, string? Description, string[] HiddenModules, bool SupportEnabled);

[ApiController, Authorize(Roles = "Admin"), Route("api/admin/workgroups")]
public sealed class WorkgroupsController(AppDbContext db, AuditService audit) : ControllerBase
{
    private static readonly HashSet<string> Modules =
        ["dashboard", "browse", "notifications", "reports", "account", "buffer", "archive", "tutorial"];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var groups = await db.Workgroups.AsNoTracking().OrderBy(group => group.Name).ToListAsync(ct);
        var memberCounts = await db.Employees.AsNoTracking()
            .Where(employee => !employee.IsArchived && employee.WorkgroupId.HasValue)
            .GroupBy(employee => employee.WorkgroupId!.Value)
            .Select(group => new { Id = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Id, group => group.Count, ct);
        return Ok(groups.Select(group => Dto(group, memberCounts.GetValueOrDefault(group.Id))));
    }

    [HttpPost]
    public Task<IActionResult> Create(WorkgroupInput input, CancellationToken ct) => Save(null, input, ct);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Update(Guid id, WorkgroupInput input, CancellationToken ct) => Save(id, input, ct);

    private async Task<IActionResult> Save(Guid? id, WorkgroupInput input, CancellationToken ct)
    {
        var name = input.Name?.Trim();
        var description = input.Description?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || description.Length > 300)
            return BadRequest(new { message = "Podaj nazwę grupy do 100 znaków i opis do 300 znaków." });
        if (input.HiddenModules is null || input.HiddenModules.Any(module => !Modules.Contains(module)))
            return BadRequest(new { message = "Wybierz moduły z dostępnej listy." });
        if (await db.Workgroups.AnyAsync(group => group.Name == name && group.Id != id, ct))
            return Conflict(new { message = "Istnieje już grupa o tej nazwie." });

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var group = id is { } groupId
            ? await db.Workgroups.SingleOrDefaultAsync(item => item.Id == groupId, ct)
            : new Workgroup { Name = name };
        if (group is null) return NotFound();

        var hiddenModules = JsonSerializer.Serialize(input.HiddenModules.Distinct().Order(StringComparer.Ordinal));
        var visibilityChanged = group.HiddenModulesJson != hiddenModules || group.SupportEnabled != input.SupportEnabled;

        group.Name = name;
        group.Description = description;
        group.HiddenModulesJson = hiddenModules;
        group.SupportEnabled = input.SupportEnabled;
        if (id is null) db.Workgroups.Add(group);

        var members = db.Employees.Where(employee => !employee.IsArchived && employee.WorkgroupId == group.Id);
        // Odświeżenie sesji zmienia menu wszystkich członków po zmianie widoczności.
        if (id.HasValue && visibilityChanged)
            await db.Accounts.Where(account => members.Any(employee => employee.Id == account.EmployeeId))
                .ExecuteUpdateAsync(update => update.SetProperty(account => account.SessionVersion, Guid.NewGuid()), ct);

        await audit.WriteAsync(id is null ? "WORKGROUP_CREATE" : "WORKGROUP_UPDATE", null,
            new { group.Id, group.Name, input.HiddenModules, input.SupportEnabled }, ct);
        var memberCount = await members.CountAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(Dto(group, memberCount));
    }

    private static object Dto(Workgroup group, int memberCount) => new {
        group.Id, group.Name, group.Description, group.SupportEnabled, memberCount,
        hiddenModules = JsonSerializer.Deserialize<string[]>(group.HiddenModulesJson)
    };
}
