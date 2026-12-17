using AemPlatformWellSync.Models;

namespace AemPlatformWellSync.Interfaces;

public interface ISyncService
{
    Task<SyncResult> RunAsync(CancellationToken cancellationToken = default);
}
