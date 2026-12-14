using PaymentTransactionExplorer.Api.Models;
using Microsoft.Data.Sqlite;

namespace PaymentTransactionExplorer.Api.Data;

/// <summary>Persists tool-call telemetry and calculates the local rolling usage summary.</summary>
public sealed class ToolUsageRepository(
    SqliteConnectionFactory connectionFactory,
    TimeProvider timeProvider,
    ILogger<ToolUsageRepository> logger) : IToolUsageRepository
{
    public async Task RecordToolUsageAsync(
        string toolName,
        string? entityKey,
        bool succeeded,
        long durationMs,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Store only the tool, a coarse query scope, outcome, duration, and UTC timestamp;
            // transaction rows and full natural-language questions are not usage telemetry.
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO ToolUsage (ToolName, EntityKey, Succeeded, DurationMs, CalledAt)
                VALUES (@tool, @entity, @succeeded, @duration, @calledAt);
                """;
            command.Parameters.AddWithValue("@tool", toolName);
            command.Parameters.AddWithValue("@entity", entityKey is null ? DBNull.Value : entityKey);
            command.Parameters.AddWithValue("@succeeded", succeeded ? 1 : 0);
            command.Parameters.AddWithValue("@duration", durationMs);
            command.Parameters.AddWithValue("@calledAt", timeProvider.GetUtcNow().ToString("O"));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqliteException exception)
        {
            // Telemetry must not turn a successfully completed read-only operation into a failure.
            logger.LogWarning(exception, "Could not record usage for transaction tool {ToolName}.", toolName);
        }
    }

    /// <summary>
    /// Counts successful calls within the last 30 days and breaks them down by tool.
    /// </summary>
    public async Task<UsageSummary> GetUsageSummaryAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        // Timestamps use round-trip ISO format, making lexical comparison valid for the UTC cutoff.
        var cutoff = timeProvider.GetUtcNow().AddDays(-30).ToString("O");

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                COUNT(*),
                -- CalledAt is an ISO timestamp; its first ten characters are the UTC calendar date.
                COUNT(DISTINCT substr(CalledAt, 1, 10)),
                COUNT(DISTINCT ToolName),
                COUNT(DISTINCT EntityKey)
            FROM ToolUsage
            WHERE CalledAt >= @cutoff AND Succeeded = 1;
            """;
        command.Parameters.AddWithValue("@cutoff", cutoff);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var totalCalls = reader.GetInt32(0);
        var activeDays = reader.GetInt32(1);
        var distinctTools = reader.GetInt32(2);
        var distinctQueryScopes = reader.GetInt32(3);
        await reader.CloseAsync();

        // Keep the per-tool breakdown aligned with the same success and rolling-window criteria.
        await using var byToolCommand = connection.CreateCommand();
        byToolCommand.CommandText = """
            SELECT ToolName, COUNT(*)
            FROM ToolUsage
            WHERE CalledAt >= @cutoff AND Succeeded = 1
            GROUP BY ToolName ORDER BY COUNT(*) DESC;
            """;
        byToolCommand.Parameters.AddWithValue("@cutoff", cutoff);
        var callsByTool = new List<ToolUsageCount>();
        await using var toolReader = await byToolCommand.ExecuteReaderAsync(cancellationToken);
        while (await toolReader.ReadAsync(cancellationToken))
        {
            callsByTool.Add(new ToolUsageCount(toolReader.GetString(0), toolReader.GetInt32(1)));
        }

        return new UsageSummary(totalCalls, activeDays, distinctTools, distinctQueryScopes, callsByTool);
    }
}
