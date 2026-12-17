using System.Text.Json.Serialization;

namespace AemPlatformWellSync.Models.DTOs;

// Every property is nullable because the API may omit any of them.
public sealed class PlatformDto
{
    public int? Id { get; set; }
    public string? UniqueName { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }


    [JsonPropertyName("well")]
    public List<WellDto?>? Wells { get; set; }
}
