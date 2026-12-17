namespace AemPlatformWellSync.Interfaces;

public interface IDatabaseService
{
    // Create the database if needed and apply pending migrations
    Task MigrateAsync(CancellationToken cancellationToken = default);
}
