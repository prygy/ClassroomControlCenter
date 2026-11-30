using ClassroomAgent.Modules;

namespace ClassroomAgent;

public sealed class Worker(ILogger<Worker> logger, PersonalizationModule personalization)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Агент запущен, пользователь: {User}", Environment.UserName);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        try
        {
            do
            {
                try { personalization.SyncUsers(); }
                catch (Exception ex) { logger.LogError(ex, "Ошибка синхронизации"); }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Агент останавливается");
        }
    }
}