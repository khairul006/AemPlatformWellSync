using Microsoft.Extensions.Options;
using AemPlatformWellSync.Configs;

namespace AemPlatformWellSync.Workers;

// Timer-based worker: runs a job at startup, then every Application:DemoSync:SyncInterval.
// Use it for periodic jobs such as reloading a lookup table into memory.
public class DemoSyncWorker : BackgroundService
{
    private readonly ILogger<DemoSyncWorker> _logger;
    private readonly ApplicationSettings _applicationSettings;

    public DemoSyncWorker(
        ILogger<DemoSyncWorker> logger,
        IOptions<ApplicationSettings> appOptions
    )
    {
        _logger = logger;
        _applicationSettings = appOptions.Value;
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("[DemoSync] Worker starting at {time}", DateTimeOffset.Now);

        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_applicationSettings.DemoSync.SyncInterval);
        _logger.LogInformation("[DemoSync] Worker running at interval: {interval}", _applicationSettings.DemoSync.SyncInterval);

        try
        {
            // do/while: run once at startup instead of waiting a full interval for the first tick
            do
            {
                // A failed run is logged and the next tick tries again; only shutdown stops the loop
                try
                {
                    await SyncAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "[DemoSync] Sync failed");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("[DemoSync] Worker execution canceled.");
        }
        finally
        {
            _logger.LogInformation("[DemoSync] Worker stopping at: {time}", DateTimeOffset.Now);
        }
    }


    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("[DemoSync] Worker service stopping at {time}", DateTimeOffset.Now);

        await base.StopAsync(cancellationToken);
    }


    // Replace with your job, e.g. call a singleton service that reloads a table from Postgres into memory
    private Task SyncAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("[DemoSync] Sync ran at {time}", DateTimeOffset.Now);
        return Task.CompletedTask;
    }
}
