using Microsoft.Extensions.Options;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using AemPlatformWellSync.Configs;
using AemPlatformWellSync.Converters;
using AemPlatformWellSync.Interfaces;

namespace AemPlatformWellSync.Providers;

public class ElasticSearchService : IElasticSearchService
{
    private readonly ILogger<ElasticSearchService> _logger;
    private readonly ElasticSearchSettings _settings;
    private readonly HttpClient _httpClient;

    public ElasticSearchService(
        IOptions<ElasticSearchSettings> options,
        ILogger<ElasticSearchService> logger,
        HttpClient httpClient
    )
    {
        _settings = options.Value;
        _logger = logger;
        _httpClient = httpClient;

        _httpClient.Timeout = TimeSpan.FromSeconds(30);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_settings.Username}:{_settings.Password}"))
        );
    }

    private static readonly JsonSerializerOptions RmqJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters =
        {
            new CanonicalDateTimeOffsetConverter()
        }
    };

    public async Task<(object data, int status)> IndexDocumentAsync(
        string id,
        object document,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"{_settings.BaseUrl}/{_settings.Index}/_doc/{id}";

            var payload = JsonSerializer.Serialize(document, RmqJsonOptions);
            var content = new StringContent(payload, Encoding.UTF8, "application/json");

            var response = await _httpClient.PutAsync(url, content, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            // Status first: an error page (e.g. HTML 502 from a proxy) is not JSON and would hide the status code
            if (!response.IsSuccessStatusCode)
                throw new Exception($"Elasticsearch returned {(int)response.StatusCode}: {body}");

            var data = JsonSerializer.Deserialize<object>(body);
            return (data!, (int)response.StatusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Elasticsearch request aborted due to cancellationToken.");
            throw;
        }
        // Wrapped exceptions keep the original as InnerException so the logged stack trace shows the real cause
        catch (TaskCanceledException ex)
        {
            throw new Exception($"Elasticsearch request timed out. URL: {_settings.BaseUrl}/{_settings.Index}/_doc/{id}", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Elasticsearch connection failed: {ex.Message}", ex);
        }
        catch (Exception ex)
        {
            throw new Exception($"Elasticsearch error: {ex.Message}", ex);
        }
    }


    public async Task<(object data, int status)> UpdateDocumentAsync(
        string id,
        object updateBody,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"{_settings.BaseUrl}/{_settings.Index}/_update/{id}";
            var payload = JsonSerializer.Serialize(updateBody, RmqJsonOptions);
            var content = new StringContent(payload, Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync(url, content, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            // Status first: an error page (e.g. HTML 502 from a proxy) is not JSON and would hide the status code
            if (!response.IsSuccessStatusCode)
                throw new Exception($"Elasticsearch returned {(int)response.StatusCode}: {body}");

            var data = JsonSerializer.Deserialize<object>(body);
            return (data!, (int)response.StatusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Elasticsearch request aborted due to cancellationToken.");
            throw;
        }
        // Wrapped exceptions keep the original as InnerException so the logged stack trace shows the real cause
        catch (TaskCanceledException ex)
        {
            throw new Exception($"Elasticsearch request timed out. URL: {_settings.BaseUrl}/{_settings.Index}/_update/{id}", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Elasticsearch connection failed: {ex.Message}", ex);
        }
        catch (Exception ex)
        {
            throw new Exception($"Elasticsearch error: {ex.Message}", ex);
        }
    }
}
