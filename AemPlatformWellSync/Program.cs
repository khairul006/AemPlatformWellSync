using AemPlatformWellSync.Configs;
using AemPlatformWellSync.Interfaces;
using AemPlatformWellSync.Providers;
using AemPlatformWellSync.Services;
using AemPlatformWellSync.Workers;
using Azure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Options;
using Serilog;
using System.Reflection;
using System.Runtime.InteropServices;


namespace AemPlatformWellSync;

public class Program
{
    public static int Main(string[] args)
    {
        // Config file path by priority in 1) /app/config/appsettings.json (Azure) 2) /appsettings.json (on-prem)
        string configPath = File.Exists("/app/config/appsettings.json")
            ? "/app/config/appsettings.json"
            : Path.Combine(AppContext.BaseDirectory, "appsettings.json");

        if (File.Exists(configPath))
        {
            var fi = new FileInfo(configPath);
            Console.WriteLine($"[BOOT] Using file: {fi.FullName}, Size={fi.Length} bytes, LastWriteTimeUtc={fi.LastWriteTimeUtc}");
        }
        else
        {
            Console.WriteLine($"[BOOT-FATAL] configPath resolved to {configPath} but file does not exist!");
            return 1;
        }

        // Setup Serilog to read from appsettings.json BEFORE Host is built
        Log.Logger = new LoggerConfiguration()
            .ReadFrom.Configuration(new ConfigurationBuilder()
                .AddJsonFile(configPath, optional: false, reloadOnChange: true)
                .Build())
            .CreateLogger();

        try
        {
            var assembly = Assembly.GetEntryAssembly();
            var serviceName = assembly?.GetName().Name;
            var version = assembly?.GetName().Version;

            Log.Information("Starting service {ServiceName}, version {Version}", serviceName, version);
            Log.Information("Using config file: {ConfigPath}", configPath);

            var builder = Host.CreateDefaultBuilder(args)
               .ConfigureAppConfiguration((hostContext, config) =>
               {
                   // configPath is authoritative; env vars still override (e.g. PostgreSQL__Password)
                   config.Sources.Clear();
                   config.AddJsonFile(configPath, optional: false, reloadOnChange: true);
                   config.AddEnvironmentVariables();

                   // Azure only: set KeyVault:Uri to load secrets; secret "PostgreSQL--Password" overrides PostgreSQL:Password
                   var bootConfig = config.Build();
                   var keyVaultUri = bootConfig["KeyVault:Uri"];
                   if (!string.IsNullOrWhiteSpace(keyVaultUri))
                   {
                       // ClientId = user-assigned managed identity; empty falls back to AZURE_CLIENT_ID env var or system-assigned identity
                       var credentialOptions = new DefaultAzureCredentialOptions();
                       var clientId = bootConfig["KeyVault:ClientId"];
                       if (!string.IsNullOrWhiteSpace(clientId))
                           credentialOptions.ManagedIdentityClientId = clientId;

                       config.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential(credentialOptions));
                   }
               })
               .UseSerilog()
               .UseConsoleLifetime()
               .ConfigureServices((hostContext, services) =>
               {
                   // Bind settings sections
                   services.Configure<ApiSettings>(hostContext.Configuration.GetSection("ApiSettings"));

                   // Infrastructure clients (AppDbContext is scoped: it tracks loaded rows and is not thread-safe)
                   services.AddDbContext<AppDbContext>(options =>
                       options.UseSqlServer(hostContext.Configuration.GetConnectionString("Default")));
                   services.AddTransient<IDatabaseService, DatabaseService>();

                   // Business services: transient, resolved by the worker through a scope
                   services.AddHttpClient<IAuthService, AuthService>(ConfigureApiClient);
                   services.AddHttpClient<IPlatformWellApiService, PlatformWellApiService>(ConfigureApiClient);
                   services.AddTransient<ISyncService, SyncService>();

                   // Workers
                   services.AddHostedService(provider =>
                       ActivatorUtilities.CreateInstance<SyncWorker>(provider));

                   static void ConfigureApiClient(IServiceProvider provider, HttpClient client)
                   {
                       var settings = provider.GetRequiredService<IOptions<ApiSettings>>().Value;
                       client.BaseAddress = new Uri(settings.BaseUrl);
                       client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
                   }
               });

            if (!System.Diagnostics.Debugger.IsAttached && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                builder.UseWindowsService();
            }

            var host = builder.Build();

            // A worker that throws stops the host, but Run() still returns normally; keep the workers to check afterwards.
            // SyncWorker logs its own errors instead of throwing, so its ExitCode is checked too.
            var workers = host.Services.GetServices<IHostedService>().OfType<BackgroundService>().ToList();
            string FailedWorkers() => string.Join(", ", workers
                .Where(w => w.ExecuteTask?.IsFaulted == true || w is SyncWorker { ExitCode: not 0 })
                .Select(w => w.GetType().Name));

            // Windows service: the service reports "stopped" with exit code 0 before Run() returns, so Windows recovery
            // never sees the failure. Exit here instead: workers have already stopped cleanly, "stopped" is not reported yet.
            // Windows service only: elsewhere Main returns 1 below, after the full shutdown that also closes connections cleanly.
            if (WindowsServiceHelpers.IsWindowsService())
            {
                host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(() =>
                {
                    var failed = FailedWorkers();
                    if (failed.Length == 0)
                        return;

                    Log.Fatal("Windows service stopping because worker(s) failed: {Workers}", failed);
                    Log.CloseAndFlush();
                    Environment.Exit(1);
                });
            }

            host.Run();

            var failedWorkers = FailedWorkers();
            if (failedWorkers.Length > 0)
            {
                Log.Fatal("Service stopped because worker(s) failed: {Workers}", failedWorkers);
                return 1;
            }
            return 0;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Application failed to start correctly.");
            // Non-zero so Docker and Azure see the failure
            return 1;
        }
        finally
        {
            Log.CloseAndFlush(); // Always flush Serilog
        }
    }
}
