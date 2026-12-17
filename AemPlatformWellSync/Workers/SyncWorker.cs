using System.Data.Common;
using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AemPlatformWellSync.Workers;
// Runs one synchronization at startup, then stops the application
public class SyncWorker : BackgroundService
{
    private readonly ILogger<SyncWorker> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostApplicationLifetime _applicationLifetime;
    private readonly PlatformWellSource _source;

    public SyncWorker(
        ILogger<SyncWorker> logger,
        IServiceScopeFactory scopeFactory,
        IHostApplicationLifetime applicationLifetime
    )
    {
        _logger = logger;
        _scopeFactory = scopeFactory;
        _applicationLifetime = applicationLifetime;
    }

    // Process exit code: stays 1 unless the synchronization completes
    public int ExitCode { get; private set; } = 1;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("[SyncWorker] Worker running.");

        try
        {
            using var scope = _scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IDatabaseService>().MigrateAsync(stoppingToken);
            await scope.ServiceProvider.GetRequiredService<ISyncService>().RunAsync(stoppingToken);
            ExitCode = 0;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogWarning("[SyncWorker] Synchronization cancelled.");
        }
        catch (AemApiException ex)
        {
            _logger.LogError("[SyncWorker] {Message}", ex.Message);
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException)
        {
            _logger.LogError(ex, "[SyncWorker] Database error. No synchronization changes were saved.");
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "[SyncWorker] Unexpected error.");
        }
        finally
        {
            _logger.LogInformation("[SyncWorker] Worker stopping.");
            _applicationLifetime.StopApplication();
        }
    }
}
