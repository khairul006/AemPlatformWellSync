namespace AemPlatformWellSync.Models;

// Response body returned by the external API
public class TxnResponse
{
    public required string responseCode { get; set; }
    public string? responseDesc { get; set; }
}
