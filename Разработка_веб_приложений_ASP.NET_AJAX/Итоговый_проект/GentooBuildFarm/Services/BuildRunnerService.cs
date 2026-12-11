using GentooBuildFarm.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace GentooBuildFarm.Services;

/// <summary>
/// Следит за heartbeat изолированных worker-агентов.
/// Не читает ebuild как программу и не запускает bash, source или emerge.
/// </summary>
public class BuildRunnerService(
    IServiceScopeFactory scopeFactory,
    IHubContext<BuildHub> hub,
    ILogger<BuildRunnerService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var agents = scope.ServiceProvider.GetRequiredService<WorkerAgentService>();
                var lost = await agents.SweepStaleAsync(stoppingToken);
                foreach (var task in lost)
                {
                    await hub.Clients.Group($"task-{task.Id}").SendAsync(
                        "BuildFinished", task.Id, false, task.ExitCode ?? 1, stoppingToken);
                    await hub.Clients.Group($"package-{task.PackageId}").SendAsync(
                        "BuildFinished", task.Id, false, task.ExitCode ?? 1, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Worker heartbeat sweep failed"); }

            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
    }
}
