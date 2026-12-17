using Microsoft.Extensions.Options;
using System.Text.Json;
using AemPlatformWellSync.Configs;
using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Models;
using AemPlatformWellSync.Services;

namespace AemPlatformWellSync.Workers;

public class PersistorWorker : BackgroundService
{
    private readonly ILogger<PersistorWorker> _logger;
    private readonly IRabbitMQService _rabbitMQService;
    private readonly IPostgresService _postgresService;
    private readonly RabbitMQSettings _queueSettings;
    private readonly IServiceScopeFactory _scopeFactory;

    public PersistorWorker(
        ILogger<PersistorWorker> logger,
        IRabbitMQService rabbitMQService,
        IPostgresService postgresService,
        IOptions<RabbitMQSettings> options,
        IServiceScopeFactory scopeFactory
    )
    {
        _logger = logger;
        _rabbitMQService = rabbitMQService;
        _postgresService = postgresService;
        _queueSettings = options.Value;
        _scopeFactory = scopeFactory;
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Persistor Worker service starting at {time}", DateTimeOffset.Now);

        // Connect to RabbitMQ consumer
        await _rabbitMQService.GetConnectionAsync(_queueSettings.Default);
        // Test postgres connection
        await _postgresService.CheckConnectionAsync(cancellationToken);

        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Persistor Worker running at: {time}", DateTimeOffset.Now);

        var pstQueue = _queueSettings.Default.Queues["Persistor"];

        // DECISION: EnsureRetryQueues called before StartConsumingAsync.
        // Queues must exist before any message can be routed to them.
        // If a retry is triggered before the queue exists, RabbitMQ drops the message silently.
        // PersistorService owns the retry policies, RmqService knows nothing about them.
        var requiredDelays = PersistorService.RetryPolicies.Values
            .SelectMany(p => p.DelaysMs)
            .Distinct();

        await _rabbitMQService.EnsureRetryQueuesAsync(pstQueue.QueueName, requiredDelays);

        try
        {
            await _rabbitMQService.StartConsumingAsync(
                _queueSettings.Default,
                pstQueue,
                async (message, retryCount) =>
                {
                    TxnResponsePst? payload;
                    try
                    {
                        payload = JsonSerializer.Deserialize<TxnResponsePst>(message);
                    }
                    catch (JsonException ex)
                    {
                        _logger.LogWarning(ex, "Failed to deserialize message (invalid JSON/shape): {msg}", message);
                        // ack and drop - message will never deserialize correctly, no point retrying
                        return new RabbitmqHandlerResult
                        {
                            Action = MessageAction.Ack
                        };
                    }

                    if (payload == null)
                    {
                        _logger.LogWarning("Failed to deserialize message (null payload): {msg}", message);
                        // ack and drop
                        return new RabbitmqHandlerResult
                        { Action = MessageAction.Ack };
                    }

                    using var scope = _scopeFactory.CreateScope();
                    var persistorService = scope.ServiceProvider.GetRequiredService<IPersistorService>();

                    try
                    {
                        var result = await persistorService.SaveToDbAsync(payload, retryCount, stoppingToken);
                        return result;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error processing RabbitMQ message");
                        return new RabbitmqHandlerResult { Action = MessageAction.Nack };
                    }
                },
                cancellationToken: stoppingToken);

            // Messages are pushed by RabbitMQ on its own threads; this only keeps the worker alive until shutdown
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Persistor Worker execution canceled.");
        }
        finally
        {
            _logger.LogInformation("Persistor Worker stopping at: {time}", DateTimeOffset.Now);
        }
    }


    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Persistor Worker service stopping at {time}", DateTimeOffset.Now);

        // Don't dispose IRabbitMQService here: it is a singleton shared by every worker; the DI container disposes it after all workers stop
        await base.StopAsync(cancellationToken);
    }
}
