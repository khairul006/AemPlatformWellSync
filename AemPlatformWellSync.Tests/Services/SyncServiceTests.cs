using AemPlatformWellSync.Models;
using AemPlatformWellSync.Models.DTOs;
using AemPlatformWellSync.Models.Entities;
using AemPlatformWellSync.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AemPlatformWellSync.Tests.Services;

public sealed class SyncServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeAuthService _auth = new();
    private readonly FakePlatformWellApiService _api = new();

    public void Dispose() => _database.Dispose();

    private async Task<SyncResult> SyncAsync(params PlatformDto?[] payload)
    {
        _api.Payload = payload;
        using var context = _database.NewContext();
        return await new SyncService(_auth, _api, context, NullLogger<SyncService>.Instance).RunAsync();
    }

    private List<Platform> StoredPlatforms()
    {
        using var context = _database.NewContext();
        return context.Platforms.AsNoTracking().OrderBy(p => p.Id).ToList();
    }

    private List<Well> StoredWells()
    {
        using var context = _database.NewContext();
        return context.Wells.AsNoTracking().OrderBy(w => w.Id).ToList();
    }

    // -----------------------------------------------------------------------------------------------------
    // @ Insert and update
    // -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task TokenFromLogin_IsPassedToTheApi()
    {
        _auth.Token = "abc";

        await SyncAsync();

        Assert.Equal(["abc"], _api.ReceivedTokens);
    }

    [Fact]
    public async Task NewRecords_AreInsertedWithAllValues()
    {
        var result = await SyncAsync(
            TestData.Platform(11, TestData.Well(1, 11), TestData.Well(2, 11)),
            TestData.Platform(12));

        Assert.Equal(new SyncCounts(Inserted: 2, Updated: 0, Unchanged: 0, Skipped: 0), result.Platforms);
        Assert.Equal(new SyncCounts(Inserted: 2, Updated: 0, Unchanged: 0, Skipped: 0), result.Wells);

        var platforms = StoredPlatforms();
        Assert.Equal([11, 12], platforms.Select(p => p.Id));
        Assert.Equal("Platform11", platforms[0].UniqueName);
        Assert.Equal(1.5, platforms[0].Latitude);
        Assert.Equal(2.5, platforms[0].Longitude);
        Assert.Equal(TestData.CreatedAt, platforms[0].CreatedAt);
        Assert.Equal(TestData.UpdatedAt, platforms[0].UpdatedAt);

        var wells = StoredWells();
        Assert.Equal([1, 2], wells.Select(w => w.Id));
        Assert.Equal(11, wells[0].PlatformId);
        Assert.Equal("Well1", wells[0].UniqueName);
        Assert.Equal(3.5, wells[0].Latitude);
        Assert.Equal(4.5, wells[0].Longitude);
        Assert.Equal(TestData.CreatedAt, wells[0].CreatedAt);
        Assert.Equal(TestData.UpdatedAt, wells[0].UpdatedAt);
    }

    [Fact]
    public async Task SameDataTwice_IsUnchanged()
    {
        await SyncAsync(TestData.Platform(11, TestData.Well(1, 11)));

        var result = await SyncAsync(TestData.Platform(11, TestData.Well(1, 11)));

        Assert.Equal(new SyncCounts(Inserted: 0, Updated: 0, Unchanged: 1, Skipped: 0), result.Platforms);
        Assert.Equal(new SyncCounts(Inserted: 0, Updated: 0, Unchanged: 1, Skipped: 0), result.Wells);
        Assert.Single(StoredPlatforms());
        Assert.Single(StoredWells());
    }

    [Fact]
    public async Task ExistingIds_AreUpdated_AndNewIdsInserted()
    {
        await SyncAsync(
            TestData.Platform(11, TestData.Well(1, 11), TestData.Well(2, 11)),
            TestData.Platform(12));

        var changedPlatform = TestData.Platform(11, TestData.Well(1, 11), TestData.Well(2, 11), TestData.Well(3, 11));
        changedPlatform.UniqueName = "Renamed";
        changedPlatform.Wells![0]!.Latitude = 99.9;
        var result = await SyncAsync(changedPlatform, TestData.Platform(12), TestData.Platform(13));

        Assert.Equal(new SyncCounts(Inserted: 1, Updated: 1, Unchanged: 1, Skipped: 0), result.Platforms);
        Assert.Equal(new SyncCounts(Inserted: 1, Updated: 1, Unchanged: 1, Skipped: 0), result.Wells);
        Assert.Equal(["Renamed", "Platform12", "Platform13"], StoredPlatforms().Select(p => p.UniqueName));
        Assert.Equal([99.9, 3.5, 3.5], StoredWells().Select(w => w.Latitude));
    }

    [Fact]
    public async Task WellMovedToAnotherPlatform_IsUpdated()
    {
        await SyncAsync(TestData.Platform(11, TestData.Well(1, 11)), TestData.Platform(12));

        var result = await SyncAsync(TestData.Platform(11), TestData.Platform(12, TestData.Well(1, 12)));

        Assert.Equal(1, result.Wells.Updated);
        Assert.Equal(12, Assert.Single(StoredWells()).PlatformId);
    }

    [Fact]
    public async Task RowsNoLongerInTheResponse_AreKept()
    {
        await SyncAsync(TestData.Platform(11, TestData.Well(1, 11)), TestData.Platform(12));

        await SyncAsync(TestData.Platform(12));

        Assert.Equal([11, 12], StoredPlatforms().Select(p => p.Id));
        Assert.Single(StoredWells());
    }

    [Fact]
    public async Task SameIdTwiceInOneResponse_IsStoredOnce_LastValueWins()
    {
        var second = TestData.Platform(11);
        second.UniqueName = "Second";

        var result = await SyncAsync(TestData.Platform(11), second);

        Assert.Equal(1, result.Platforms.Inserted);
        Assert.Equal("Second", Assert.Single(StoredPlatforms()).UniqueName);
    }

    [Fact]
    public async Task EmptyResponse_ChangesNothing()
    {
        await SyncAsync(TestData.Platform(11));

        var result = await SyncAsync();

        Assert.Equal(new SyncResult(new(0, 0, 0, 0), new(0, 0, 0, 0)), result);
        Assert.Single(StoredPlatforms());
    }

    // -----------------------------------------------------------------------------------------------------
    // @ Missing keys (GetPlatformWellDummy)
    // -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task MissingKeys_KeepStoredValues()
    {
        await SyncAsync(TestData.Platform(11, TestData.Well(1, 11)));

        var result = await SyncAsync(new PlatformDto { Id = 11, Wells = [new WellDto { Id = 1 }] });

        Assert.Equal(1, result.Platforms.Unchanged);
        Assert.Equal(1, result.Wells.Unchanged);

        var platform = Assert.Single(StoredPlatforms());
        Assert.Equal("Platform11", platform.UniqueName);
        Assert.Equal(1.5, platform.Latitude);
        Assert.Equal(2.5, platform.Longitude);
        Assert.Equal(TestData.CreatedAt, platform.CreatedAt);
        Assert.Equal(TestData.UpdatedAt, platform.UpdatedAt);

        var well = Assert.Single(StoredWells());
        Assert.Equal("Well1", well.UniqueName);
        Assert.Equal(3.5, well.Latitude);
        Assert.Equal(4.5, well.Longitude);
        Assert.Equal(TestData.CreatedAt, well.CreatedAt);
        Assert.Equal(TestData.UpdatedAt, well.UpdatedAt);
    }

    [Fact]
    public async Task MissingKeys_OnNewRecords_AreStoredAsNull()
    {
        await SyncAsync(new PlatformDto { Id = 11, Wells = [new WellDto { Id = 1 }] }, new PlatformDto { Id = 12 });

        var platforms = StoredPlatforms();
        Assert.Equal([11, 12], platforms.Select(p => p.Id));
        Assert.All(platforms, p =>
        {
            Assert.Null(p.UniqueName);
            Assert.Null(p.Latitude);
            Assert.Null(p.CreatedAt);
        });
        Assert.Null(Assert.Single(StoredWells()).UniqueName);
    }

    [Fact]
    public async Task WellWithoutPlatformId_UsesThePlatformItIsNestedUnder()
    {
        await SyncAsync(TestData.Platform(11, TestData.Well(1, platformId: null)));

        Assert.Equal(11, Assert.Single(StoredWells()).PlatformId);
    }

    // -----------------------------------------------------------------------------------------------------
    // @ Invalid records
    // -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task PlatformWithoutValidId_IsSkipped_WithItsWells(int? id)
    {
        var result = await SyncAsync(
            TestData.Platform(id, TestData.Well(1, platformId: null)),
            TestData.Platform(12, TestData.Well(2, 12)));

        Assert.Equal(new SyncCounts(Inserted: 1, Updated: 0, Unchanged: 0, Skipped: 1), result.Platforms);
        Assert.Equal(new SyncCounts(Inserted: 1, Updated: 0, Unchanged: 0, Skipped: 1), result.Wells);
        Assert.Equal(12, Assert.Single(StoredPlatforms()).Id);
        Assert.Equal(2, Assert.Single(StoredWells()).Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task WellWithoutValidId_IsSkipped(int? id)
    {
        var result = await SyncAsync(TestData.Platform(11, TestData.Well(id, 11), TestData.Well(2, 11)));

        Assert.Equal(new SyncCounts(Inserted: 1, Updated: 0, Unchanged: 0, Skipped: 1), result.Wells);
        Assert.Equal(2, Assert.Single(StoredWells()).Id);
    }

    [Fact]
    public async Task NullEntriesInTheLists_AreSkipped()
    {
        var result = await SyncAsync(null, TestData.Platform(11, null, TestData.Well(1, 11)));

        Assert.Equal(new SyncCounts(Inserted: 1, Updated: 0, Unchanged: 0, Skipped: 1), result.Platforms);
        Assert.Equal(new SyncCounts(Inserted: 1, Updated: 0, Unchanged: 0, Skipped: 1), result.Wells);
    }

    [Fact]
    public async Task WellOfUnknownPlatform_IsSkipped()
    {
        var result = await SyncAsync(TestData.Platform(11, TestData.Well(1, platformId: 999), TestData.Well(2, 11)));

        Assert.Equal(new SyncCounts(Inserted: 1, Updated: 0, Unchanged: 0, Skipped: 1), result.Wells);
        Assert.Equal(2, Assert.Single(StoredWells()).Id);
    }

    [Fact]
    public async Task WellOfPlatformOnlyInTheDatabase_IsStored()
    {
        await SyncAsync(TestData.Platform(50));

        var result = await SyncAsync(TestData.Platform(11, TestData.Well(1, platformId: 50)));

        Assert.Equal(1, result.Wells.Inserted);
        Assert.Equal(50, Assert.Single(StoredWells()).PlatformId);
    }

    // -----------------------------------------------------------------------------------------------------
    // @ Failures
    // -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task LoginFails_ApiIsNotCalled()
    {
        _auth.Throw = new AemApiException("login failed");

        var ex = await Assert.ThrowsAsync<AemApiException>(() => SyncAsync(TestData.Platform(11)));

        Assert.Same(_auth.Throw, ex);
        Assert.Empty(_api.ReceivedTokens);
        Assert.Empty(StoredPlatforms());
    }

    [Fact]
    public async Task DownloadFails_StoredDataIsUntouched()
    {
        await SyncAsync(TestData.Platform(11, TestData.Well(1, 11)));
        _api.Throw = new AemApiException("download failed");

        await Assert.ThrowsAsync<AemApiException>(() => SyncAsync(TestData.Platform(12)));

        Assert.Equal(11, Assert.Single(StoredPlatforms()).Id);
        Assert.Single(StoredWells());
    }

    [Fact]
    public async Task SavingAWellFails_PlatformsAreRolledBackToo()
    {
        using (var context = _database.NewContext())
        {
            context.Database.ExecuteSqlRaw(
                "CREATE TRIGGER fail_well BEFORE INSERT ON Well BEGIN SELECT RAISE(ABORT, 'disk full'); END");
        }

        await Assert.ThrowsAsync<DbUpdateException>(() => SyncAsync(TestData.Platform(11, TestData.Well(1, 11))));

        Assert.Empty(StoredPlatforms());
        Assert.Empty(StoredWells());
    }
}
