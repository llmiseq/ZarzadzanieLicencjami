using System.Security.Claims;
using System.Text.Json;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Controllers;

public sealed record SupportTicketInput(string Subject, string Message, string? Topic = null);
public sealed record SupportMessageInput(string Message);
public sealed record SupportTicketStateInput(string Status, bool IsFlagged, string? Reason = null);
public sealed record SupportTopicInput(string Name, bool Enabled = true);
public sealed record SupportModuleSettingsInput(bool Enabled, int? MaxAccounts = null, List<SupportTopicInput>? Topics = null, int ArchiveRetentionDays = 180, bool? PasswordResetRequestsEnabled = null, bool? EmployeeArchiveEnabled = null, string[]? HiddenModules = null);
public sealed record PasswordResetNoticeSettingsInput(string Color);

// Udostępnia zgłoszenia ich właścicielom oraz narzędzia obsługi i ustawienia administratorowi.
[ApiController, Authorize, Route("api/support")]
public sealed class SupportController(AppDbContext db, AuditService audit) : ControllerBase
{
    private Guid CurrentAccountId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static readonly HashSet<string> WorkspaceModules =
        ["dashboard", "browse", "notifications", "reports", "account", "buffer", "archive", "tutorial"];

    private bool IsAdmin => User.IsInRole("Admin");

    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken ct)
    {
        var settings = await GetSettings(ct);
        var group = await CurrentWorkgroup(ct);
        var hiddenModules = JsonSerializer.Deserialize<string[]>(settings.HiddenWorkspaceModulesJson) ?? [];
        var groupHidden = group is null ? [] : JsonSerializer.Deserialize<string[]>(group.HiddenModulesJson) ?? [];
        return Ok(new {
            enabled = settings.SupportEnabled && (group?.SupportEnabled ?? true),
            hiddenModules = hiddenModules.Union(groupHidden, StringComparer.Ordinal),
            settings.PasswordResetRequestsEnabled, settings.EmployeeArchiveEnabled, workgroup = group?.Name,
            topics = TopicsFor(settings, group).Where(topic => topic.Enabled)
        });
    }

    [HttpGet("settings"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Settings(CancellationToken ct) =>
        await SettingsResult(ct);

    [HttpGet("unread-count"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> UnreadCount(CancellationToken ct)
    {
        var count = await db.SupportTickets.AsNoTracking().CountAsync(ticket => ticket.Status == "open", ct);
        return Ok(new { count });
    }

    [HttpPut("settings"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveSettings(SupportModuleSettingsInput input, CancellationToken ct)
    {
        var settings = await GetSettings(ct);
        if (input.MaxAccounts is < 1 or > 100000) return BadRequest(new { message = "Limit kont musi wynosić od 1 do 100 000 albo pozostać pusty." });
        if (input.ArchiveRetentionDays is < 1 or > 3650) return BadRequest(new { message = "Retencja archiwum rozmów musi wynosić od 1 do 3650 dni." });
        if (input.Topics is null || input.Topics.Count > 30 || input.Topics.Any(topic => string.IsNullOrWhiteSpace(topic.Name) || topic.Name.Trim().Length > 80))
            return BadRequest(new { message = "Dodaj maksymalnie 30 tematów, każdy o długości do 80 znaków." });
        if (input.HiddenModules is { } hiddenModules)
        {
            if (hiddenModules.Any(module => !WorkspaceModules.Contains(module)))
                return BadRequest(new { message = "Wybierz moduły z listy." });
            settings.HiddenWorkspaceModulesJson = JsonSerializer.Serialize(hiddenModules.Distinct());
        }
        settings.SupportEnabled = input.Enabled;
        settings.PasswordResetRequestsEnabled = input.PasswordResetRequestsEnabled ?? settings.PasswordResetRequestsEnabled;
        settings.EmployeeArchiveEnabled = input.EmployeeArchiveEnabled ?? settings.EmployeeArchiveEnabled;
        settings.SupportMaxAccounts = input.MaxAccounts;
        settings.SupportArchiveRetentionDays = input.ArchiveRetentionDays;
        settings.SupportTopicsJson = System.Text.Json.JsonSerializer.Serialize(input.Topics
            .Select(topic => new SupportTopicInput(topic.Name.Trim(), topic.Enabled))
            .DistinctBy(topic => topic.Name, StringComparer.OrdinalIgnoreCase));
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("SUPPORT_MODULE_SETTING_CHANGE", null, new { enabled = input.Enabled, input.MaxAccounts, input.ArchiveRetentionDays, settings.PasswordResetRequestsEnabled, settings.EmployeeArchiveEnabled, input.HiddenModules, topicCount = input.Topics.Count }, ct);
        return NoContent();
    }

    [HttpGet("tickets")]
    public async Task<IActionResult> Tickets([FromQuery] string status = "all", [FromQuery] string sort = "updated", [FromQuery] string topic = "all", [FromQuery] Guid? groupId = null, CancellationToken ct = default)
    {
        if (!await SupportIsEnabled(ct)) return NotFound();
        var query = db.SupportTickets.AsNoTracking();
        if (!IsAdmin) query = query.Where(ticket => ticket.CreatedByAccountId == CurrentAccountId);
        else if (groupId.HasValue) query = query.Where(ticket => ticket.WorkgroupId == groupId);
        if (status is "open" or "in_progress" or "closed" or "rejected") query = query.Where(ticket => ticket.Status == status);
        else query = query.Where(ticket => status == "archived" ? ticket.Status == "archived" : ticket.Status != "archived");
        if (topic != "all") query = query.Where(ticket => ticket.Topic == topic);
        query = sort == "created" ? query.OrderByDescending(ticket => ticket.CreatedAt) : query.OrderByDescending(ticket => ticket.UpdatedAt);

        var tickets = await query.Take(500).ToListAsync(ct);
        if (tickets.Count == 0) return Ok(Array.Empty<object>());
        var accountIds = tickets.Select(ticket => ticket.CreatedByAccountId).Distinct().ToArray();
        var accounts = await db.Accounts.AsNoTracking().Where(account => accountIds.Contains(account.Id))
            .Select(account => new { account.Id, account.EmployeeId, account.Login })
            .ToDictionaryAsync(account => account.Id, ct);
        var employeeIds = accounts.Values.Where(account => account.EmployeeId.HasValue).Select(account => account.EmployeeId!.Value).Distinct().ToArray();
        var employees = await db.Employees.AsNoTracking().Where(employee => employeeIds.Contains(employee.Id))
            .Select(employee => new { employee.Id, employee.FirstName, employee.LastName }).ToDictionaryAsync(employee => employee.Id, ct);

        var ids = tickets.Select(ticket => ticket.Id).ToArray();
        var latestMessages = await db.SupportMessages.AsNoTracking().Where(message => ids.Contains(message.TicketId))
            .GroupBy(message => message.TicketId).Select(group => new { TicketId = group.Key, Latest = group.Max(message => message.CreatedAt) })
            .ToDictionaryAsync(item => item.TicketId, item => item.Latest, ct);

        var groupIds = tickets.Where(ticket => ticket.WorkgroupId.HasValue).Select(ticket => ticket.WorkgroupId!.Value).Distinct().ToArray();
        var groupNames = await db.Workgroups.AsNoTracking().Where(group => groupIds.Contains(group.Id))
            .ToDictionaryAsync(group => group.Id, group => group.Name, ct);

        return Ok(tickets.Select(ticket =>
        {
            accounts.TryGetValue(ticket.CreatedByAccountId, out var account);
            employees.TryGetValue(account?.EmployeeId ?? Guid.Empty, out var employee);
            return new { ticket.Id, ticket.Subject, ticket.Status, ticket.IsFlagged, ticket.StateReason, ticket.CreatedAt, ticket.UpdatedAt,
                ticket.CreatedByAccountId, createdBy = employee is null ? account?.Login ?? "Usunięte konto" : $"{employee.FirstName} {employee.LastName}".Trim(),
                lastMessageAt = latestMessages.GetValueOrDefault(ticket.Id, ticket.CreatedAt), ticket.Topic,
                workgroup = ticket.WorkgroupId is { } workgroupId ? groupNames.GetValueOrDefault(workgroupId) : null };
        }));
    }

    [HttpPost("tickets")]
    public async Task<IActionResult> CreateTicket(SupportTicketInput input, CancellationToken ct)
    {
        if (!await SupportIsEnabled(ct)) return NotFound();
        var subject = input.Subject?.Trim();
        var body = input.Message?.Trim();
        if (subject is null or { Length: < 3 or > 160 } || string.IsNullOrWhiteSpace(body) || body.Length > 10000)
            return BadRequest(new { message = "Podaj temat (3–160 znaków) i treść (do 10 000 znaków)." });

        var settings = await GetSettings(ct);
        var group = await CurrentWorkgroup(ct);
        var topics = TopicsFor(settings, group);
        var topic = input.Topic?.Trim();
        if (topic is null || !topics.Any(item => item.Enabled && item.Name == topic)) return BadRequest(new { message = "Wybierz jeden z aktywnych tematów." });
        var now = DateTimeOffset.UtcNow;
        var ticket = new SupportTicket { CreatedByAccountId = CurrentAccountId, WorkgroupId = group?.Id, Subject = subject, Topic = topic, CreatedAt = now, UpdatedAt = now };
        db.SupportTickets.Add(ticket);
        db.SupportMessages.Add(new SupportMessage { TicketId = ticket.Id, AuthorAccountId = CurrentAccountId, Body = body, CreatedAt = now });
        await audit.WriteAsync("SUPPORT_TICKET_CREATE", null, new { ticket.Id, ticket.Topic, subjectLength = subject.Length, messageLength = body.Length }, ct);
        return CreatedAtAction(nameof(GetTicket), new { id = ticket.Id }, new { ticket.Id });
    }

    [HttpGet("tickets/{id:guid}")]
    public async Task<IActionResult> GetTicket(Guid id, CancellationToken ct)
    {
        if (!await SupportIsEnabled(ct)) return NotFound();
        var ticket = await db.SupportTickets.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (ticket is null || !IsAdmin && ticket.CreatedByAccountId != CurrentAccountId) return NotFound();
        return Ok(new { ticket.Id, ticket.Subject, ticket.Topic, ticket.Status, ticket.IsFlagged, ticket.StateReason, ticket.CreatedAt, ticket.UpdatedAt,
            messages = await MessageDtos(ticket.Id, ct) });
    }

    [HttpPost("tickets/{id:guid}/messages")]
    public async Task<IActionResult> Reply(Guid id, SupportMessageInput input, CancellationToken ct)
    {
        if (!await SupportIsEnabled(ct)) return NotFound();
        var ticket = await db.SupportTickets.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (ticket is null || !IsAdmin && ticket.CreatedByAccountId != CurrentAccountId) return NotFound();
        var body = input.Message?.Trim();
        if (string.IsNullOrWhiteSpace(body) || body.Length > 10000)
            return BadRequest(new { message = "Wpisz wiadomość do 10 000 znaków." });
        if (ticket.Status is "closed" or "rejected" or "archived") return Conflict(new { message = "Ta rozmowa jest zamknięta lub zarchiwizowana. Administrator może ją ponownie otworzyć." });
        var now = DateTimeOffset.UtcNow;
        db.SupportMessages.Add(new SupportMessage { TicketId = id, AuthorAccountId = CurrentAccountId, Body = body, CreatedAt = now });
        ticket.UpdatedAt = now;
        if (IsAdmin) ticket.Status = "in_progress";
        else ticket.Status = "open";
        await audit.WriteAsync("SUPPORT_MESSAGE_REPLY", null, new { ticket.Id, messageLength = body.Length, fromAdmin = IsAdmin }, ct);
        return NoContent();
    }

    [HttpPatch("tickets/{id:guid}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetTicketState(Guid id, SupportTicketStateInput input, CancellationToken ct)
    {
        if (!await SupportIsEnabled(ct)) return NotFound();
        if (input.Status is not ("open" or "in_progress" or "closed" or "rejected" or "archived")) return BadRequest(new { message = "Wybierz poprawny status rozmowy." });
        var ticket = await db.SupportTickets.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (ticket is null) return NotFound();
        var reason = input.Reason?.Trim();
        if (input.Status != ticket.Status && (string.IsNullOrWhiteSpace(reason) || reason.Length > 500))
            return BadRequest(new { message = "Podaj powód zmiany statusu (do 500 znaków)." });
        // Zmiana flagi zachowuje powód decyzji i pierwotną datę archiwizacji.
        var previousStatus = ticket.Status;
        ticket.Status = input.Status;
        ticket.IsFlagged = input.IsFlagged;
        ticket.ArchivedAt = input.Status == "archived"
            ? previousStatus == "archived" ? ticket.ArchivedAt ?? DateTimeOffset.UtcNow : DateTimeOffset.UtcNow
            : null;
        if (input.Status != previousStatus) ticket.StateReason = reason;
        ticket.UpdatedAt = DateTimeOffset.UtcNow;
        await audit.WriteAsync("SUPPORT_TICKET_STATE", null, new { ticket.Id, ticket.Status, ticket.IsFlagged, ticket.StateReason }, ct);
        return NoContent();
    }

    private async Task<List<object>> MessageDtos(Guid ticketId, CancellationToken ct)
    {
        var messages = await db.SupportMessages.AsNoTracking().Where(message => message.TicketId == ticketId)
            .OrderBy(message => message.CreatedAt).ToListAsync(ct);
        var accountIds = messages.Select(message => message.AuthorAccountId).Distinct().ToArray();
        var accounts = await db.Accounts.AsNoTracking().Where(account => accountIds.Contains(account.Id))
            .Select(account => new { account.Id, account.EmployeeId, account.Login }).ToDictionaryAsync(account => account.Id, ct);
        var employeeIds = accounts.Values.Where(account => account.EmployeeId.HasValue).Select(account => account.EmployeeId!.Value).Distinct().ToArray();
        var employees = await db.Employees.AsNoTracking().Where(employee => employeeIds.Contains(employee.Id))
            .Select(employee => new { employee.Id, employee.FirstName, employee.LastName }).ToDictionaryAsync(employee => employee.Id, ct);
        return messages.Select(message =>
        {
            accounts.TryGetValue(message.AuthorAccountId, out var account);
            employees.TryGetValue(account?.EmployeeId ?? Guid.Empty, out var employee);
            return (object)new { message.Id, message.Body, message.CreatedAt, message.AuthorAccountId,
                author = employee is null ? account?.EmployeeId is null ? "Administrator" : account?.Login ?? "Użytkownik" : $"{employee.FirstName} {employee.LastName}".Trim(),
                isAdmin = account?.EmployeeId is null };
        }).ToList();
    }

    private async Task<IActionResult> SettingsResult(CancellationToken ct)
    {
        var settings = await GetSettings(ct);
        return Ok(new { enabled = settings.SupportEnabled, hiddenModules = JsonSerializer.Deserialize<string[]>(settings.HiddenWorkspaceModulesJson), settings.PasswordResetRequestsEnabled, settings.EmployeeArchiveEnabled, maxAccounts = settings.SupportMaxAccounts, archiveRetentionDays = settings.SupportArchiveRetentionDays, topics = ReadTopics(settings.SupportTopicsJson) });
    }

    private async Task<bool> SupportIsEnabled(CancellationToken ct)
    {
        var enabled = await db.ApplicationSettings.AsNoTracking().Where(settings => settings.Id == 1)
            .Select(settings => (bool?)settings.SupportEnabled).SingleOrDefaultAsync(ct);
        return (enabled ?? true) && ((await CurrentWorkgroup(ct))?.SupportEnabled ?? true);
    }

    private Task<Workgroup?> CurrentWorkgroup(CancellationToken ct)
    {
        if (IsAdmin || !Guid.TryParse(User.FindFirstValue("employee_id"), out var employeeId))
            return Task.FromResult<Workgroup?>(null);
        return db.Workgroups.AsNoTracking().SingleOrDefaultAsync(group => db.Employees.Any(employee =>
            employee.Id == employeeId && employee.WorkgroupId == group.Id), ct);
    }

    // Null inherits global topics. An empty group list intentionally prevents new conversations.
    private static List<SupportTopicInput> TopicsFor(ApplicationSetting settings, Workgroup? group) =>
        group?.SupportTopicsJson is { } json
            ? JsonSerializer.Deserialize<List<SupportTopicInput>>(json) ?? []
            : ReadTopics(settings.SupportTopicsJson);

    private static List<SupportTopicInput> ReadTopics(string json)
    {
        try
        {
            var topics = System.Text.Json.JsonSerializer.Deserialize<List<SupportTopicInput>>(json);
            return topics is { Count: > 0 } ? topics : [new("Problem"), new("Pytanie"), new("Dostęp do konta")];
        }
        catch (System.Text.Json.JsonException) { return [new("Problem"), new("Pytanie"), new("Dostęp do konta")]; }
    }

    private async Task<ApplicationSetting> GetSettings(CancellationToken ct)
    {
        var settings = await db.ApplicationSettings.SingleOrDefaultAsync(item => item.Id == 1, ct);
        if (settings is not null) return settings;
        settings = new ApplicationSetting();
        db.ApplicationSettings.Add(settings);
        return settings;
    }
}
