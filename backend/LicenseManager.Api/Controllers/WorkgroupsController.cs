using System.Text;
using System.Text.Json;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Controllers;

public sealed record WorkgroupAccessTemplate(Guid[] TableIds, string[] Permissions);
public sealed record WorkgroupInput(string Name, string? Description, string[] HiddenModules, bool SupportEnabled,
    WorkgroupAccessTemplate? AccessTemplate = null);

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
        var templates = groups.Where(group => group.AccessTemplateJson is not null).ToDictionary(group => group.Id,
            group => JsonSerializer.Deserialize<WorkgroupAccessTemplate>(group.AccessTemplateJson!)!);
        var tableIds = templates.Values.SelectMany(template => template.TableIds).Distinct().ToArray();
        var activeIds = (await ActiveTemplateTableIds(tableIds, ct)).ToHashSet();

        // Archiwizacja nie kasuje ustawień grupy. Kreator dostaje tylko tabele dostępne w danej chwili.
        return Ok(groups.Select(group =>
        {
            var template = templates.GetValueOrDefault(group.Id);
            if (template is not null)
                template = template with { TableIds = template.TableIds.Where(activeIds.Contains).ToArray() };
            return Dto(group, memberCounts.GetValueOrDefault(group.Id), template);
        }));
    }

    // The preview and CSV use the same field allowlist. Account data and secrets never enter the export.
    private static readonly IReadOnlyDictionary<string, string> MemberColumns = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["firstName"] = "Imię",
        ["lastName"] = "Nazwisko",
        ["department"] = "Dział",
        ["position"] = "Stanowisko",
        ["group"] = "Grupa pracownicza"
    };

    [HttpGet("{id:guid}/members")]
    public async Task<IActionResult> ExportMembers(Guid id, [FromQuery] string? columns, [FromQuery] bool download, CancellationToken ct)
    {
        var keys = columns is null ? MemberColumns.Keys.ToArray() : columns.Split(',').Distinct(StringComparer.Ordinal).ToArray();
        if (keys.Length == 0 || keys.Any(key => !MemberColumns.ContainsKey(key)))
            return BadRequest(new { message = "Wybierz co najmniej jedną kolumnę z listy." });

        var group = await db.Workgroups.AsNoTracking().Where(item => item.Id == id)
            .Select(item => new { item.Name }).SingleOrDefaultAsync(ct);
        if (group is null) return NotFound(new { message = "Nie znaleziono grupy." });

        var members = db.Employees.AsNoTracking().Where(employee => !employee.IsArchived && employee.WorkgroupId == id);
        var people = await members.OrderBy(employee => employee.LastName).ThenBy(employee => employee.FirstName).ThenBy(employee => employee.Id)
            .Select(employee => new { employee.FirstName, employee.LastName, employee.Department, employee.Position })
            .Take(download ? 100_001 : 25).ToListAsync(ct);
        var rows = people.Select(person => keys.Select(key => key switch
        {
            "firstName" => person.FirstName,
            "lastName" => person.LastName,
            "department" => person.Department,
            "position" => person.Position,
            "group" => group.Name,
            _ => ""
        }).ToArray());
        var headers = keys.Select(key => MemberColumns[key]).ToArray();

        if (!download) return Ok(new { headers, rows, total = await members.CountAsync(ct) });
        if (people.Count > 100_000)
            return BadRequest(new { message = "Grupa przekracza limit eksportu 100 000 członków." });

        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", headers.Select(CsvCell)));
        foreach (var row in rows) csv.AppendLine(string.Join(",", row.Select(CsvCell)));
        await audit.WriteAsync("WORKGROUP_MEMBERS_EXPORT", null, new { groupId = id, count = people.Count, columns = keys }, ct);
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
            "text/csv; charset=utf-8", "czlonkowie-grupy.csv");
    }

    private static string CsvCell(string value)
    {
        if (value.StartsWith('\t') || value.StartsWith('\r') || value.StartsWith('\n')
            || (value.TrimStart() is { Length: > 0 } text && "=+-@".Contains(text[0])))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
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

        var template = input.AccessTemplate;
        if (template is not null)
        {
            if (template.TableIds is null || template.Permissions is null)
                return BadRequest(new { message = "Szablon wymaga listy tabel i uprawnień." });

            var tableIds = template.TableIds.Distinct().ToArray();
            if ((await ActiveTemplateTableIds(tableIds, ct)).Count != tableIds.Length)
                return BadRequest(new { message = "Jedna z tabel szablonu jest niedostępna. Otwórz grupę ponownie i sprawdź listę tabel." });

            var permissions = AdminController.CleanPermissions(template.Permissions);
            if (permissions.Count != template.Permissions.Distinct(StringComparer.Ordinal).Count())
                return BadRequest(new { message = "Szablon zawiera nieznane uprawnienie." });

            template = new WorkgroupAccessTemplate(tableIds, permissions.ToArray());
        }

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
        group.AccessTemplateJson = template is null ? null : JsonSerializer.Serialize(template);
        if (id is null) db.Workgroups.Add(group);

        var members = db.Employees.Where(employee => !employee.IsArchived && employee.WorkgroupId == group.Id);
        // Odświeżenie sesji zmienia menu wszystkich członków po zmianie widoczności.
        if (id.HasValue && visibilityChanged)
            await db.Accounts.Where(account => members.Any(employee => employee.Id == account.EmployeeId))
                .ExecuteUpdateAsync(update => update.SetProperty(account => account.SessionVersion, Guid.NewGuid()), ct);

        await audit.WriteAsync(id is null ? "WORKGROUP_CREATE" : "WORKGROUP_UPDATE", null,
            new { group.Id, group.Name, input.HiddenModules, input.SupportEnabled, accessTemplate = template }, ct);
        var memberCount = await members.CountAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(Dto(group, memberCount, template));
    }

    private Task<List<Guid>> ActiveTemplateTableIds(Guid[] tableIds, CancellationToken ct) =>
        tableIds.Length == 0 ? Task.FromResult(new List<Guid>()) :
            db.ManagedTables.Where(table => table.ArchivedAt == null && tableIds.Contains(table.Id))
                .Select(table => table.Id).ToListAsync(ct);

    private static object Dto(Workgroup group, int memberCount, WorkgroupAccessTemplate? accessTemplate) => new {
        group.Id, group.Name, group.Description, group.SupportEnabled, memberCount,
        hiddenModules = JsonSerializer.Deserialize<string[]>(group.HiddenModulesJson), accessTemplate
    };
}
