using Kododo.RunWay.Schedule;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Npgsql;

namespace Kododo.Showcase;

// With Demo:Reset the app starts on an empty database and stops at every full hour; the container's restart policy
// starts it again. Whatever a visitor changed, a password included, lasts an hour at most.
internal static class DemoReset
{
    public static async Task EmptyDatabaseAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DO $$ DECLARE s text;
            BEGIN
              FOR s IN SELECT nspname FROM pg_namespace
                WHERE nspname NOT LIKE 'pg\_%' AND nspname <> 'information_schema' AND nspname <> 'public'
              LOOP EXECUTE format('DROP SCHEMA %I CASCADE', s); END LOOP;
              DROP SCHEMA IF EXISTS public CASCADE;
              CREATE SCHEMA public;
            END $$;
            """;
        await command.ExecuteNonQueryAsync();
    }
}

internal sealed class HourlyRestart(IHostApplicationLifetime lifetime, ILogger<HourlyRestart> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var now = DateTimeOffset.UtcNow;
        var next = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddHours(1);
        await Task.Delay(next - now, stoppingToken);
        logger.LogInformation("Restarting the demo: its data goes back to the start");
        lifetime.StopApplication();
    }
}

internal sealed class DemoTraffic(
    IServiceScopeFactory scopes, IServer server, IConfiguration configuration, ILogger<DemoTraffic> logger) : BackgroundService
{
    private static readonly string[] Cultures = ["en", "pl", "de"];
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let the server and the runner start first.
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (Random.Shared.Next(3) == 0)
                    await ScheduleAsync(stoppingToken);
                else
                    await VisitAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "The demo traffic failed once");
            }
            await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(15, 45)), stoppingToken);
        }
    }

    private async Task VisitAsync(CancellationToken ct)
    {
        var address = server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
        if (address is null)
            return;
        var local = address.Replace("://+", "://localhost").Replace("://*", "://localhost").Replace("://[::]", "://localhost").Replace("://0.0.0.0", "://localhost");
        var culture = Cultures[Random.Shared.Next(Cultures.Length)];
        using var response = await _http.GetAsync($"{local.TrimEnd('/')}{configuration["PathBase"]}/?culture={culture}", ct);
    }

    private async Task ScheduleAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var runway = scope.ServiceProvider.GetRequiredService<IScheduler>();
        switch (Random.Shared.Next(4))
        {
            case 0:
                await runway.Job(new ReportJob()).ScheduleAsync(ct);
                break;
            case 1:
                await runway.Job(new CleanupJob()).ScheduleAsync(ct);
                break;
            default:
                await runway.Job(new SyncJob()).WithRetryDelaysInSeconds(10, 30).ScheduleAsync(ct);
                break;
        }
    }

    public override void Dispose()
    {
        _http.Dispose();
        base.Dispose();
    }
}

