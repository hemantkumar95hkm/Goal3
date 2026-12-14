using System.Diagnostics;
using PaymentTransactionExplorer.Api.Data;
using PaymentTransactionExplorer.Api.Models;
using Microsoft.Data.Sqlite;

namespace PaymentTransactionExplorer.Api.Application;

public sealed class PaymentTransactionService(
    IPaymentTransactionRepository transactionRepository,
    IToolUsageRepository usageRepository,
    ILogger<PaymentTransactionService> logger) : IPaymentOperations
{
    /// <summary>
    /// Returns supported query values and records the operation's outcome for local usage reporting.
    /// </summary>
    public async Task<TransactionDimensions> GetDimensionsAsync(CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var succeeded = false;
        try
        {
            var dimensions = await transactionRepository.GetDimensionsAsync(cancellationToken);
            succeeded = true;
            return dimensions;
        }
        finally
        {
            // Keep usage recording in finally so failed operations are visible as well as successful ones.
            await RecordUsageAsync(
                "list_transaction_dimensions",
                null,
                succeeded,
                stopwatch.ElapsedMilliseconds);
        }
    }

    public async Task<PaymentTransactionQueryResult> QueryAsync(
        PaymentTransactionQuery query,
        CancellationToken cancellationToken)
    {
        // Normalize at the shared application boundary so REST, MCP, and AskService callers
        // cannot bypass validation by taking a different route to the repository.
        var normalizedQuery = PaymentQueryValidator.Normalize(query);
        var stopwatch = Stopwatch.StartNew();
        var succeeded = false;
        try
        {
            var result = await transactionRepository.QueryAsync(normalizedQuery, cancellationToken);
            succeeded = true;
            return result;
        }
        finally
        {
            // Store a coarse query scope for usage metrics; never persist the full query or transaction data.
            var scope = normalizedQuery.TransactionType
                ?? normalizedQuery.TransactionSubType
                ?? normalizedQuery.TaxJurisdiction
                ?? normalizedQuery.TaxType
                ?? "all";
            await RecordUsageAsync(
                "query_payment_transactions",
                scope,
                succeeded,
                stopwatch.ElapsedMilliseconds);
        }
    }

    private async Task RecordUsageAsync(string toolName, string? entityKey, bool succeeded, long durationMs)
    {
        // Usage telemetry is secondary to returning query results. Bound its wait time so a slow
        // SQLite write does not indefinitely delay the request.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            await usageRepository.RecordToolUsageAsync(
                toolName,
                entityKey,
                succeeded,
                durationMs,
                timeout.Token);
        }
        catch (SqliteException exception)
        {
            // A telemetry write failure should be observable in logs without replacing the
            // original query result or exception.
            logger.LogWarning(exception, "Could not record payment tool usage for {ToolName}.", toolName);
        }
        catch (OperationCanceledException exception) when (timeout.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Timed out recording payment tool usage for {ToolName}.", toolName);
        }
    }
}
