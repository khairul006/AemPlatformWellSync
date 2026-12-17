using AemPlatformWellSync.Models;

namespace AemPlatformWellSync.Interfaces;

public interface IPersistorService
{
    Task<RabbitmqHandlerResult> SaveToDbAsync(
        TxnResponsePst payload,
        int retryCount,
        CancellationToken cancellationToken = default);
}
