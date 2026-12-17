using AemPlatformWellSync.Models;

namespace AemPlatformWellSync.Interfaces;

public interface ITxnService
{
    Task<RabbitmqHandlerResult> ProcessMessageAsync(
        TxnMsg payload,
        int retryCount,
        CancellationToken cancellationToken = default);
}