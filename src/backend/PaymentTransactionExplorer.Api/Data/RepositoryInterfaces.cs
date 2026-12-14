using PaymentTransactionExplorer.Api.Application;
using PaymentTransactionExplorer.Api.Models;

namespace PaymentTransactionExplorer.Api.Data;

/// <summary>Storage operations for dimensions and filtered transaction summaries/details.</summary>
public interface IPaymentTransactionRepository
{
    Task<TransactionDimensions> GetDimensionsAsync(CancellationToken cancellationToken = default);
    Task<PaymentTransactionQueryResult> QueryAsync(
        PaymentTransactionQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>Storage operations for recording and reading local tool-usage telemetry.</summary>
public interface IToolUsageRepository
{
    Task RecordToolUsageAsync(string toolName, string? entityKey, bool succeeded, long durationMs, CancellationToken cancellationToken = default);
    Task<UsageSummary> GetUsageSummaryAsync(CancellationToken cancellationToken = default);
}
