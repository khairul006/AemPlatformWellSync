using Microsoft.Extensions.Options;
using System.Net.Http.Json;
using System.Text.Json;
using AemPlatformWellSync.Configs;
using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Models;

namespace AemPlatformWellSync.Services;

// Example message handler: send the message to an external API, publish the result, retry by response code.
// Replace the endpoint, models and retry codes with your own.
public class TxnService : ITxnService
{
    private readonly ILogger<TxnService> _logger;
    private readonly IRabbitMQService _rabbitmqService;
    private readonly ApplicationSettings _applicationSettings;
    private readonly RabbitMQSettings _queueSettings;
    private readonly HttpClient _httpClient;

    public TxnService(
        IRabbitMQService rabbitmqService,
        HttpClient httpClient,
        IOptions<ApplicationSettings> applicationOptions,
        IOptions<RabbitMQSettings> queueOptions,
        ILogger<TxnService> logger
    )
    {
        _rabbitmqService = rabbitmqService;
        _httpClient = httpClient;
        _applicationSettings = applicationOptions.Value;
        _queueSettings = queueOptions.Value;
        _logger = logger;
    }

    // API response codes worth retrying, with the delay before each retry
    public static readonly Dictionary<string, RetryPolicy> RetryPolicies = new()
    {
        ["BUSY"] = new RetryPolicy { DelaysMs = [5000, 30000, 300000] },
        ["TIMEOUT"] = new RetryPolicy { DelaysMs = [30000] }
    };


    public async Task<RabbitmqHandlerResult> ProcessMessageAsync(
        TxnMsg payload,
        int retryCount,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await SubmitAsync(payload, cancellationToken);

            await PublishResultAsync(payload, response, cancellationToken);

            if (RetryPolicies.TryGetValue(response.responseCode, out var policy))
            {
                _logger.LogWarning("API returned a retryable code. transactionId={transactionId} code={responseCode} retryCount={retryCount}",
                    payload.transactionId, response.responseCode, retryCount);

                // Never retry forever: past the last delay the message is dead
                if (retryCount >= policy.DelaysMs.Length)
                    return new RabbitmqHandlerResult { Action = MessageAction.Dead };

                return new RabbitmqHandlerResult
                {
                    Action = MessageAction.Retry,
                    RetryDelayMs = policy.DelaysMs[retryCount]
                };
            }

            _logger.LogInformation("Processed transaction. transactionId={transactionId} code={responseCode}",
                payload.transactionId, response.responseCode);
            return new RabbitmqHandlerResult { Action = MessageAction.Ack };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to process transaction. Requeue message. transactionId={transactionId}", payload.transactionId);
            return new RabbitmqHandlerResult { Action = MessageAction.Nack };
        }
    }


    private async Task<TxnResponse> SubmitAsync(TxnMsg payload, CancellationToken cancellationToken)
    {
        var endpoint = $"{_applicationSettings.ApiUrl.TrimEnd('/')}/transactions";

        using var response = await _httpClient.PostAsJsonAsync(endpoint, payload, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        // Status first: an error page (e.g. HTML 502 from a proxy) is not JSON and would hide the status code
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"API error {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<TxnResponse>(body)
            ?? throw new InvalidOperationException($"API [{endpoint}] returned an empty response");
    }


    private async Task PublishResultAsync(TxnMsg payload, TxnResponse response, CancellationToken cancellationToken)
    {
        var message = JsonSerializer.Serialize(new TxnResponsePst { txn = payload, response = response });

        await _rabbitmqService.PublishAsync(
            _queueSettings.Default.Exchanges["Persistor"],
            message,
            cancellationToken: cancellationToken);
    }
}
