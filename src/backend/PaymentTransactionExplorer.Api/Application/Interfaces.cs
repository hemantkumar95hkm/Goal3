using PaymentTransactionExplorer.Api.Models;

namespace PaymentTransactionExplorer.Api.Application;

/// <summary>
/// Converts a natural-language question into a structured payment intent using the available dimensions.
/// </summary>
/// <remarks>
/// This boundary keeps the application independent of a particular language model or provider.
/// </remarks>
public interface IIntentInterpreter
{
    Task<PaymentTransactionIntent> InterpretAsync(string question, TransactionDimensions dimensions, CancellationToken cancellationToken);
}

/// <summary>
/// Shared application operations used by both HTTP controllers and MCP tools.
/// </summary>
public interface IPaymentOperations
{
    Task<TransactionDimensions> GetDimensionsAsync(CancellationToken cancellationToken);
    Task<PaymentTransactionQueryResult> QueryAsync(PaymentTransactionQuery query, CancellationToken cancellationToken);
}

/// <summary>
/// Provider-neutral query shape passed from the application layer to payment operations.
/// </summary>
/// <remarks>
/// Date bounds are inclusive calendar dates. Amount bounds filter gross amount even when a different
/// amount field is selected for aggregation; currency is always explicit to prevent mixed-currency totals.
/// </remarks>
public sealed record PaymentTransactionQuery(
    DateTime StartDate,
    DateTime EndDate,
    string? TransactionType,
    string? TransactionSubType,
    string? TaxJurisdiction,
    string? TaxType,
    string? Status,
    string Currency,
    string GroupBy,
    string AmountField,
    string Aggregation,
    decimal? MinGrossAmount,
    decimal? MaxGrossAmount,
    int Limit);

/// <summary>Classifies failures returned by the external intent-interpreter provider.</summary>
public enum IntentProviderFailure
{
    NotConfigured,
    RateLimited,
    Unavailable,
    InvalidResponse
}

/// <summary>
/// Carries a provider failure across the application boundary without coupling it to HTTP status codes.
/// </summary>
public sealed class IntentProviderException(
    IntentProviderFailure failure,
    string message,
    Exception? innerException = null) : Exception(message, innerException)
{
    public IntentProviderFailure Failure { get; } = failure;
}

/// <summary>Classifies invalid or unsupported intent produced while handling a natural-language ask.</summary>
public enum AskFailure
{
    InvalidIntent,
    InvalidQuery
}

/// <summary>Represents an application-level failure while interpreting or validating an ask.</summary>
public sealed class AskException(AskFailure failure, string message) : Exception(message)
{
    public AskFailure Failure { get; } = failure;
}

/// <summary>
/// Central source for tool names/descriptions shared by the API discovery endpoint and MCP tool metadata.
/// </summary>
public static class TransactionToolDefinitions
{
    public const string ListDimensionsDescription =
        "Lists supported transaction types, subtypes, tax jurisdictions, tax types, statuses, currencies, and query fields.";
    public const string QueryTransactionsDescription =
        "Searches fictional payment transactions and returns matching records with optional totals grouped by one or two dimensions.";

    public static IReadOnlyList<ToolDescriptor> All { get; } =
    [
        new("list_transaction_dimensions", ListDimensionsDescription),
        new("query_payment_transactions", QueryTransactionsDescription)
    ];
}
