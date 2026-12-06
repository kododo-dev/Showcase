using System.Security.Claims;
using System.Text.Encodings.Web;
using Kododo.AuthWay;
using Kododo.AuthWay.Account;
using Kododo.AuthWay.Account.Pages;
using Kododo.Reiho.AspNetCore.API;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Localization;

namespace Kododo.Showcase;

public class AppUser : IdentityUser<Guid>
{
    public string? FirstName { get; set; }

    public string? LastName { get; set; }
}

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("demo");
    }
}

// Granted to roles in the panel, under Users, Roles and permissions.
public static class AppPermissions
{
    [PermissionGroup("Reports")]
    public static class Reports
    {
        [Permission("Send reports", Description = "Start the report job from the home page.")]
        public const string Send = "reports.send";
    }
}

internal sealed class AccountSeed(IServiceProvider services) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => DemoAccounts.SeedAsync(services);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public static class DemoAccounts
{
    public const string AdminRole = "Admin";
    public const string AdminEmail = "admin@demo.example";
    public const string UserEmail = "user@demo.example";
    public const string Password = "Demo-Passw0rd-2026";

    /// <summary>One of the seeded accounts, whose password everyone can read on the sign-in page.</summary>
    public static bool IsShared(ClaimsPrincipal user) =>
        user.Identity is { IsAuthenticated: true, Name: { } name }
        && (string.Equals(name, AdminEmail, StringComparison.OrdinalIgnoreCase) || string.Equals(name, UserEmail, StringComparison.OrdinalIgnoreCase));

    public static async Task SeedAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // No migrations of its own: the tables are created once. EnsureCreated would skip them, as the Ways' tables
        // are already in the database.
        var creator = context.GetService<IRelationalDatabaseCreator>();
        var exists = await context.Database.SqlQueryRaw<bool>(
            "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = 'demo' AND table_name = 'AspNetUsers') AS \"Value\"").SingleAsync();
        if (!exists)
            await creator.CreateTablesAsync();

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        if (await users.Users.AnyAsync())
        {
            foreach (var email in new[] { AdminEmail, UserEmail })
                if (await users.FindByEmailAsync(email) is { LockoutEnabled: true } existing)
                    Check(await users.SetLockoutEnabledAsync(existing, false));
            return;
        }

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in new[] { AdminRole, "User" })
            if (!await roles.RoleExistsAsync(role))
                Check(await roles.CreateAsync(new IdentityRole<Guid>(role)));

        await AddAsync(users, AdminEmail, "Ada", "Admin", AdminRole);
        await AddAsync(users, UserEmail, "Sam", "User", "User");
    }

    private static async Task AddAsync(UserManager<AppUser> users, string email, string first, string last, string role)
    {
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, FirstName = first, LastName = last };
        Check(await users.CreateAsync(user, Password));
        Check(await users.AddToRoleAsync(user, role));
        Check(await users.SetLockoutEnabledAsync(user, false));
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}

// Everyone signs in with the demo accounts, so their own pages only show what they could change: a visitor who changed
// the password, the email, two-step sign-in, passkeys or sessions would keep the others out until the next reset.
// Downloading the personal data stays, as it changes nothing.
internal sealed class DemoAccountGuard(IStringLocalizer<HomePage> text, AccountOptions account) : IAsyncPageFilter
{
    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (context.HandlerInstance is ManagePage
            && !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method)
            && !(context.HandlerInstance is PersonalDataModel && context.HandlerMethod?.Name is null)
            && DemoAccounts.IsShared(http.User))
        {
            context.Result = new ContentResult
            {
                StatusCode = StatusCodes.Status403Forbidden,
                ContentType = "text/html; charset=utf-8",
                Content = Render(http),
            };
            return;
        }
        await next();
    }

    // In the look of the account pages, with their style sheet.
    private string Render(HttpContext http)
    {
        var html = HtmlEncoder.Default;
        var root = http.Request.PathBase.Value ?? "";
        var title = html.Encode(text["DemoLockedTitle"]);
        var app = html.Encode(account.Title ?? "Demo App");
        var logo = account.LogoUrl is { } url ? $"""<img src="{html.Encode(url.StartsWith("~/") ? root + url[1..] : url)}" alt="">""" : "";
        var lang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return $"""
            <!doctype html>
            <html lang="{lang}">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <meta name="robots" content="noindex">
                <title>{title} | {app}</title>
                <link rel="stylesheet" href="{html.Encode(root + account.Path)}/assets/account.css">
            </head>
            <body class="narrow">
            <header><a class="brand" href="{html.Encode(root)}/">{logo}{app}</a></header>
            <main>
                <section class="card">
                    <h1>{title}</h1>
                    <p>{html.Encode(text["DemoLocked"])}</p>
                    <a class="button" href="{html.Encode(root + http.Request.Path)}">{html.Encode(text["DemoLockedBack"])}</a>
                </section>
            </main>
            </body>
            </html>
            """;
    }
}

// The demo administrator's password is public, so the panel's API (AuthWay's requests, run by Reiho) may not change
// the demo accounts, the seeded roles or the settings of signing in: a visitor could lock the others out until the next
// reset, or let anyone register. Reading stays, and accounts and roles added in the demo may be changed as usual.
internal sealed class DemoPanelGuard(UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles, IStringLocalizer<HomePage> text)
    : IRequestFilter
{
    private const string PanelRequests = "Kododo.AuthWay.UI.API";

    private static readonly HashSet<string> Always = ["SaveLoginSettings"];

    // Requests that change the user named by the property.
    private static readonly Dictionary<string, string> UserProperty = new()
    {
        ["CreatePasswordLink"] = "Id",
        ["SendPasswordLink"] = "Id",
        ["SendConfirmation"] = "Id",
        ["UpdateUser"] = "Id",
        ["DeleteUser"] = "Id",
        ["LockUser"] = "Id",
        ["UnlockUser"] = "Id",
        ["ResetTwoFactor"] = "Id",
        ["SignOutEverywhere"] = "Id",
        ["SetUserRoles"] = "Id",
        ["RevokeSession"] = "UserId",
        ["SetGroupMember"] = "UserId",
        ["SetGroupAdmin"] = "UserId",
        ["RemoveMyGroupMember"] = "UserId",
        ["MoveMyGroupMember"] = "UserId",
        ["RevokeAppUser"] = "UserId",
    };

    // Requests that name a user by user name or email.
    private static readonly Dictionary<string, string[]> NameProperties = new()
    {
        ["AddMyGroupMember"] = ["Name"],
        // Another account with the name or email of a demo account would get in the way of signing in with it.
        ["CreateUser"] = ["UserName", "Email"],
        ["UpdateUser"] = ["UserName", "Email"],
    };

    // Requests that change a seeded role, by the property that names it; the demo accounts have these roles, and the
    // guide shows what the User role cannot do.
    private static readonly Dictionary<string, string> RoleRequests = new()
    {
        ["RenameRole"] = "Id",
        ["DeleteRole"] = "Id",
        ["SetRolePermission"] = "RoleId",
    };

    private static readonly string[] SeededRoles = [DemoAccounts.AdminRole, "User"];

    public async ValueTask<object?> InvokeAsync(RequestFilterContext context, RequestFilterDelegate next)
    {
        var request = context.Request;
        if (request.GetType().Namespace?.StartsWith(PanelRequests, StringComparison.Ordinal) == true && await IsLockedAsync(request))
            throw RequestException.Forbidden(text["DemoPanelLocked"]);
        return await next(context);
    }

    private async Task<bool> IsLockedAsync(object request)
    {
        var name = request.GetType().Name;
        if (Always.Contains(name))
            return true;
        if (UserProperty.TryGetValue(name, out var property) && await IsDemoUserAsync(Read(request, property)))
            return true;
        if (NameProperties.TryGetValue(name, out var properties))
            foreach (var p in properties)
                if (await IsDemoNameAsync(Read(request, p)))
                    return true;
        return RoleRequests.TryGetValue(name, out var roleProperty)
            && Read(request, roleProperty) is { } roleId
            && await roles.FindByIdAsync(roleId) is { Name: { } role }
            && SeededRoles.Contains(role, StringComparer.OrdinalIgnoreCase);
    }

    private static string? Read(object request, string property) => request.GetType().GetProperty(property)?.GetValue(request) as string;

    private async Task<bool> IsDemoUserAsync(string? id) =>
        Guid.TryParse(id, out _) && await users.FindByIdAsync(id!) is { } user && (IsDemoEmail(user.Email) || IsDemoEmail(user.UserName));

    private async Task<bool> IsDemoNameAsync(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && (IsDemoEmail(name.Trim()) || await users.FindByNameAsync(name.Trim()) is { } user && IsDemoEmail(user.Email));

    private static bool IsDemoEmail(string? value) =>
        string.Equals(value, DemoAccounts.AdminEmail, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, DemoAccounts.UserEmail, StringComparison.OrdinalIgnoreCase);
}
