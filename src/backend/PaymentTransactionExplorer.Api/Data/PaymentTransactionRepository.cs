using System.Globalization;
using PaymentTransactionExplorer.Api.Application;
using PaymentTransactionExplorer.Api.Models;

namespace PaymentTransactionExplorer.Api.Data;

/// <summary>
/// Executes the application's validated, read-only transaction queries against SQLite.
/// </summary>
public sealed class PaymentTransactionRepository(SqliteConnectionFactory connectionFactory)
    : IPaymentTransactionRepository
{
    /// <summary>
    /// Builds the dimension catalog from stored values and returns the supported query options.
    /// </summary>
    public async Task<TransactionDimensions> GetDimensionsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        var transactionTypes = await GetDistinctAsync(connection, "TransactionType", cancellationToken);
        var transactionSubTypes = await GetDistinctAsync(connection, "TransactionSubType", cancellationToken);
        var jurisdictions = await GetDistinctAsync(connection, "TaxJurisdiction", cancellationToken);
        var taxTypes = await GetDistinctAsync(connection, "TaxType", cancellationToken);
        var statuses = await GetDistinctAsync(connection, "Status", cancellationToken);
        var currencies = await GetDistinctAsync(connection, "Currency", cancellationToken);

        return new TransactionDimensions(
            transactionTypes,
            transactionSubTypes,
            jurisdictions,
            taxTypes,
            statuses,
            currencies,
            ["None", "TransactionType", "TransactionSubType", "TaxJurisdiction", "TaxType", "Status", "TaxPeriod", "Currency"],
            ["GrossAmount", "TaxAmount", "NetAmount", "TransactionCount"],
            ["Sum", "Average", "Count"]);
    }

    public async Task<PaymentTransactionQueryResult> QueryAsync(
        PaymentTransactionQuery rawQuery,
        CancellationToken cancellationToken = default)
    {
        // Normalize defensively at the persistence boundary as well. This protects the SQL-building
        // code if it is ever called without going through PaymentTransactionService.
        var query = PaymentQueryValidator.Normalize(rawQuery);
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);

        // These SQL fragments are selected only from validated canonical values. They are expressions,
        // not user text; every actual filter value is bound as a SQL parameter below.
        var amountColumn = query.AmountField switch
        {
            "GrossAmount" => "GrossAmountCents",
            "TaxAmount" => "TaxAmountCents",
            "NetAmount" => "NetAmountCents",
            _ => "1"
        };
        var aggregateExpression = query.Aggregation switch
        {
            "Count" => "COUNT(*)",
            "Average" => $"AVG({amountColumn}) / 100.0",
            _ => $"{(query.AmountField == "TransactionCount" ? "COUNT(*)" : $"SUM({amountColumn}) / 100.0")}"
        };
        var groupColumn = GetGroupExpression(query.GroupBy);

        // Keep currency explicit on every query. Gross amount bounds are filters on transaction
        // gross value, regardless of which amount field is being summarized.
        var where = """
            TransactionDate >= @startDate AND TransactionDate <= @endDate
            AND Currency = @currency
            AND (@transactionType IS NULL OR TransactionType = @transactionType)
            AND (@transactionSubType IS NULL OR TransactionSubType = @transactionSubType)
            AND (@jurisdiction IS NULL OR TaxJurisdiction = @jurisdiction)
            AND (@taxType IS NULL OR TaxType = @taxType)
            AND (@status IS NULL OR Status = @status)
            AND (@minGross IS NULL OR GrossAmountCents >= @minGross)
            AND (@maxGross IS NULL OR GrossAmountCents <= @maxGross)
            """;

        // Compute overall counts/totals separately from limited detail rows so the summary always
        // describes every match, even when only a small sample of records is returned.
        await using var totalCommand = connection.CreateCommand();
        totalCommand.CommandText = $"SELECT COUNT(*), {aggregateExpression} FROM PaymentTransactions WHERE {where};";
        AddQueryParameters(totalCommand, query);
        await using var totalReader = await totalCommand.ExecuteReaderAsync(cancellationToken);
        await totalReader.ReadAsync(cancellationToken);
        var totalMatched = totalReader.GetInt32(0);
        var totalValue = ReadNullableDecimal(totalReader, 1, query.Aggregation == "Count" || query.AmountField == "TransactionCount");
        await totalReader.CloseAsync();

        // Group rows are ordered by aggregate value and capped by Limit; the UI can present the
        // most significant groups without returning an unbounded result.
        var groups = new List<TransactionGroup>();
        await using (var groupsCommand = connection.CreateCommand())
        {
            groupsCommand.CommandText = $"""
                SELECT {groupColumn}, COUNT(*), {aggregateExpression}
                FROM PaymentTransactions
                WHERE {where}
                GROUP BY {groupColumn}
                ORDER BY 3 DESC
                LIMIT @limit;
                """;
            AddQueryParameters(groupsCommand, query);
            groupsCommand.Parameters.AddWithValue("@limit", query.Limit);
            await using var reader = await groupsCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                groups.Add(new TransactionGroup(
                    reader.GetString(0),
                    reader.GetInt32(1),
                    ReadNullableDecimal(reader, 2, query.Aggregation == "Count" || query.AmountField == "TransactionCount")));
            }
        }

        // Detail records use the same filters but are ordered newest first and independently capped.
        var transactions = new List<PaymentTransaction>();
        await using (var transactionsCommand = connection.CreateCommand())
        {
            transactionsCommand.CommandText = $"""
                SELECT TransactionId, TransactionDate, TransactionType, TransactionSubType,
                    TaxJurisdiction, TaxType, TaxPeriod, Currency, GrossAmountCents,
                    TaxAmountCents, NetAmountCents, Status, SettlementDate, Reference
                FROM PaymentTransactions
                WHERE {where}
                ORDER BY TransactionDate DESC, TransactionId
                LIMIT @limit;
                """;
            AddQueryParameters(transactionsCommand, query);
            transactionsCommand.Parameters.AddWithValue("@limit", query.Limit);
            await using var reader = await transactionsCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                transactions.Add(new PaymentTransaction(
                    reader.GetString(0),
                    ParseDate(reader.GetString(1)),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetString(6),
                    reader.GetString(7),
                    FromCents(reader.GetInt64(8)),
                    FromCents(reader.GetInt64(9)),
                    FromCents(reader.GetInt64(10)),
                    reader.GetString(11),
                    reader.IsDBNull(12) ? null : ParseDate(reader.GetString(12)),
                    reader.GetString(13)));
            }
        }

        return new PaymentTransactionQueryResult(
            query.StartDate,
            query.EndDate,
            query.Currency,
            query.AmountField,
            query.Aggregation,
            query.GroupBy,
            totalMatched,
            totalValue,
            groups,
            transactions,
            // This flag describes detail truncation, not whether grouped aggregates were truncated.
            totalMatched > transactions.Count);
    }

    /// <summary>Reads unique values for a hard-coded set of dimension columns.</summary>
    /// <remarks>The column name is interpolated into SQL, so it must pass this allowlist.</remarks>
    private static async Task<IReadOnlyList<string>> GetDistinctAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        string column,
        CancellationToken cancellationToken)
    {
        var allowedColumn = column switch
        {
            "TransactionType" or "TransactionSubType" or "TaxJurisdiction" or
                "TaxType" or "Status" or "Currency" => column,
            _ => throw new ArgumentOutOfRangeException(nameof(column))
        };

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT DISTINCT {allowedColumn} FROM PaymentTransactions ORDER BY {allowedColumn};";
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    /// <summary>
    /// Translates one or two validated dimensions into a SQLite grouping expression.
    /// </summary>
    /// <remarks>
    /// SQL identifiers cannot be supplied as normal parameters; restricting each identifier to
    /// this allowlist prevents query input from becoming executable SQL.
    /// </remarks>
    private static string GetGroupExpression(string groupBy)
    {
        if (groupBy == "None") return "'All transactions'";
        var allowedColumns = new HashSet<string>(StringComparer.Ordinal)
        {
            "TransactionType", "TransactionSubType", "TaxJurisdiction",
            "TaxType", "Status", "TaxPeriod", "Currency"
        };
        var columns = groupBy.Split(',', StringSplitOptions.TrimEntries);
        if (columns.Length is < 1 or > 2 || columns.Any(column => !allowedColumns.Contains(column)))
        {
            throw new ArgumentException("GroupBy contains an unsupported transaction dimension.", nameof(groupBy));
        }

        return columns.Length == 1
            ? columns[0]
            : $"{columns[0]} || ' / ' || {columns[1]}";
    }

    /// <summary>Binds all user-controlled filter values as parameters on a query command.</summary>
    private static void AddQueryParameters(
        Microsoft.Data.Sqlite.SqliteCommand command,
        PaymentTransactionQuery query)
    {
        command.Parameters.AddWithValue("@startDate", query.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@endDate", query.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@currency", query.Currency);
        command.Parameters.AddWithValue("@transactionType", DbValue(query.TransactionType));
        command.Parameters.AddWithValue("@transactionSubType", DbValue(query.TransactionSubType));
        command.Parameters.AddWithValue("@jurisdiction", DbValue(query.TaxJurisdiction));
        command.Parameters.AddWithValue("@taxType", DbValue(query.TaxType));
        command.Parameters.AddWithValue("@status", DbValue(query.Status));
        command.Parameters.AddWithValue("@minGross", DbValue(ToCents(query.MinGrossAmount)));
        command.Parameters.AddWithValue("@maxGross", DbValue(ToCents(query.MaxGrossAmount)));
    }

    // SQLite treats DBNull as SQL NULL, which activates the corresponding optional-filter clause.
    private static object DbValue(object? value) => value ?? DBNull.Value;

    // Store and compare currency amounts as integer cents to avoid binary floating-point rounding.
    private static long? ToCents(decimal? amount)
        => amount.HasValue ? decimal.ToInt64(decimal.Round(amount.Value * 100, 0, MidpointRounding.AwayFromZero)) : null;

    // Convert persisted cents back to the public decimal currency-unit representation.
    private static decimal FromCents(long cents) => cents / 100m;

    private static decimal? ReadNullableDecimal(
        Microsoft.Data.Sqlite.SqliteDataReader reader,
        int ordinal,
        bool isCount)
    {
        if (reader.IsDBNull(ordinal)) return null;
        var value = reader.GetValue(ordinal);
        // Counts should remain whole-number values; financial aggregates are rounded to the
        // currency's two-decimal precision before being returned.
        return isCount
            ? Convert.ToDecimal(value, CultureInfo.InvariantCulture)
            : decimal.Round(Convert.ToDecimal(value, CultureInfo.InvariantCulture), 2, MidpointRounding.AwayFromZero);
    }

    // Dates are persisted as ISO calendar dates, so exact parsing avoids culture-specific behavior.
    private static DateTime ParseDate(string value)
        => DateTime.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
