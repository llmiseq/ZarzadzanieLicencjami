using LicenseManager.Api.Data;
using LicenseManager.Api.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using LicenseManager.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var resetAdministrator = args.Contains("--reset-admin-account", StringComparer.Ordinal);
var createAdministrator = args.Contains("--create-admin-account", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(argument => argument is not ("--reset-admin-account" or "--create-admin-account")).ToArray());
builder.Logging.SetMinimumLevel(LogLevel.Information);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1_048_576);
builder.Services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.MaxDepth = 16);
builder.Services.AddHttpContextAccessor();
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Default")).ConfigureWarnings(warnings => warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)));
builder.Services.AddScoped<DynamicTableService>(); builder.Services.AddScoped<AuditService>(); builder.Services.AddScoped<EmployeeAccessService>();
builder.Services.AddSingleton<BackupArchiveService>();
builder.Services.AddHostedService<BackupJobService>();
builder.Services.AddHostedService<AuditRetentionService>();
builder.Services.Configure<PasswordHasherOptions>(options => options.IterationCount = 600_000);
builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<AccountSessions>();
builder.Services.AddSingleton<AdministratorOtp>();
builder.Services.AddSingleton<OtpQr>();
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Zarządzanie Licencjami");
if (builder.Configuration["Authentication:KeyDirectory"] is { Length: > 0 } keyDirectory)
    dataProtection.PersistKeysToFileSystem(Directory.CreateDirectory(keyDirectory));
var secureCookies = !builder.Environment.IsDevelopment() || !builder.Configuration.GetValue<bool>("Authentication:AllowLocalHttp");
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = secureCookies ? "__Host-ZL.Session" : "ZL.DevSession";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = secureCookies ? CookieSecurePolicy.Always : CookieSecurePolicy.None;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.Path = "/";
    options.ExpireTimeSpan = AccountSessions.MaximumLifetime;
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
    options.Events.OnValidatePrincipal = async context =>
    {
        var sessions = context.HttpContext.RequestServices.GetRequiredService<AccountSessions>();
        var session = await sessions.ValidateAsync(context.Principal, context.HttpContext.RequestAborted);
        if (session is null) context.RejectPrincipal();
        else context.HttpContext.Items[typeof(ValidatedSession)] = session;
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
            new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("signin", context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
            new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
var app = builder.Build();
app.Use(async (context, next) => { context.Response.Headers["X-Content-Type-Options"] = "nosniff"; context.Response.Headers["X-Frame-Options"] = "DENY"; context.Response.Headers["Referrer-Policy"] = "no-referrer"; context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'"; context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()"; try { await next(); } catch (UnauthorizedAccessException ex) { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync(new { message = ex.Message }); } catch (ArgumentException ex) { context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ApiValidation").LogWarning(ex, "Rejected API request {RequestId} for {Method} {Endpoint}.", context.TraceIdentifier, context.Request.Method, context.GetEndpoint()?.DisplayName ?? "unmatched endpoint"); context.Response.StatusCode = 400; await context.Response.WriteAsJsonAsync(new { message = ex.Message, requestId = context.TraceIdentifier }); } catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException or OverflowException) { context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ApiValidation").LogWarning(ex, "Invalid input in request {RequestId} for {Method} {Endpoint}.", context.TraceIdentifier, context.Request.Method, context.GetEndpoint()?.DisplayName ?? "unmatched endpoint"); context.Response.StatusCode = 400; await context.Response.WriteAsJsonAsync(new { message = "Nieprawidłowy format danych. Sprawdź daty, liczby i wymagane pola.", requestId = context.TraceIdentifier }); } catch (KeyNotFoundException ex) { context.Response.StatusCode = 404; await context.Response.WriteAsJsonAsync(new { message = ex.Message }); } catch (Exception ex) { context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ApiUnhandledException").LogError(ex, "Unhandled API error for {Method} {Endpoint}.", context.Request.Method, context.GetEndpoint()?.DisplayName ?? "unmatched endpoint"); context.Response.StatusCode = 500; await context.Response.WriteAsJsonAsync(new { message = "Wystąpił nieoczekiwany błąd. Szczegóły zapisano w logu serwera." }); } });
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers.CacheControl = "no-store";
        var method = context.Request.Method;
        if (method is not ("GET" or "HEAD" or "OPTIONS")
            && context.Request.Headers["X-ZL-Request"] != "1")
        {
            context.Response.StatusCode = 403;
            return;
        }
    }
    await next();
});
app.UseRateLimiter();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    await next();
    if (context.Response.StatusCode == StatusCodes.Status403Forbidden && context.Request.Path.StartsWithSegments("/api"))
    {
        try
        {
            var audit = context.RequestServices.GetRequiredService<AuditService>();
            await audit.WriteAsync("ACCESS_DENIED", null, new { method = context.Request.Method, endpoint = context.GetEndpoint()?.DisplayName ?? "API" });
        }
        catch (Exception ex) { context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("AccessAudit").LogWarning(ex, "Could not record a denied API request."); }
    }
});
app.UseAuthorization();
app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
    if (createAdministrator || resetAdministrator)
    {
        var handoff = await accounts.IssueAdministratorOfflineAsync(resetExisting: resetAdministrator && !createAdministrator);
        if (handoff is null)
        {
            Console.Error.WriteLine("Konto administratora już istnieje. Dotychczasowe dane pozostają ważne.");
            Environment.ExitCode = 1;
            return;
        }
        Console.WriteLine($"Login: {handoff.Login}\nHasło jednorazowe: {handoff.TemporaryPassword}\nWażne do UTC: {handoff.ExpiresAt:u}");
        return;
    }
    await accounts.BootstrapAsync();
}
app.Run();
