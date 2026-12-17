using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Models;
using AemPlatformWellSync.Workers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AemPlatformWellSync.Tests.Workers;

public sealed class SyncWorkerTests : IDisposable
{
    private readonly List<string> _calls = [];
    private readonly FakeDatabaseService _database;
    private readonly FakeSyncService _sync;
    private readonly FakeApplicationLifetime _lifetime = new();
    private readonly ListLogger<SyncWorker> _logger = new();
    private readonly SyncWorker _worker;

    public SyncWorkerTests()
    {
        _database = new FakeDatabaseService(_calls);
        _sync = new FakeSyncService(_calls);

        var scopeFactory = new ServiceCollection()
            .AddSingleton<IDatabaseService>(_database)
            .AddSingleton<ISyncService>(_sync)
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        _worker = new SyncWorker(_logger, scopeFactory, _lifetime);
    }

    public void Dispose() => _worker.Dispose();

    // .NET 10 runs ExecuteAsync on a background thread, so StartAsync returns before the work is done.
    // Awaiting ExecuteTask also proves that no exception leaves the worker.
    private async Task RunWorkerAsync()
    {
        await _worker.StartAsync(CancellationToken.None);
        await _worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private (LogLevel Level, string Message, Exception? Exception) SingleProblemLogged() =>
        Assert.Single(_logger.Entries, e => e.Level >= LogLevel.Warning);

    [Fact]
    public void BeforeRunning_ExitCodeIsFailure()
    {
        Assert.Equal(1, _worker.ExitCode);
    }

    [Fact]
    public async Task Success_MigratesThenSyncsOnce_AndStopsWithExitCode0()
    {
        await RunWorkerAsync();

        Assert.Equal(["Migrate", "Sync"], _calls);
        Assert.Equal(0, _worker.ExitCode);
        Assert.Equal(1, _lifetime.StopCalls);
        Assert.DoesNotContain(_logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task MigrationFails_SyncIsNotStarted()
    {
        _database.Throw = new SqliteException("cannot open database", 14);

        await RunWorkerAsync();

        Assert.Equal(["Migrate"], _calls);
        Assert.Equal(1, _worker.ExitCode);
        Assert.Equal(1, _lifetime.StopCalls);
    }

    [Fact]
    public async Task ApiError_IsLoggedAsOneMessage_AndStopsWithExitCode1()
    {
        _sync.Throw = new AemApiException("Authentication failed: HTTP 401 Unauthorized.");

        await RunWorkerAsync();

        Assert.Equal(1, _worker.ExitCode);
        Assert.Equal(1, _lifetime.StopCalls);
        var log = SingleProblemLogged();
        Assert.Equal(LogLevel.Error, log.Level);
        Assert.Contains("Authentication failed: HTTP 401 Unauthorized.", log.Message);
        Assert.Null(log.Exception); // expected failure: the message is enough, no stack trace
    }

    [Theory]
    [InlineData(true)]  // saving failed
    [InlineData(false)] // connection or query failed (a DbException)
    public async Task DatabaseError_IsLoggedWithException_AndStopsWithExitCode1(bool whileSaving)
    {
        _sync.Throw = whileSaving ? new DbUpdateException("save failed") : new SqliteException("connection lost", 1);

        await RunWorkerAsync();

        Assert.Equal(1, _worker.ExitCode);
        Assert.Equal(1, _lifetime.StopCalls);
        var log = SingleProblemLogged();
        Assert.Equal(LogLevel.Error, log.Level);
        Assert.Contains("No synchronization changes were saved", log.Message);
        Assert.Same(_sync.Throw, log.Exception);
    }

    [Fact]
    public async Task UnexpectedError_IsLoggedAsCritical_AndStopsWithExitCode1()
    {
        _sync.Throw = new InvalidOperationException("bug");

        await RunWorkerAsync();

        Assert.Equal(1, _worker.ExitCode);
        Assert.Equal(1, _lifetime.StopCalls);
        var log = SingleProblemLogged();
        Assert.Equal(LogLevel.Critical, log.Level);
        Assert.Same(_sync.Throw, log.Exception);
    }

    [Fact]
    public async Task StoppedWhileSyncing_IsLoggedAsCancelled_AndExitCodeIs1()
    {
        _sync.WaitUntilCancelled = true;
        await _worker.StartAsync(CancellationToken.None);
        await _sync.Started;

        await _worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, _worker.ExitCode);
        var log = SingleProblemLogged();
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Contains("cancelled", log.Message);
    }
}
