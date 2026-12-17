using Dapper;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;
using System.Data.Common;
using AemPlatformWellSync.Configs;
using AemPlatformWellSync.Interfaces;

namespace AemPlatformWellSync.Providers;

public class OracleService : IOracleService
{
    private readonly ILogger<OracleService> _logger;
    private readonly string _connectionString;

    public OracleService(
        IOptions<OracleSettings> options,
        ILogger<OracleService> logger)
    {
        _logger = logger;
        _connectionString = BuildConnectionString(options.Value);
    }

    private static string BuildConnectionString(OracleSettings settings)
    {
        var protocol = settings.UseTcps ? "TCPS" : "TCP";

        // Easy Connect descriptor built manually so we don't depend on a tnsnames.ora file
        var dataSource =
            $"(DESCRIPTION=(ADDRESS=(PROTOCOL={protocol})(HOST={settings.Host})(PORT={settings.Port}))" +
            $"(CONNECT_DATA=(SERVICE_NAME={settings.ServiceName})))";

        var builder = new OracleConnectionStringBuilder
        {
            DataSource = dataSource,
            UserID = settings.Username,
            Password = settings.Password,

            Pooling = true,
            MinPoolSize = 0,
            MaxPoolSize = 10
        };

        return builder.ConnectionString;
    }

    // Oracle binds parameters by POSITION unless BindByName is set on every command.
    // Dapper always creates named parameters, so we force it here rather than at every call site.
    private sealed class BindByNameOracleConnection : OracleConnection
    {
        public BindByNameOracleConnection(string connectionString) : base(connectionString) { }

        protected override DbCommand CreateDbCommand()
        {
            var command = (OracleCommand)base.CreateDbCommand();
            command.BindByName = true;
            return command;
        }
    }

    // Schema = connecting user in Oracle, so opening the connection is all we need.
    private async Task<OracleConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var conn = new BindByNameOracleConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        return conn;
    }

    // Health check connection
    public async Task<bool> CheckConnectionAsync(CancellationToken cancellationToken)
    {
        var parser = new OracleConnectionStringBuilder(_connectionString);
        string safeLogInfo = $"{parser.DataSource} (User/Schema: {parser.UserID})";

        try
        {
            await using var conn = await OpenConnectionAsync(cancellationToken);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM DUAL";
            await cmd.ExecuteScalarAsync(cancellationToken);

            _logger.LogInformation("Oracle health check passed. Connected to: {DatabaseInfo}", safeLogInfo);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database health check failed.");
            return false;
        }
    }

    // Querying (Data returning)
    public async Task<IEnumerable<T>> QueryAsync<T>(
        string sql,
        object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var conn = await OpenConnectionAsync(cancellationToken);

            var command = new CommandDefinition(sql, parameters, cancellationToken: cancellationToken);
            return await conn.QueryAsync<T>(command);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Oracle QueryAsync failed execution.");
            throw;
        }
    }

    // Executing (Commands)
    public async Task<int> ExecuteAsync(
        string sql,
        object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var conn = await OpenConnectionAsync(cancellationToken);

            var command = new CommandDefinition(sql, parameters, cancellationToken: cancellationToken);
            return await conn.ExecuteAsync(command);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Oracle ExecuteAsync failed execution.");
            throw;
        }
    }
}