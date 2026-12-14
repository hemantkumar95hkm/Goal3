using Microsoft.Data.Sqlite;

namespace PaymentTransactionExplorer.Api.Data;

/// <summary>Centralizes SQLite path resolution and connection creation for repository classes.</summary>
public sealed class SqliteConnectionFactory(IConfiguration configuration)
{
    private readonly string _connectionString = CreateConnectionString(configuration);

    public async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            // OpenAsync may fail after allocating the native connection handle; dispose it before
            // allowing the original exception to propagate.
            await connection.DisposeAsync();
            throw;
        }
    }

    private static string CreateConnectionString(IConfiguration configuration)
    {
        var configuredPath = configuration["Database:Path"] ?? "Data/payment-transactions.db";
        // Relative paths are anchored to the application output directory so launch working
        // directory differences do not create multiple databases in unexpected locations.
        var databasePath = Path.IsPathRooted(configuredPath)
            ? configuredPath
            : Path.Combine(AppContext.BaseDirectory, configuredPath);
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        return new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
    }
}
