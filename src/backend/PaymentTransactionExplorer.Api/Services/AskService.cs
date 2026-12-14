using System.Globalization;
using PaymentTransactionExplorer.Api.Application;
using PaymentTransactionExplorer.Api.Models;

namespace PaymentTransactionExplorer.Api.Services;

/// <summary>
/// Orchestrates the natural-language path from question to a validated, read-only transaction result.
/// </summary>
/// <remarks>
/// The interpreter only proposes a structured intent. All query constraints are applied again by the
/// shared payment operations before repository code executes, so model output is never trusted directly.
/// </remarks>
public sealed class AskService(
    IIntentInterpreter intentInterpreter,
    IPaymentOperations paymentOperations,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Interprets a question, handles dimension/unsupported intents, or executes a validated query.
    /// </summary>
    public async Task<AskResponse> AskAsync(string question, CancellationToken cancellationToken)
    {
        // Give the interpreter current allowed values so it can select supported dimensions rather
        // than inventing transaction types, jurisdictions, currencies, or statuses.
        var dimensions = await paymentOperations.GetDimensionsAsync(cancellationToken);
        var intent = await intentInterpreter.InterpretAsync(question, dimensions, cancellationToken);

        // The provider response is untrusted structured data; reject unknown intent names rather
        // than accidentally treating them as transaction queries.
        if (!new[] { "list_dimensions", "query_transactions", "unsupported" }
            .Contains(intent.Intent, StringComparer.OrdinalIgnoreCase))
        {
            throw new AskException(AskFailure.InvalidIntent, "The interpreted payment request was not supported.");
        }

        if (intent.Intent.Equals("unsupported", StringComparison.OrdinalIgnoreCase))
        {
            // Return a normal explanatory answer without issuing a transaction query.
            return new AskResponse(
                question,
                "I can help search and summarize the synthetic payment transactions in this demo.",
                "unsupported",
                null,
                null,
                ["list_transaction_dimensions"],
                [],
                true);
        }

        if (intent.Intent.Equals("list_dimensions", StringComparison.OrdinalIgnoreCase))
        {
            // Reuse the dimensions already fetched above instead of making a second repository call.
            return new AskResponse(
                question,
                "Here are the transaction fields and values supported by the demo.",
                "list_dimensions",
                null,
                dimensions,
                ["list_transaction_dimensions"],
                [],
                true);
        }

        if (intent.RangeDays is < 1 or > 365 || intent.Limit is < 1 or > 100)
        {
            throw new AskException(AskFailure.InvalidQuery, "The interpreted date range or result limit was invalid.");
        }

        // If the question gives no explicit dates, build an inclusive window ending today.
        // Explicit ranges must provide both endpoints; combining one explicit date with a default
        // endpoint could silently change what the user asked for.
        var startDate = ParseOptionalDate(intent.StartDate);
        var endDate = ParseOptionalDate(intent.EndDate);
        if (!startDate.HasValue && !endDate.HasValue)
        {
            endDate = timeProvider.GetUtcNow().UtcDateTime.Date;
            startDate = endDate.Value.AddDays(-(intent.RangeDays - 1));
        }
        else if (!startDate.HasValue || !endDate.HasValue)
        {
            throw new AskException(AskFailure.InvalidQuery, "Both start and end dates are required when specifying an explicit date range.");
        }

        PaymentTransactionQueryResult result;
        try
        {
            // Apply harmless defaults for omitted optional fields. The operations boundary performs
            // the authoritative allowlist/range validation before calling the repository.
            result = await paymentOperations.QueryAsync(
                new PaymentTransactionQuery(
                    startDate!.Value,
                    endDate!.Value,
                    NullIfEmpty(intent.TransactionType),
                    NullIfEmpty(intent.TransactionSubType),
                    NullIfEmpty(intent.TaxJurisdiction),
                    NullIfEmpty(intent.TaxType),
                    NullIfEmpty(intent.Status),
                    NormalizeOrDefault(intent.Currency, "USD"),
                    NormalizeOrDefault(intent.GroupBy, "TaxJurisdiction"),
                    NormalizeOrDefault(intent.AmountField, "GrossAmount"),
                    NormalizeOrDefault(intent.Aggregation, "Sum"),
                    intent.MinGrossAmount,
                    intent.MaxGrossAmount,
                    intent.Limit),
                cancellationToken);
        }
        catch (ArgumentException exception)
        {
            // Convert query validation failures into an ask-specific failure for the HTTP boundary.
            throw new AskException(AskFailure.InvalidQuery, exception.Message);
        }

        // State material assumptions explicitly: this demo does not perform currency conversion,
        // sign refunds as negative values, or use settlement date for filtering.
        return new AskResponse(
            question,
            BuildSummary(result),
            "query_transactions",
            result,
            null,
            ["list_transaction_dimensions", "query_payment_transactions"],
            [
                $"Amounts are in {result.Currency}; no cross-currency conversion was performed.",
                "Amounts represent positive transaction magnitudes; refunds are not automatically netted against payments.",
                "Date filters use transaction date."
            ],
            true);
    }

    private static string BuildSummary(PaymentTransactionQueryResult result)
    {
        if (result.TotalMatched == 0)
        {
            return $"No transactions matched the selected filters from {result.StartDate:yyyy-MM-dd} through {result.EndDate:yyyy-MM-dd}.";
        }

        var measure = result.Aggregation == "Count"
            ? $"{result.TotalMatched} transactions"
            : $"{result.Currency} {result.TotalValue:N2} {result.Aggregation.ToLowerInvariant()} {result.AmountField}";
        // Group rows are ordered by aggregate value by the repository, so the first row is the
        // largest group and can be used to produce a short natural-language summary.
        var leadingGroup = result.Groups.FirstOrDefault();
        return leadingGroup is null || result.GroupBy == "None"
            ? $"Found {result.TotalMatched} matching transactions with {measure}, from {result.StartDate:yyyy-MM-dd} through {result.EndDate:yyyy-MM-dd}."
            : $"Found {result.TotalMatched} matching transactions with {measure}, grouped by {result.GroupBy}. " +
              $"{leadingGroup.Label} is the highest group ({leadingGroup.TransactionCount} transactions).";
    }

    private static DateTime? ParseOptionalDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        // Require an unambiguous ISO calendar date; culture-specific parsing could interpret
        // values such as 03/04/2025 differently across machines.
        if (!DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
        {
            throw new AskException(AskFailure.InvalidQuery, "Dates must use YYYY-MM-DD.");
        }
        return date.Date;
    }

    private static string NormalizeOrDefault(string? value, string defaultValue)
        => string.IsNullOrWhiteSpace(value) ? defaultValue : value.Trim();

    // Empty values from structured model output mean "no filter"; trim non-empty values before validation.
    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
