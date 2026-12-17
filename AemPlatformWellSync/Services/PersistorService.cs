using System.Text.Json;
using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Models;

namespace AemPlatformWellSync.Services;

// Example persistor: save the API result published by TxnService into Postgres (table in Seed/txn.sql).
// Replace the table and columns with your own.
public class PersistorService : IPersistorService
{
    private readonly ILogger<PersistorService> _logger;
    private readonly IPostgresService _postgresService;

    public PersistorService(
        IPostgresService postgresService,
        ILogger<PersistorService> logger
    )
    {
        _postgresService = postgresService;
        _logger = logger;
    }

    // Database errors: retry after 30 seconds, 5 minutes, then 30 minutes; after that the message is dropped
    public static readonly Dictionary<string, RetryPolicy> RetryPolicies = new()
    {
        ["Default"] = new RetryPolicy { DelaysMs = [30000, 300000, 1800000] }
    };

    // Re-delivery of the same message updates the row instead of duplicating it
    private const string UpsertSql = """
        INSERT INTO txn (
            transaction_id, transaction_amount, transaction_timestamp,
            response_code, response_desc, txn_json, updated_at
        )
        VALUES (
            @transaction_id, @transaction_amount, @transaction_timestamp,
            @response_code, @response_desc, @txn_json::jsonb, now()
        )
        ON CONFLICT (transaction_id)
        DO UPDATE SET
            transaction_amount = EXCLUDED.transaction_amount,
            transaction_timestamp = EXCLUDED.transaction_timestamp,
            response_code = EXCLUDED.response_code,
            response_desc = EXCLUDED.response_desc,
            txn_json = EXCLUDED.txn_json,
            updated_at = now();
        """;

    public async Task<RabbitmqHandlerResult> SaveToDbAsync(
        TxnResponsePst payload,
        int retryCount,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var parameters = new
            {
                transaction_id = payload.txn.transactionId,
                transaction_amount = payload.txn.transactionAmount,
                // Npgsql only writes UTC values to timestamptz
                transaction_timestamp = payload.txn.transactionTimestamp.ToUniversalTime(),
                response_code = payload.response.responseCode,
                response_desc = payload.response.responseDesc,
                txn_json = JsonSerializer.Serialize(payload)
            };

            await _postgresService.ExecuteAsync(UpsertSql, parameters, cancellationToken);

            _logger.LogInformation("Saved to database. transactionId={transactionId}", payload.txn.transactionId);
            return new RabbitmqHandlerResult { Action = MessageAction.Ack };
        }
        catch (Exception ex)
        {
            var delays = RetryPolicies["Default"].DelaysMs;

            // Never retry forever: past the last delay the message is dead
            if (retryCount >= delays.Length)
            {
                _logger.LogError(ex, "Failed to save to database, no retries left. transactionId={transactionId}", payload.txn.transactionId);
                return new RabbitmqHandlerResult { Action = MessageAction.Dead };
            }

            _logger.LogError(ex, "Failed to save to database. Retry in {delayMs} ms. transactionId={transactionId} retryCount={retryCount}",
                delays[retryCount], payload.txn.transactionId, retryCount);
            return new RabbitmqHandlerResult
            {
                Action = MessageAction.Retry,
                RetryDelayMs = delays[retryCount]
            };
        }
    }
}
