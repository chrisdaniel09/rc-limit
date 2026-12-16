using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RCLimit.Modules.Ems.Application.Abstractions;

namespace RCLimit.Modules.Ems.Infrastructure.Workers;

/// <summary>
/// Self-contained background worker that auto-closes overdue open time entries at their
/// pre-computed tenant day-end instant (auto_close_at). Makes zero cross-module calls.
/// </summary>
public sealed class TimeEntryAutoCloseWorker(
    IServiceScopeFactory scopes,
    ILogger<TimeEntryAutoCloseWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<IEmsDbContext>();
                var closed = await db.AutoCloseAllOverdueAsync(DateTime.UtcNow, stoppingToken);
                if (closed > 0)
                    logger.LogInformation("ems.time_entries.auto_closed count={Count}", closed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "EMS time-entry auto-close pass failed.");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }
}
