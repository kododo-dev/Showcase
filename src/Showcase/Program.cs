using Kododo.AuthWay;
using Kododo.AuthWay.Account;
using Kododo.AuthWay.PostgreSQL;
using Kododo.AuthWay.UI;
using Kododo.ConfigWay;
using Kododo.ConfigWay.FeatureManagement;
using Kododo.ConfigWay.PostgreSQL;
using Kododo.ConfigWay.UI;
using Kododo.CultureWay;
using Kododo.CultureWay.Core.Store;
using Kododo.CultureWay.PostgreSQL;
using Kododo.CultureWay.UI;
using Kododo.MonitorWay;
using Kododo.MonitorWay.UI;
using Kododo.Reiho.AspNetCore.API;
using Kododo.RunWay;
using Kododo.RunWay.Dashboard;
using Kododo.RunWay.PostgreSQL;
using Kododo.RunWay.Runner;
using Kododo.RunWay.Schedule;
using Kododo.Showcase;
using Kododo.Way.Shell;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Microsoft.FeatureManagement;
using Npgsql;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("ShowcaseDB")
    ?? throw new InvalidOperationException("Set ConnectionStrings:ShowcaseDB to a PostgreSQL database.");
string[] cultures = ["en", "pl", "de"];

// The public demo starts on an empty database every hour (see Demo.cs).
var reset = builder.Configuration.GetValue<bool>("Demo:Reset");
if (reset)
{
    await DemoReset.EmptyDatabaseAsync(connectionString);
    builder.Services.AddHostedService<HourlyRestart>();
}
if (builder.Configuration.GetValue<bool>("Demo:Traffic"))
    builder.Services.AddHostedService<DemoTraffic>();

builder.Services.AddWayShell(o =>
{
    o.Title = "Demo App";
    o.HomeUrl = "~/";
    o.LogoUrl = "~/logo.svg";
    o.AccentColor = HomePage.Accent;
    o.Notice = "A public demo: the data goes back to the start every hour. The guide is on the home page of the app.";
    // Which library makes which page; a real app leaves this out.
    foreach (var (way, library) in new[] { ("auth", "AuthWay"), ("config", "ConfigWay"), ("translations", "CultureWay"), ("scheduler", "RunWay"), ("monitor", "MonitorWay") })
        o.WayHints[way] = library;
    o.User = context => context.User.Identity is { IsAuthenticated: true, Name: { } name }
        ? new ShellUser(name) { AccountUrl = "~/account", SignOutUrl = "~/sign-out" }
        : null;
    o.Links.Add(new ShellLink("Demo App", "~/") { Icon = "home" });
    o.Links.Add(new ShellLink("GitHub", "https://github.com/kododo-dev/Showcase"));
});

// The app's own Identity; AuthWay adds the account pages and the Users section of the panel.
builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));
builder.Services
    .AddIdentityCore<AppUser>(o => o.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.AddAuthorizationBuilder().AddPolicy("Admin", p => p.RequireRole(DemoAccounts.AdminRole));
builder.AddAuthWay<AppUser, Guid>(x =>
{
    x.UsePostgreSql(connectionString);
    x.AddPermissions(typeof(AppPermissions));
    x.GrantAllPermissionsTo(DemoAccounts.AdminRole);
    // Off: the demo administrator's password is public, so anyone could read the addresses and browsers of visitors.
    x.Options.RecordClientDetails = false;
    x.AddAccountPages(o =>
    {
        o.Title = "Demo App";
        o.LogoUrl = "~/logo.svg";
        o.AccentColor = HomePage.Accent;
        // Off: the demo administrator's password is public, so anyone could read the email addresses of those who
        // signed up.
        o.AllowRegistration = false;
        o.DemoAccount = new(DemoAccounts.AdminEmail, DemoAccounts.Password);
    });
    // No page with the settings of signing in: with the public password anyone could turn registration back on.
    x.AddUiEditor(o => o.LoginSettings = false);
});
// The demo accounts cannot change how they sign in, on their own pages or in the panel (see Accounts.cs).
builder.Services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(o => o.Filters.Add<DemoAccountGuard>());
builder.Services.AddRequestFilter<DemoPanelGuard>();
// After AddAuthWay: hosted services start in order, and AuthWay creates its tables in one of them.
builder.Services.AddHostedService<AccountSeed>();

builder.AddConfigWay(x =>
{
    x.AddOptions<AppOptions>("App");
    x.AddOptions<JobOptions>("Jobs");
    x.AddUiEditor();
    x.AddFeatureFlags();
    x.UsePostgreSql(connectionString);
});
builder.Services.AddFeatureManagement();

builder.Services.AddLocalization();
builder.Services.AddCultureWay(x =>
{
    x.Options.SupportedCultures = cultures;
    x.Options.DefaultCulture = "en";
    x.AddEditor();
    x.UsePostgreSQL(connectionString);
});
builder.Services.AddRequestLocalization(o =>
{
    o.SetDefaultCulture("en").AddSupportedCultures(cultures).AddSupportedUICultures(cultures);
    o.RequestCultureProviders = [new QueryStringRequestCultureProvider(), new CookieRequestCultureProvider(), new AcceptLanguageHeaderRequestCultureProvider()];
});
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("jobs", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

// RunWay's DbContext gets a connection per scope; the scope disposes it.
builder.Services.AddScoped(_ => new NpgsqlConnection(connectionString));
builder.Services.AddRunWay(x =>
{
    x.AddDashboard()
        .UsePostgreSQL(p => p.GetRequiredService<NpgsqlConnection>())
        .AddRunner(r =>
        {
            r.AddHandlersFromAssembly(typeof(Program).Assembly);
            r.DeleteSucceededAfterTimeSpan = TimeSpan.FromMinutes(30);
        });
});

// MonitorWay is an OpenTelemetry exporter that keeps traces, logs and metrics in memory.
builder.AddMonitorWay(x => x.AddUi());
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("showcase"))
    .WithTracing(t => t
        .AddAspNetCoreInstrumentation(o => o.Filter = context => !PanelPaths.Contain(context.Request.Path, builder.Configuration["PathBase"]))
        .AddSource("Npgsql").SetSampler(new SkipBackgroundQueries()).AddMonitorWay())
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddRuntimeInstrumentation().AddMonitorWay())
    .WithLogging(l => l.AddMonitorWay());

var app = builder.Build();
app.Use((context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        // The account pages set frame-ancestors 'none' themselves; other pages may be framed by the app only.
        if (!headers.ContainsKey("Content-Security-Policy"))
            headers.ContentSecurityPolicy = "frame-ancestors 'self'";
        headers.XFrameOptions = headers.ContentSecurityPolicy.ToString().Contains("frame-ancestors 'none'") ? "DENY" : "SAMEORIGIN";
        if (!headers.ContainsKey("Referrer-Policy"))
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        // No Strict-Transport-Security: it covers the whole host, not only this path, so the proxy in front sets it.
        return Task.CompletedTask;
    });
    return next(context);
});
if (app.Configuration["PathBase"] is { Length: > 0 } pathBase)
{
    app.UsePathBase(pathBase);
    // Routing has to run after the path base is removed; otherwise POSTs under the prefix get 405.
    app.UseRouting();
}
app.UseRequestLocalization();
app.Use((context, next) =>
{
    if (PanelPaths.Contain(context.Request.Path, null) && context.Features.Get<IHttpMetricsTagsFeature>() is { } metrics)
        metrics.MetricsDisabled = true;
    return next(context);
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

await app.InitializeRunWayDatabaseAsync();
await app.InitializeCultureWayAsync();
await SeedTranslationsAsync(app);
await app.SetRecurrenceAsync("cleanup", "*/5 * * * *", new CleanupJob());
await app.SetRecurrenceAsync("sync", "*/15 * * * *", new SyncJob());

// HEAD too, for uptime checks.
app.MapMethods("/", [HttpMethods.Get, HttpMethods.Head], async (HttpContext context, IOptionsSnapshot<AppOptions> options, IStringLocalizer<HomePage> text, IFeatureManager features) =>
{
    var culture = context.Features.Get<IRequestCultureFeature>()?.RequestCulture.UICulture.Name ?? "en";
    var banner = await features.IsEnabledAsync("Banner");
    var user = context.User.Identity is { IsAuthenticated: true } identity ? identity.Name : null;
    if (context.Request.Query.ContainsKey("culture"))
        context.Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
            new CookieOptions { Path = context.Request.PathBase.HasValue ? context.Request.PathBase.Value : "/", MaxAge = TimeSpan.FromDays(365), IsEssential = true });
    return Results.Content(HomePage.Render($"{context.Request.PathBase}/", options.Value, text, culture, banner, user), "text/html");
});
app.MapGet("/logo.svg", () => Results.Text(HomePage.Logo, "image/svg+xml"));
// The shell posts here from the panel's menu without an antiforgery token; the SameSite=Lax cookie keeps other sites out.
app.MapPost("/sign-out", async (HttpContext context, SignInManager<AppUser> signIn) =>
{
    await signIn.SignOutAsync();
    return Results.LocalRedirect("~/");
}).DisableAntiforgery();
app.MapPost("/jobs/report", async (IScheduler runway) =>
{
    await runway.Job(new ReportJob()).ScheduleAsync(CancellationToken.None);
    return Results.NoContent();
}).RequirePermission(AppPermissions.Reports.Send).RequireRateLimiting("jobs");
app.MapPost("/jobs/sync", async (IScheduler runway) =>
{
    await runway.Job(new SyncJob()).WithRetryDelaysInSeconds(10, 30).ScheduleAsync(CancellationToken.None);
    return Results.NoContent();
}).RequireAuthorization("Admin").RequireRateLimiting("jobs");

app.MapAuthWayAccount();

// Only administrators open the Ways; the panel hides a Way the user may not open.
app.UseAuthWay().RequireAuthorization("Admin");
app.UseConfigWay().RequireAuthorization("Admin");
app.UseCultureWay().RequireAuthorization("Admin");
app.UseRunWayDashboard().RequireAuthorization("Admin");
app.UseMonitorWay("/monitor").RequireAuthorization("Admin");
app.UseWayShell("/admin").RequireAuthorization();

app.Run();

static async Task SeedTranslationsAsync(WebApplication app)
{
    await using var scope = app.Services.CreateAsyncScope();
    var store = scope.ServiceProvider.GetRequiredService<IStore>();
    // Only the texts the database does not have yet, so texts edited in the panel stay as they are.
    var existing = (await store.GetAllAsync()).Select(t => (t.Key, t.Culture)).ToHashSet();
    var missing = Texts.Seed().Where(t => !existing.Contains((t.Key, t.Culture))).ToArray();
    if (missing.Length == 0) return;
    await store.SetAsync(missing);
    await app.InitializeCultureWayAsync();
}

// RunWay and ConfigWay poll the database in the background; a query with no request around it would be a trace of
// its own every second. Queries made while handling a request stay in that request's trace.
sealed class SkipBackgroundQueries : Sampler
{
    public override SamplingResult ShouldSample(in SamplingParameters parameters) =>
        parameters.ParentContext.TraceId == default && parameters.Kind == System.Diagnostics.ActivityKind.Client
            ? new SamplingResult(SamplingDecision.Drop)
            : new SamplingResult(SamplingDecision.RecordAndSample);
}

// The tracing filter sees the path before UsePathBase strips the prefix, so it passes the path base.
static class PanelPaths
{
    private static readonly string[] Prefixes = ["/admin", "/auth", "/config", "/translations", "/scheduler", "/monitor", "/_way-shell", "/account/assets"];

    public static bool Contain(PathString path, string? pathBase)
    {
        if (!string.IsNullOrEmpty(pathBase) && path.StartsWithSegments(pathBase, out var rest))
            path = rest;
        return Prefixes.Any(p => path.StartsWithSegments(p));
    }
}
