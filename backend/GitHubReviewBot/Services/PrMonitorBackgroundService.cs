using GitHubReviewBot.Data;
using GitHubReviewBot.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GitHubReviewBot.Services;

public sealed class PrMonitorBackgroundService(
    IServiceScopeFactory scopeFactory,
    SyncCoordinator coordinator,
    IOptions<BotEnvOptions> envOptions,
    ILogger<PrMonitorBackgroundService> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("GitHub PR Review Monitor background service started.");

        // Short startup delay so HTTP endpoints come up cleanly first.
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var pollSeconds = await RunSyncPassAsync(stoppingToken);

            using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            var timerTask = Task.Delay(TimeSpan.FromSeconds(pollSeconds), delayCts.Token);
            var triggerTask = coordinator.WaitForTriggerAsync(delayCts.Token).AsTask();

            try
            {
                await Task.WhenAny(timerTask, triggerTask);
                await delayCts.CancelAsync();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                // One of timer/trigger finished and cancelled the other; proceed to next cycle.
            }
        }

        logger.LogInformation("GitHub PR Review Monitor background service stopped.");
    }

    private async Task<int> RunSyncPassAsync(CancellationToken stoppingToken)
    {
        int pollSeconds = Math.Clamp(envOptions.Value.DefaultPollIntervalSeconds, 15, 3600);

        coordinator.MarkStarted();
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1, stoppingToken);
            if (settings is not null)
            {
                pollSeconds = Math.Clamp(settings.PollIntervalSeconds, 15, 3600);
            }

            var syncService = scope.ServiceProvider.GetRequiredService<PrSyncService>();
            var summary = await syncService.SyncAllRepositoriesAsync(stoppingToken);
            coordinator.MarkCompleted(summary);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled error in PR monitor polling cycle.");
            coordinator.MarkFailed(ex.Message);
        }

        return pollSeconds;
    }
}
