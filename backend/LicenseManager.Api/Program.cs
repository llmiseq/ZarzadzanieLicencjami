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
builder.Services.AddScoped<DynamicTableService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<EmployeeAccessService>();
builder.Services.AddSingleton<BackupArchiveService>();
builder.Services.AddHostedService<BackupJobService>();
builder.Services.AddHostedService<AuditRetentionService>();
builder.Services.Configure<PasswordHasherOptions>(options => options.IterationCount = 600_000);
builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<AccountSessions>();
builder.Services.AddScoped<ReportPdfRenderer>();
builder.Services.AddSingleton<AdministratorOtp>();
builder.Services.AddSingleton<OtpQr>();
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Zarządzanie Licencjami");
if (builder.Configuration["Authentication:KeyDirectory"] is { Length: > 0 } keyDirectory)
    dataProtection.PersistKeysToFileSystem(Directory.CreateDirectory(keyDirectory));
const string loopbackCookieScheme = "ZL.LocalDevelopment";
var allowLoopbackHttp = builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue("Authentication:AllowLocalHttp", true);
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        ConfigureSessionCookie(options);
        options.Cookie.Name = "__Host-ZL.Session";
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        if (allowLoopbackHttp)
            options.ForwardDefaultSelector = context => IsHttpLoopback(context.Request) ? loopbackCookieScheme : null;
    })
    .AddCookie(loopbackCookieScheme, options =>
    {
        ConfigureSessionCookie(options);
        options.Cookie.Name = "ZL.DevSession";
        options.Cookie.SecurePolicy = CookieSecurePolicy.None;
    });

static bool IsHttpLoopback(HttpRequest request)
{
    if (request.IsHttps) return false;
    var host = request.Host.Host.Trim('[', ']');
    return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || System.Net.IPAddress.TryParse(host, out var address) && System.Net.IPAddress.IsLoopback(address);
}

static void ConfigureSessionCookie(CookieAuthenticationOptions options)
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.Path = "/";
    options.ExpireTimeSpan = AccountSessions.MaximumLifetime;
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = async context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { code = "SESSION_ENDED", message = "Sesja nie jest już aktywna. Zaloguj się ponownie." });
    };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
    options.Events.OnValidatePrincipal = async context =>
    {
        var sessions = context.HttpContext.RequestServices.GetRequiredService<AccountSessions>();
        var session = await sessions.ValidateAsync(context.Principal, context.HttpContext.RequestAborted);
        if (session is null) context.RejectPrincipal();
        else context.HttpContext.Items[typeof(ValidatedSession)] = session;
    };
}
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
    options.AddPolicy("password-reset", context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
            new FixedWindowRateLimiterOptions { PermitLimit = 3, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
var app = builder.Build();
app.Use((HttpContext context, RequestDelegate next) => HandleApiResponseAsync(context, next));
// Require a same-origin application header on API requests that can change data.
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
app.Use(async (context, next) =>
{
    // Requests started by a recent browser interaction provide a backup to the heartbeat.
    if (context.Request.Path.StartsWithSegments("/api") && !context.Request.Path.StartsWithSegments("/api/auth")
        && context.Request.Headers["X-ZL-Interactive"] == "1"
        && context.Items[typeof(ValidatedSession)] is ValidatedSession session
        && DateTimeOffset.UtcNow - session.LastActiveAt >= TimeSpan.FromSeconds(10))
    {
        try
        {
            var sessions = context.RequestServices.GetRequiredService<AccountSessions>();
            await sessions.MarkActiveAsync(session, context.RequestAborted);
        }
        catch (Exception ex) when (!context.RequestAborted.IsCancellationRequested)
        {
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("SessionActivity")
                .LogWarning(ex, "Could not record interaction for API request {RequestId}.", context.TraceIdentifier);
        }
    }
    await next();
});
app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
// Both normal startup and offline account commands use the migrated schema.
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
        Console.WriteLine($"Login: {handoff.Login}\nHasło jednorazowe: {handoff.TemporaryPassword}\nWażne do UTC: {handoff.ExpiresAt:u}\nKody odzyskiwania (zapisz bezpiecznie):\n{string.Join(Environment.NewLine, handoff.RecoveryCodes)}");
        return;
    }
    await accounts.BootstrapAsync();
}
app.Run();

static async Task HandleApiResponseAsync(HttpContext context, RequestDelegate next)
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

    try
    {
        await next(context);
    }
    catch (UnauthorizedAccessException ex)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { message = ex.Message });
    }
    catch (ArgumentException ex)
    {
        Logger("ApiValidation").LogWarning(ex, "Rejected API request {RequestId} for {Method} {Endpoint}.",
            context.TraceIdentifier, context.Request.Method, EndpointName());
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { message = ex.Message, requestId = context.TraceIdentifier });
    }
    catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException or OverflowException)
    {
        Logger("ApiValidation").LogWarning(ex, "Invalid input in request {RequestId} for {Method} {Endpoint}.",
            context.TraceIdentifier, context.Request.Method, EndpointName());
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new
        {
            message = "Nieprawidłowy format danych. Sprawdź daty, liczby i wymagane pola.",
            requestId = context.TraceIdentifier
        });
    }
    catch (KeyNotFoundException ex)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsJsonAsync(new { message = ex.Message });
    }
    catch (Exception ex)
    {
        Logger("ApiUnhandledException").LogError(ex, "Unhandled API error for {Method} {Endpoint}.", context.Request.Method, EndpointName());
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new { message = "Wystąpił nieoczekiwany błąd. Szczegóły zapisano w logu serwera." });
    }

    ILogger Logger(string category) => context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(category);
    string EndpointName() => context.GetEndpoint()?.DisplayName ?? "unmatched endpoint";
}
