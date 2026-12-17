namespace AemPlatformWellSync.Configs;

public class ApplicationSettings
{
    // This is example of application settings, you can add your own settings here based on your application needs.
    // Base URL of the external API that TxnService calls
    public string ApiUrl { get; set; } = "";
    // Dev only: true skips TLS certificate checks on ApiUrl
    public bool IgnoreServerCert { get; set; }
    public DemoSyncOptions DemoSync { get; init; } = new();

    public sealed class DemoSyncOptions
    {
        public bool SyncEnabled { get; init; } = true;
        public TimeSpan SyncInterval { get; init; } = TimeSpan.FromMinutes(1);
    }
}