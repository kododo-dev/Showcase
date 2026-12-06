using System.ComponentModel.DataAnnotations;
using Kododo.RunWay.Core.Handlers;
using Microsoft.Extensions.Options;

namespace Kododo.Showcase;

// Settings edited in ConfigWay. The RunWay jobs below read them on every run, so a saved change applies to the next run.

[Display(Name = "App", Description = "Shown on the home page.")]
public class AppOptions
{
    [Display(Name = "Name", Description = "The name in the title of the home page.")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Support Email", Description = "Shown at the bottom of the home page.")]
    [EmailAddress]
    public string SupportEmail { get; set; } = string.Empty;
}

[Display(Name = "Jobs", Description = "Read by the jobs each time they run.")]
public class JobOptions
{
    [Display(Name = "Send Reports", Description = "When off, the report job sends nothing.")]
    public bool SendReports { get; set; }

    [Display(Name = "Batch Size", Description = "How many records the cleanup job removes at once.")]
    [Range(10, 10_000)]
    public int BatchSize { get; set; }
}

internal class ReportJob
{
}

internal class ReportJobHandler(IOptionsMonitor<JobOptions> jobs, ILogger<ReportJobHandler> logger) : IJobHandler<ReportJob>
{
    public async Task HandleAsync(ReportJob data, CancellationToken stoppingToken)
    {
        if (!jobs.CurrentValue.SendReports)
        {
            logger.LogInformation("Report not sent: sending reports is off");
            return;
        }
        for (var part = 1; part <= 3; part++)
        {
            logger.LogInformation("Report: part {Part} of 3 ready", part);
            await Task.Delay(TimeSpan.FromMilliseconds(800), stoppingToken);
        }
        logger.LogInformation("Report sent");
    }
}

internal class CleanupJob
{
}

internal class CleanupJobHandler(IOptionsMonitor<JobOptions> jobs, ILogger<CleanupJobHandler> logger) : IJobHandler<CleanupJob>
{
    public async Task HandleAsync(CleanupJob data, CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
        logger.LogInformation("Cleanup removed {Count} old records in batches of {BatchSize}", Random.Shared.Next(0, 200), jobs.CurrentValue.BatchSize);
    }
}

internal class SyncJob
{
}

// Fails now and then, as an outside API does, so the scheduler retries it and the monitor shows the error.
internal class SyncJobHandler(ILogger<SyncJobHandler> logger) : IJobHandler<SyncJob>
{
    public async Task HandleAsync(SyncJob data, CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        if (Random.Shared.Next(3) == 0)
            throw new HttpRequestException("The sample API answered 503 Service Unavailable");
        logger.LogInformation("Sync done: {Count} records up to date", Random.Shared.Next(10, 50));
    }
}
