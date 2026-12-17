using System.Net;
using System.Text.Json;
using AemPlatformWellSync.Models;
using AemPlatformWellSync.Services;
using Microsoft.Extensions.Options;

namespace AemPlatformWellSync.Tests.Services;

public class AuthServiceTests
{
    private readonly StubHttpHandler _http = new() { Body = "\"token-123\"" };
    private readonly AuthService _sut;

    public AuthServiceTests() =>
        _sut = new AuthService(_http.CreateClient(), Options.Create(TestData.ApiSettings()));

    [Fact]
    public async Task ValidLogin_ReturnsToken()
    {
        Assert.Equal("token-123", await _sut.GetTokenAsync());
    }

    [Fact]
    public async Task Login_PostsCredentialsToLoginPath()
    {
        await _sut.GetTokenAsync();

        var request = Assert.Single(_http.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("http://aem.test/api/Account/Login", request.Url);

        // Parsed rather than compared as text: the serializer may escape characters such as '+'
        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal("user@aem.test", body.RootElement.GetProperty("username").GetString());
        Assert.Equal("p@ss+word", body.RootElement.GetProperty("password").GetString());
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    public async Task EmptyToken_Throws(string body)
    {
        _http.Body = body;

        var ex = await Assert.ThrowsAsync<AemApiException>(() => _sut.GetTokenAsync());

        Assert.Equal("Authentication failed: the API returned an empty token.", ex.Message);
    }

    [Fact]
    public async Task RejectedLogin_Throws()
    {
        _http.StatusCode = HttpStatusCode.Unauthorized;

        var ex = await Assert.ThrowsAsync<AemApiException>(() => _sut.GetTokenAsync());

        Assert.Equal("Authentication failed: HTTP 401 Unauthorized.", ex.Message);
    }
}
