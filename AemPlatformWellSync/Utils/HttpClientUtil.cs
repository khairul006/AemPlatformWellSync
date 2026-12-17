using System.Net.Http.Json;
using System.Text.Json;
using AemPlatformWellSync.Models;

namespace AemPlatformWellSync.Utils;
public static class HttpClientUtil
{
    // HTTP, network, timeout and JSON failures all surface as AemApiException; cancellation by the caller is left as is
    public static async Task<T> SendForJsonAsync<T>(
        this HttpClient client,
        HttpRequestMessage request,
        string operation,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
                throw new AemApiException($"{operation} failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}.");

            // Uses the web defaults: case-insensitive names, unknown properties ignored
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
                ?? throw new AemApiException($"{operation} failed: the API returned null.");
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AemApiException($"{operation} failed: no response within {client.Timeout.TotalSeconds:0} seconds.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new AemApiException($"{operation} failed: {ex.Message}", ex);
        }
        catch (JsonException ex)
        {
            throw new AemApiException($"{operation} failed: the response could not be deserialized (at {ex.Path ?? "unknown path"}).", ex);
        }
    }
    
}
