using System.Net;
using AemPlatformWellSync.Models;
using AemPlatformWellSync.Utils;

namespace AemPlatformWellSync.Tests.Utils;

public class HttpClientUtilTests
{
    private sealed record Item(int Id, string? Name);

    private readonly StubHttpHandler _http = new();

    private Task<Item> SendAsync(CancellationToken cancellationToken = default) =>
        _http.CreateClient().SendForJsonAsync<Item>(
            new HttpRequestMessage(HttpMethod.Get, "/items/1"), "GetItem", cancellationToken);

    [Fact]
    public async Task Success_ReturnsDeserializedBody()
    {
        _http.Body = """{"id":1,"name":"A"}""";

        Assert.Equal(new Item(1, "A"), await SendAsync());
    }

    [Theory]
    [InlineData("""{"ID":1,"NAME":"A"}""")]                          // different casing
    [InlineData("""{"id":1,"name":"A","extra":{"nested":[1,2]}}""")] // unknown property
    public async Task UnexpectedCasingOrProperties_AreTolerated(string body)
    {
        _http.Body = body;

        Assert.Equal(new Item(1, "A"), await SendAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "GetItem failed: HTTP 401 Unauthorized.")]
    [InlineData(HttpStatusCode.NotFound, "GetItem failed: HTTP 404 Not Found.")]
    [InlineData(HttpStatusCode.InternalServerError, "GetItem failed: HTTP 500 Internal Server Error.")]
    public async Task ErrorStatus_ThrowsWithStatusCode(HttpStatusCode statusCode, string expectedMessage)
    {
        _http.StatusCode = statusCode;
        _http.Body = """{"id":1,"name":"A"}"""; // a valid body must not hide the error status

        var ex = await Assert.ThrowsAsync<AemApiException>(() => SendAsync());

        Assert.Equal(expectedMessage, ex.Message);
    }

    [Fact]
    public async Task NullBody_Throws()
    {
        _http.Body = "null";

        var ex = await Assert.ThrowsAsync<AemApiException>(() => SendAsync());

        Assert.Equal("GetItem failed: the API returned null.", ex.Message);
    }

    [Theory]
    [InlineData("")]                         // empty body
    [InlineData("<html>Maintenance</html>")] // a web page instead of JSON
    [InlineData("""{"id":1""")]              // cut off
    [InlineData("[1,2]")]                    // valid JSON, wrong shape
    public async Task UnreadableBody_Throws(string body)
    {
        _http.Body = body;

        var ex = await Assert.ThrowsAsync<AemApiException>(() => SendAsync());

        Assert.StartsWith("GetItem failed: the response could not be deserialized", ex.Message);
    }

    [Fact]
    public async Task WrongValueType_NamesTheProperty()
    {
        _http.Body = """{"id":"abc"}""";

        var ex = await Assert.ThrowsAsync<AemApiException>(() => SendAsync());

        Assert.Equal("GetItem failed: the response could not be deserialized (at $.id).", ex.Message);
    }

    [Fact]
    public async Task NetworkError_ThrowsWithOriginalMessage()
    {
        _http.Throw = new HttpRequestException("Connection refused");

        var ex = await Assert.ThrowsAsync<AemApiException>(() => SendAsync());

        Assert.Equal("GetItem failed: Connection refused", ex.Message);
        Assert.Same(_http.Throw, ex.InnerException);
    }

    [Fact]
    public async Task Timeout_ThrowsWithConfiguredSeconds()
    {
        _http.Throw = new TaskCanceledException(); // what HttpClient throws when its Timeout elapses

        var ex = await Assert.ThrowsAsync<AemApiException>(() => SendAsync());

        Assert.Equal("GetItem failed: no response within 30 seconds.", ex.Message);
    }

    [Fact]
    public async Task CancelledByCaller_IsNotReportedAsApiError()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SendAsync(cts.Token));
    }
}
