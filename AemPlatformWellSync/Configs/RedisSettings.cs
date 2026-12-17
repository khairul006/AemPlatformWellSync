namespace AemPlatformWellSync.Configs;

public class RedisSettings
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 6379; // Default Redis port
    public string? Password { get; set; }
    public int Database { get; set; } = 0;
    public bool UseSsl { get; set; } = false;
    public string? SslHost { get; set; }
    public int ConnectTimeoutMs { get; set; } = 5000;
}