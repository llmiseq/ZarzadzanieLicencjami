using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Controllers;

public sealed record TimeZoneChoice(string LocationName, string TimeZoneId);
public sealed record GeneralSettingsUpdate(string LocationName, string TimeZoneId, int? ReportRetentionDays, int? AuditRetentionDays, int DataBufferDays = 3, int ModificationBufferDays = 3);

// Zapisuje ustawienia wspólne dla instalacji, w tym strefę czasową i retencję.
[ApiController, Authorize, Route("api/settings/general")]
public sealed class GeneralSettingsController(AppDbContext db, AuditService audit) : ControllerBase
{
    public static readonly TimeZoneChoice[] Choices =
    [
        new("Warszawa", "Europe/Warsaw"),
        new("Londyn", "Europe/London"),
        new("Nowy Jork", "America/New_York"),
        new("Los Angeles", "America/Los_Angeles"),
        new("Tokio", "Asia/Tokyo"),
        new("UTC", "UTC")
    ];

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var setting = await db.ApplicationSettings.AsNoTracking().SingleOrDefaultAsync(value => value.Id == 1, ct);
        return Ok(new
        {
            locationName = setting?.LocationName ?? "Warszawa",
            timeZoneId = setting?.TimeZoneId ?? "Europe/Warsaw",
            reportRetentionDays = setting is null ? 365 : setting.ReportRetentionDays,
            auditRetentionDays = setting is null ? 180 : setting.AuditRetentionDays,
            dataBufferDays = setting?.DataBufferDays ?? 3,
            modificationBufferDays = setting?.ModificationBufferDays ?? 3,
            choices = Choices
        });
    }

    [HttpPut]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Save(GeneralSettingsUpdate input, CancellationToken ct)
    {
        var choice = Choices.SingleOrDefault(value => value.TimeZoneId == input.TimeZoneId);
        if (choice is null || string.IsNullOrWhiteSpace(input.LocationName) || input.LocationName.Trim().Length > 100)
            return BadRequest(new { message = "Wpisz miejscowość (maksymalnie 100 znaków) i wybierz strefę czasową." });
        if (input.ReportRetentionDays is < 1 or > 36500 || input.AuditRetentionDays is < 1 or > 36500)
            return BadRequest(new { message = "Retencja musi wynosić od 1 do 36 500 dni albo być ustawiona na zawsze." });
        if (input.DataBufferDays is < 1 or > 30 || input.ModificationBufferDays is < 1 or > 365)
            return BadRequest(new { message = "Bufor odzyskiwania musi wynosić 1–30 dni, a bufor historii modyfikacji 1–365 dni." });
        var setting = await db.ApplicationSettings.SingleOrDefaultAsync(value => value.Id == 1, ct);
        if (setting is null)
        {
            setting = new ApplicationSetting { Id = 1 };
            db.ApplicationSettings.Add(setting);
        }
        setting.LocationName = input.LocationName.Trim();
        setting.TimeZoneId = choice.TimeZoneId;
        setting.ReportRetentionDays = input.ReportRetentionDays;
        setting.AuditRetentionDays = input.AuditRetentionDays;
        setting.DataBufferDays = input.DataBufferDays;
        setting.ModificationBufferDays = input.ModificationBufferDays;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("GENERAL_SETTINGS_UPDATE", null, new { setting.LocationName, setting.TimeZoneId, input.ReportRetentionDays, input.AuditRetentionDays, input.DataBufferDays, input.ModificationBufferDays }, ct);
        return NoContent();
    }
}
