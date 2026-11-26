using System.Text.Json;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Controllers;

public sealed record WorkgroupInput(string Name, string? Description, Guid[] TableIds,
    string[] HiddenModules, bool SupportEnabled, SupportTopicInput[]? Topics, Guid[] MemberIds, string[] Permissions);

[ApiController, Authorize(Roles = "Admin"), Route("api/admin/workgroups")]
public sealed class WorkgroupsController(AppDbContext db, AuditService audit) : ControllerBase
{
    private static readonly HashSet<string> Modules =
        ["dashboard", "browse", "notifications", "reports", "account", "buffer", "archive", "tutorial"];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var groups = await db.Workgroups.AsNoTracking().Include(group => group.Tables)
            .OrderBy(group => group.Name).ToListAsync(ct);
        return Ok(groups.Select(Dto));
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
        if (input.Permissions is null || input.Permissions.Any(permission => !EmployeeAccessService.WorkgroupPermissions.Contains(permission)))
            return BadRequest(new { message = "Wybierz uprawnienia dostępne dla grup." });
        if (input.Topics is { } topics && (topics.Length > 30 || topics.Any(topic => string.IsNullOrWhiteSpace(topic.Name) || topic.Name.Trim().Length > 80)))
            return BadRequest(new { message = "Podaj do 30 tematów, każdy do 80 znaków." });
        if (await db.Workgroups.AnyAsync(group => group.Name == name && group.Id != id, ct))
            return Conflict(new { message = "Istnieje już grupa o tej nazwie." });

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var group = id is { } groupId
            ? await db.Workgroups.Include(item => item.Tables).SingleOrDefaultAsync(item => item.Id == groupId, ct)
            : new Workgroup { Name = name };
        if (group is null) return NotFound();

        var tableIds = (input.TableIds ?? []).ToHashSet();
        if (await db.ManagedTables.CountAsync(table => tableIds.Contains(table.Id), ct) != tableIds.Count)
            return BadRequest(new { message = "Co najmniej jedna tabela już nie istnieje." });

        var memberIds = (input.MemberIds ?? []).ToHashSet();
        var members = await db.Employees.Where(employee => !employee.IsArchived &&
            (memberIds.Contains(employee.Id) || employee.WorkgroupId == group.Id)).ToListAsync(ct);
        if (members.Count(employee => memberIds.Contains(employee.Id)) != memberIds.Count)
            return BadRequest(new { message = "Wybierz istniejących, aktywnych użytkowników." });

        var movedMembers = members.Where(employee => employee.WorkgroupId != (memberIds.Contains(employee.Id) ? (Guid?)group.Id : null)).ToList();
        foreach (var employee in movedMembers)
            employee.WorkgroupId = memberIds.Contains(employee.Id) ? group.Id : null;

        var hiddenModules = JsonSerializer.Serialize(input.HiddenModules.Distinct().Order(StringComparer.Ordinal));
        var permissions = JsonSerializer.Serialize(input.Permissions.Distinct().Order(StringComparer.Ordinal));
        var supportTopics = input.Topics is null ? null : JsonSerializer.Serialize(input.Topics
            .Select(topic => topic with { Name = topic.Name.Trim() })
            .DistinctBy(topic => topic.Name, StringComparer.OrdinalIgnoreCase));
        var rulesChanged = group.HiddenModulesJson != hiddenModules || group.PermissionsJson != permissions ||
            group.SupportEnabled != input.SupportEnabled || group.SupportTopicsJson != supportTopics ||
            !group.Tables.Select(link => link.ManagedTableId).ToHashSet().SetEquals(tableIds);

        group.Name = name;
        group.Description = description;
        group.HiddenModulesJson = hiddenModules;
        group.PermissionsJson = permissions;
        group.SupportEnabled = input.SupportEnabled;
        group.SupportTopicsJson = supportTopics;

        foreach (var link in group.Tables.Where(link => !tableIds.Contains(link.ManagedTableId)).ToList())
            group.Tables.Remove(link);
        foreach (var tableId in tableIds.Where(tableId => group.Tables.All(link => link.ManagedTableId != tableId)))
            group.Tables.Add(new WorkgroupTable { WorkgroupId = group.Id, ManagedTableId = tableId });

        if (id is null) db.Workgroups.Add(group);

        // Zmiana oddziału zamyka stare sesje. Kolejne logowanie pobiera ustawienia nowej grupy.
        var movedIds = movedMembers.Select(employee => employee.Id).Concat(rulesChanged ? memberIds : []).Distinct().ToArray();
        if (movedIds.Length != 0)
            await db.Accounts.Where(account => account.EmployeeId.HasValue && movedIds.Contains(account.EmployeeId.Value))
                .ExecuteUpdateAsync(update => update.SetProperty(account => account.SessionVersion, Guid.NewGuid()), ct);
        await audit.WriteAsync(id is null ? "WORKGROUP_CREATE" : "WORKGROUP_UPDATE", null,
            new { group.Id, group.Name, tableIds, memberIds, input.HiddenModules, input.Permissions, input.SupportEnabled }, ct);
        await transaction.CommitAsync(ct);
        return Ok(Dto(group));
    }

    private static object Dto(Workgroup group) => new {
        group.Id, group.Name, group.Description, group.SupportEnabled,
        tableIds = group.Tables.Select(link => link.ManagedTableId),
        permissions = JsonSerializer.Deserialize<string[]>(group.PermissionsJson),
        hiddenModules = JsonSerializer.Deserialize<string[]>(group.HiddenModulesJson),
        topics = group.SupportTopicsJson is null ? null : JsonSerializer.Deserialize<SupportTopicInput[]>(group.SupportTopicsJson)
    };
}
