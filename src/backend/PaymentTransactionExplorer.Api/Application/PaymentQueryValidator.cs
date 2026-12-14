namespace PaymentTransactionExplorer.Api.Application;

public static class PaymentQueryValidator
{
    /// <summary>
    /// Validates query limits and canonicalizes user/LLM supplied values before they reach a repository.
    /// </summary>
    /// <remarks>
    /// Returning a normalized copy keeps the caller's input unchanged and ensures every query path
    /// (REST, MCP, or natural-language ask) applies the same rules.
    /// </remarks>
    public static PaymentTransactionQuery Normalize(PaymentTransactionQuery query)
    {
        // Use calendar dates, not times of day: the repository filters inclusive YYYY-MM-DD values.
        if (query.StartDate.Date > query.EndDate.Date ||
            (query.EndDate.Date - query.StartDate.Date).TotalDays > 365)
        {
            throw new ArgumentException("The date range must be ordered and no longer than 365 days.");
        }

        if (query.MinGrossAmount < 0 || query.MaxGrossAmount < 0 ||
            (query.MinGrossAmount.HasValue && query.MaxGrossAmount.HasValue &&
             query.MinGrossAmount > query.MaxGrossAmount))
        {
            throw new ArgumentException("Gross amount bounds must be non-negative and the minimum cannot exceed the maximum.");
        }

        if (query.Limit is < 1 or > 100)
        {
            throw new ArgumentException("Limit must be between 1 and 100.");
        }

        // These values are later used to select SQL expressions, so accept only known dimensions
        // and canonicalize casing here rather than letting arbitrary input reach the data layer.
        var groupBy = NormalizeGroupBy(query.GroupBy);
        var amountField = NormalizeAllowed(query.AmountField, "amountField",
            "GrossAmount", "TaxAmount", "NetAmount", "TransactionCount");
        var aggregation = NormalizeAllowed(query.Aggregation, "aggregation", "Sum", "Average", "Count");
        var currency = NormalizeAllowed(query.Currency, "currency", "USD", "EUR", "GBP", "INR", "CAD", "AUD");

        if (aggregation.Equals("Count", StringComparison.OrdinalIgnoreCase) &&
            !amountField.Equals("TransactionCount", StringComparison.OrdinalIgnoreCase))
        {
            // Count is unambiguously a row count; normalize the field so responses describe that measure.
            amountField = "TransactionCount";
        }

        if (!aggregation.Equals("Count", StringComparison.OrdinalIgnoreCase) &&
            amountField.Equals("TransactionCount", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("TransactionCount can only be used with Count aggregation.");
        }

        return query with
        {
            StartDate = query.StartDate.Date,
            EndDate = query.EndDate.Date,
            TransactionType = CleanFilter(query.TransactionType),
            TransactionSubType = CleanFilter(query.TransactionSubType),
            TaxJurisdiction = CleanFilter(query.TaxJurisdiction),
            TaxType = CleanFilter(query.TaxType),
            Status = CleanFilter(query.Status),
            Currency = currency,
            GroupBy = groupBy,
            AmountField = amountField,
            Aggregation = aggregation
        };
    }

    private static string NormalizeAllowed(string value, string name, params string[] allowed)
    {
        // Comparisons are case-insensitive for usability, while the returned value always matches
        // the canonical spelling used by query expressions and API responses.
        var normalized = allowed.FirstOrDefault(item =>
            item.Equals(value?.Trim(), StringComparison.OrdinalIgnoreCase));
        return normalized ?? throw new ArgumentException($"{name} must be one of: {string.Join(", ", allowed)}.");
    }

    private static string NormalizeGroupBy(string value)
    {
        var allowed = new[]
        {
            "TransactionType", "TransactionSubType", "TaxJurisdiction",
            "TaxType", "Status", "TaxPeriod", "Currency"
        };
        var requested = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (requested.Length == 0 || requested.Length > 2 ||
            (requested.Length > 1 && requested.Any(item => item.Equals("None", StringComparison.OrdinalIgnoreCase))))
        {
            throw new ArgumentException("GroupBy must be None, one transaction dimension, or two transaction dimensions.");
        }

        if (requested.Length == 1 && requested[0].Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            return "None";
        }

        var normalized = requested.Select(item => NormalizeAllowed(item, "groupBy", allowed)).ToArray();
        if (normalized.Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Length)
        {
            throw new ArgumentException("GroupBy dimensions must be unique.");
        }

        // Preserve the requested order because the repository uses it to form readable group labels.
        return string.Join(',', normalized);
    }

    private static string? CleanFilter(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
