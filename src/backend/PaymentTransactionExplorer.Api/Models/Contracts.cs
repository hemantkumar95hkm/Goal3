namespace PaymentTransactionExplorer.Api.Models;

/// <summary>Request body accepted by the natural-language ask endpoint.</summary>
public sealed record AskRequest(string Question);

/// <summary>Structured query filters accepted by the REST transaction endpoint.</summary>
public sealed record PaymentTransactionQueryRequest(
    DateTime? StartDate,
    DateTime? EndDate,
    string? TransactionType,
    string? TransactionSubType,
    string? TaxJurisdiction,
    string? TaxType,
    string? Status,
    string? Currency,
    string GroupBy = "TaxJurisdiction",
    string AmountField = "GrossAmount",
    string Aggregation = "Sum",
    decimal? MinGrossAmount = null,
    decimal? MaxGrossAmount = null,
    int Limit = 20);

/// <summary>One fictional transaction returned by the read-only query.</summary>
public sealed record PaymentTransaction(
    string TransactionId,
    DateTime TransactionDate,
    string TransactionType,
    string TransactionSubType,
    string TaxJurisdiction,
    string TaxType,
    string TaxPeriod,
    string Currency,
    decimal GrossAmount,
    decimal TaxAmount,
    decimal NetAmount,
    string Status,
    DateTime? SettlementDate,
    string Reference);

/// <summary>A group label, number of matching rows, and optional aggregate value.</summary>
public sealed record TransactionGroup(string Label, int TransactionCount, decimal? Value);

/// <summary>
/// Query metadata, full-match aggregates, and a capped page of matching transaction details.
/// </summary>
public sealed record PaymentTransactionQueryResult(
    DateTime StartDate,
    DateTime EndDate,
    string Currency,
    string AmountField,
    string Aggregation,
    string GroupBy,
    int TotalMatched,
    decimal? TotalValue,
    IReadOnlyList<TransactionGroup> Groups,
    IReadOnlyList<PaymentTransaction> Transactions,
    bool TransactionsTruncated);

/// <summary>Supported dimension values and aggregate options exposed to clients and the intent interpreter.</summary>
public sealed record TransactionDimensions(
    IReadOnlyList<string> TransactionTypes,
    IReadOnlyList<string> TransactionSubTypes,
    IReadOnlyList<string> TaxJurisdictions,
    IReadOnlyList<string> TaxTypes,
    IReadOnlyList<string> Statuses,
    IReadOnlyList<string> Currencies,
    IReadOnlyList<string> GroupByFields,
    IReadOnlyList<string> AmountFields,
    IReadOnlyList<string> Aggregations);

/// <summary>Natural-language response including result data and assumptions visible to the caller.</summary>
public sealed record AskResponse(
    string Question,
    string Summary,
    string Intent,
    PaymentTransactionQueryResult? Result,
    TransactionDimensions? Dimensions,
    IReadOnlyList<string> ToolsCalled,
    IReadOnlyList<string> Assumptions,
    bool IsSimulatedData);

/// <summary>Successful tool-call counts for the rolling 30-day reporting window.</summary>
public sealed record UsageSummary(
    int TotalCallsLast30Days,
    int ActiveDaysLast30Days,
    int DistinctToolsLast30Days,
    int DistinctQueryScopesLast30Days,
    IReadOnlyList<ToolUsageCount> CallsByTool);

/// <summary>Successful invocation count for one tool.</summary>
public sealed record ToolUsageCount(string ToolName, int Calls);

/// <summary>Public name and description of an operation exposed by this service.</summary>
public sealed record ToolDescriptor(string Name, string? Description);

/// <summary>
/// Structured fields requested by the language model. These values remain untrusted until
/// normalized and validated by the application layer.
/// </summary>
public sealed record PaymentTransactionIntent(
    string Intent,
    string TransactionType,
    string TransactionSubType,
    string TaxJurisdiction,
    string TaxType,
    string Status,
    string Currency,
    string StartDate,
    string EndDate,
    int RangeDays,
    string GroupBy,
    string AmountField,
    string Aggregation,
    decimal? MinGrossAmount,
    decimal? MaxGrossAmount,
    int Limit);
