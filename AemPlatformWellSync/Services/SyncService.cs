using System.Diagnostics;
using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Models;
using AemPlatformWellSync.Models.DTOs;
using AemPlatformWellSync.Models.Entities;
using AemPlatformWellSync.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AemPlatformWellSync.Services;
public class SyncService : ISyncService
{
    private readonly IAuthService _authService;
    private readonly IPlatformWellApiService _platformWellApiService;
    private readonly AppDbContext _dbContext;
    private readonly ILogger<SyncService> _logger;

    public SyncService(
        IAuthService authService,
        IPlatformWellApiService platformWellApiService,
        AppDbContext dbContext,
        ILogger<SyncService> logger
    )
    {
        _authService = authService;
        _platformWellApiService = platformWellApiService;
        _dbContext = dbContext;
        _logger = logger;
    }

    // -----------------------------------------------------------------------------------------------------
    // @ Public methods
    // -----------------------------------------------------------------------------------------------------

    public async Task<SyncResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        _logger.LogInformation("Authenticating with AEM API.");
        var token = await _authService.GetTokenAsync(cancellationToken);
        _logger.LogInformation("Authentication successful.");

        _logger.LogInformation("Retrieving Platform and Well data from GetPlatformWell");
        var payload = await _platformWellApiService.GetPlatformWellsAsync(token, cancellationToken);
        _logger.LogInformation("API data retrieved successfully: {Count} platform records.", payload.Count);

        var result = await UpsertAsync(payload, cancellationToken);

        LogCounts("Platform", result.Platforms);
        LogCounts("Well", result.Wells);
        _logger.LogInformation("Synchronization completed in {ElapsedMs} ms.", stopwatch.ElapsedMilliseconds);
        return result;
    }

    // -----------------------------------------------------------------------------------------------------
    // @ Private methods
    // -----------------------------------------------------------------------------------------------------

    private async Task<SyncResult> UpsertAsync(IReadOnlyList<PlatformDto?> payload, CancellationToken cancellationToken)
    {
        // A well carries its own platformId; fall back to the platform it is nested under when that is missing
        var wellItems = payload
            .SelectMany(p => (p?.Wells ?? []).Select(w => (Dto: w, PlatformId: w?.PlatformId ?? p?.Id)))
            .ToList();

        // Includes platforms referenced only by a well, so the foreign key can be checked without extra queries
        var platformIds = payload.Select(p => p?.Id).Concat(wellItems.Select(w => w.PlatformId))
            .OfType<int>().Distinct().ToList();
        var wellIds = wellItems.Select(w => w.Dto?.Id).OfType<int>().Distinct().ToList();

        var platforms = await _dbContext.Platforms.Where(p => platformIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var wells = await _dbContext.Wells.Where(w => wellIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, cancellationToken);

        _logger.LogInformation("Processing Platform records.");
        var platformCounts = UpsertPlatforms(payload, platforms);

        _logger.LogInformation("Processing Well records.");
        var wellCounts = UpsertWells(wellItems, wells, platforms);

        // A single SaveChanges is one transaction: either everything is stored or nothing is
        await _dbContext.SaveChangesAsync(cancellationToken);
        return new SyncResult(platformCounts, wellCounts);
    }

    private SyncCounts UpsertPlatforms(IReadOnlyList<PlatformDto?> dtos, Dictionary<int, Platform> platforms)
    {
        var processedIds = new HashSet<int>();
        var skipped = 0;

        foreach (var dto in dtos)
        {
            if (dto?.Id is not > 0)
            {
                _logger.LogWarning("Skipping platform with a missing or invalid ID ({Id}).", dto?.Id);
                skipped++;
                continue;
            }

            var id = dto.Id.Value;
            if (!platforms.TryGetValue(id, out var platform))
            {
                platform = new Platform { Id = id };
                platforms.Add(id, platform);
                _dbContext.Platforms.Add(platform);
            }

            // A missing or null property keeps the stored value instead of erasing it
            platform.UniqueName = dto.UniqueName ?? platform.UniqueName;
            platform.Latitude = dto.Latitude ?? platform.Latitude;
            platform.Longitude = dto.Longitude ?? platform.Longitude;
            platform.CreatedAt = dto.CreatedAt ?? platform.CreatedAt;
            platform.UpdatedAt = dto.UpdatedAt ?? platform.UpdatedAt;
            processedIds.Add(id);
        }

        return Count<Platform>(processedIds.Count, skipped);
    }

    private SyncCounts UpsertWells(
        List<(WellDto? Dto, int? PlatformId)> items,
        Dictionary<int, Well> wells,
        Dictionary<int, Platform> platforms)
    {
        var processedIds = new HashSet<int>();
        var skipped = 0;

        foreach (var (dto, platformId) in items)
        {
            if (dto?.Id is not > 0)
            {
                _logger.LogWarning("Skipping well with a missing or invalid ID ({Id}) under platform {PlatformId}.", dto?.Id, platformId);
                skipped++;
                continue;
            }

            var id = dto.Id.Value;
            if (platformId is null || !platforms.ContainsKey(platformId.Value))
            {
                _logger.LogWarning("Skipping well {Id}: platform {PlatformId} does not exist.", id, platformId);
                skipped++;
                continue;
            }

            if (!wells.TryGetValue(id, out var well))
            {
                well = new Well { Id = id };
                wells.Add(id, well);
                _dbContext.Wells.Add(well);
            }

            well.PlatformId = platformId.Value;
            well.UniqueName = dto.UniqueName ?? well.UniqueName;
            well.Latitude = dto.Latitude ?? well.Latitude;
            well.Longitude = dto.Longitude ?? well.Longitude;
            well.CreatedAt = dto.CreatedAt ?? well.CreatedAt;
            well.UpdatedAt = dto.UpdatedAt ?? well.UpdatedAt;
            processedIds.Add(id);
        }

        return Count<Well>(processedIds.Count, skipped);
    }

    private SyncCounts Count<TEntity>(int processed, int skipped) where TEntity : class
    {
        var states = _dbContext.ChangeTracker.Entries<TEntity>().Select(e => e.State).ToList();
        var inserted = states.Count(s => s == EntityState.Added);
        var updated = states.Count(s => s == EntityState.Modified);
        return new SyncCounts(inserted, updated, processed - inserted - updated, skipped);
    }

    private void LogCounts(string table, SyncCounts counts)
    {
        _logger.LogInformation(
            "{Table}: {Inserted} inserted, {Updated} updated, {Unchanged} unchanged, {Skipped} skipped.",
            table, counts.Inserted, counts.Updated, counts.Unchanged, counts.Skipped);
    }
}
