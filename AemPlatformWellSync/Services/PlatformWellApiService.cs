using System.Net.Http.Headers;
using AemPlatformWellSync.Configs;
using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Models.DTOs;
using AemPlatformWellSync.Utils;
using Microsoft.Extensions.Options;

namespace AemPlatformWellSync.Services;
public class PlatformWellApiService : IPlatformWellApiService
{
    private readonly HttpClient _httpClient;
    private readonly ApiSettings _settings;

    public PlatformWellApiService(HttpClient httpClient, IOptions<ApiSettings> options)
    {
        _httpClient = httpClient;
        _settings = options.Value;
    }

    public async Task<IReadOnlyList<PlatformDto?>> GetPlatformWellsAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        var path = _settings.PlatformWellPath;

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await _httpClient.SendForJsonAsync<List<PlatformDto?>>(
            request, $"GetPlatformWell", cancellationToken);
    }
}
