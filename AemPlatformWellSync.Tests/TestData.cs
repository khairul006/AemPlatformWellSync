using System.Net;
using System.Text;
using AemPlatformWellSync.Configs;
using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Models;
using AemPlatformWellSync.Models.DTOs;
using AemPlatformWellSync.Providers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AemPlatformWellSync.Tests;

internal static class TestData
{
    public static readonly DateTime CreatedAt = new(2010, 1, 12, 1, 10, 24);
    public static readonly DateTime UpdatedAt = new(2010, 1, 15, 1, 14, 57);

    public static ApiSettings ApiSettings(string platformWellPath = "/api/PlatformWell/GetPlatformWellActual") => new()
    {
        BaseUrl = "http://aem.test",
        LoginPath = "/api/Account/Login",
        PlatformWellPath = platformWellPath,
        Username = "user@aem.test",
        Password = "p@ss+word"
    };

    public static PlatformDto Platform(int? id, params WellDto?[] wells) => new()
    {
        Id = id,
        UniqueName = $"Platform{id}",
        Latitude = 1.5,
        Longitude = 2.5,
        CreatedAt = CreatedAt,
        UpdatedAt = UpdatedAt,
        Wells = [.. wells]
    };

    public static WellDto Well(int? id, int? platformId) => new()
    {
        Id = id,
        PlatformId = platformId,
        UniqueName = $"Well{id}",
        Latitude = 3.5,
        Longitude = 4.5,
        CreatedAt = CreatedAt,
        UpdatedAt = UpdatedAt
    };
}

// In-memory SQLite built from the real AppDbContext model, so keys, foreign keys and transactions are enforced
internal sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDatabase()
    {
        _connection.Open(); // the database lives as long as this connection
        using var context = NewContext();
        context.Database.EnsureCreated();
    }

    // A new context per use, as in production: nothing is served from a previous run's change tracker
    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();
}

// Replaces the network: records each request and returns a canned response
internal sealed class StubHttpHandler : HttpMessageHandler
{
    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
    public string Body { get; set; } = "";
    public Exception? Throw { get; set; }
    public List<(HttpMethod Method, string Url, string? Authorization, string? Body)> Requests { get; } = [];

    public HttpClient CreateClient() => new(this)
    {
        BaseAddress = new Uri("http://aem.test"),
        Timeout = TimeSpan.FromSeconds(30)
    };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var requestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), requestBody));

        if (Throw is not null)
            throw Throw;

        return new HttpResponseMessage(StatusCode)
        {
            Content = new StringContent(Body, Encoding.UTF8, "application/json")
        };
    }
}

internal sealed class FakeAuthService : IAuthService
{
    public string Token { get; set; } = "token-123";
    public Exception? Throw { get; set; }

    public Task<string> GetTokenAsync(CancellationToken cancellationToken = default) =>
        Throw is null ? Task.FromResult(Token) : Task.FromException<string>(Throw);
}

internal sealed class FakePlatformWellApiService : IPlatformWellApiService
{
    public IReadOnlyList<PlatformDto?> Payload { get; set; } = [];
    public Exception? Throw { get; set; }
    public List<string> ReceivedTokens { get; } = [];

    public Task<IReadOnlyList<PlatformDto?>> GetPlatformWellsAsync(
        string token, CancellationToken cancellationToken = default)
    {
        ReceivedTokens.Add(token);
        return Throw is null ? Task.FromResult(Payload) : Task.FromException<IReadOnlyList<PlatformDto?>>(Throw);
    }
}

// Both worker dependencies write to the same list, so a test can check the order of the calls
internal sealed class FakeDatabaseService(List<string> calls) : IDatabaseService
{
    public Exception? Throw { get; set; }

    public Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        calls.Add("Migrate");
        return Throw is null ? Task.CompletedTask : Task.FromException(Throw);
    }
}

internal sealed class FakeSyncService(List<string> calls) : ISyncService
{
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Exception? Throw { get; set; }
    public bool WaitUntilCancelled { get; set; }
    public Task Started => _started.Task.WaitAsync(TimeSpan.FromSeconds(5));

    public async Task<SyncResult> RunAsync(CancellationToken cancellationToken = default)
    {
        calls.Add("Sync");
        _started.TrySetResult();

        if (WaitUntilCancelled)
            await Task.Delay(Timeout.Infinite, cancellationToken);

        return Throw is null ? new SyncResult(new(0, 0, 0, 0), new(0, 0, 0, 0)) : throw Throw;
    }
}

internal sealed class FakeApplicationLifetime : IHostApplicationLifetime
{
    public int StopCalls { get; private set; }

    public CancellationToken ApplicationStarted => CancellationToken.None;
    public CancellationToken ApplicationStopping => CancellationToken.None;
    public CancellationToken ApplicationStopped => CancellationToken.None;
    public void StopApplication() => StopCalls++;
}

internal sealed class ListLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception), exception));
}
