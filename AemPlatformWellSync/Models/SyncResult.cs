namespace AemPlatformWellSync.Models;


public sealed record SyncResult(SyncCounts Platforms, SyncCounts Wells);

public sealed record SyncCounts(int Inserted, int Updated, int Unchanged, int Skipped);
