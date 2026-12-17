namespace AemPlatformWellSync.Configs;

public class ApiSettings
{
    public required string BaseUrl { get; set; }
    public required string LoginPath { get; set; }
    public required string PlatformWellPath { get; set; }
    public int TimeoutSeconds { get; set; } = 30;

    // From User Secrets or environment variables
    public required string Username { get; set; }
    public required string Password { get; set; }
}
