namespace AemPlatformWellSync.Configs;

public class OracleSettings
{
    public required string Host { get; set; }
    public int Port { get; set; } = 1521; // Default Oracle port
    public required string Username { get; set; }
    public required string Password { get; set; }
    public required string ServiceName { get; set; }
    public bool UseTcps { get; set; } = false; // optional, default to false if not provided
}