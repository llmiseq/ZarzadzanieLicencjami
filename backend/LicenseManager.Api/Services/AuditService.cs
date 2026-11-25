using System.Text.Json;
using LicenseManager.Api.Data;
using LicenseManager.Api.Models;

namespace LicenseManager.Api.Services;

/// <summary>Writes the server-side audit trail without copying display names into log identity.</summary>
public sealed class AuditService(AppDbContext db, IHttpContextAccessor context, ILogger<AuditService> logger)
{
    public async Task WriteAsync(string operation, string? table = null, object? details = null, CancellationToken ct = default, string? actorOverride = null)
    {
        // Store only a trusted employee identifier for directory lookup; never the display name.
        var employeeId = context.HttpContext?.User.FindFirst("employee_id")?.Value;
        var actor = actorOverride ?? (Guid.TryParse(employeeId, out var id) ? "employee:" + id : context.HttpContext?.User.FindFirst("sub")?.Value);
        if (string.IsNullOrWhiteSpace(actor) && context.HttpContext?.User.IsInRole("Admin") == true) actor = "role:Admin";
        var auditEvent = new AuditEvent { Actor = string.IsNullOrWhiteSpace(actor) ? null : actor, Operation = operation, TableName = table, Details = JsonSerializer.Serialize(details ?? new { }) };
        db.AuditEvents.Add(auditEvent);
        // Ten DbContext należy do bieżącego żądania. SaveChanges zapisze też zmiany wywołującego,
        // a przy otwartej transakcji wpis i operacja zostaną zatwierdzone razem.
        try { await db.SaveChangesAsync(ct); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not persist audit event {Operation} for table {Table}.", operation, table ?? "(none)");
            throw;
        }
        logger.LogInformation("Audit event {EventId}: {Operation} for table {Table} by {Actor}.", auditEvent.Id, operation, table ?? "(none)", auditEvent.Actor ?? "unknown");
    }
}
