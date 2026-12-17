using System.Net.Http.Json;
using AemPlatformWellSync.Configs;
using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Models;
using AemPlatformWellSync.Models.DTOs;
using AemPlatformWellSync.Utils;
using Microsoft.Extensions.Options;

namespace AemPlatformWellSync.Services;
public class AuthService : IAuthService
{
    private readonly HttpClient _httpClient;
    private readonly ApiSettings _settings;

    public AuthService(HttpClient httpClient, IOptions<ApiSettings> options)
    {
        _httpClient = httpClient;
        _settings = options.Value;
    }

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _settings.LoginPath)
        {
            Content = JsonContent.Create(new LoginRequestDto(_settings.Username, _settings.Password))
        };

        // The login endpoint returns the token as a bare JSON string, not an object
        var token = await _httpClient.SendForJsonAsync<string>(request, "Authentication", cancellationToken);

        return string.IsNullOrWhiteSpace(token)
            ? throw new AemApiException("Authentication failed: the API returned an empty token.")
            : token;
    }
}
