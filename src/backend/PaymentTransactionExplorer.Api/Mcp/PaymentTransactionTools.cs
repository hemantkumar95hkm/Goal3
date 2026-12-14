using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using PaymentTransactionExplorer.Api.Application;
using PaymentTransactionExplorer.Api.Models;
using ModelContextProtocol.Server;

namespace PaymentTransactionExplorer.Api.Mcp;

/// <summary>
/// MCP protocol adapter for the same payment operations used by REST and natural-language requests.
/// </summary>
[McpServerToolType]
public sealed class PaymentTransactionTools(IPaymentOperations paymentOperations)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Exposes supported dimensions so an MCP client can discover valid query values.</summary>
    [McpServerTool, Description(TransactionToolDefinitions.ListDimensionsDescription)]
    public async Task<string> ListTransactionDimensions(CancellationToken cancellationToken = default)
    {
        var dimensions = await paymentOperations.GetDimensionsAsync(cancellationToken);
        return JsonSerializer.Serialize(dimensions, JsonOptions);
    }

    [McpServerTool, Description(TransactionToolDefinitions.QueryTransactionsDescription)]
    public async Task<string> QueryPaymentTransactions(
        [Description("Start transaction date in YYYY-MM-DD format.")] string startDate,
        [Description("End transaction date in YYYY-MM-DD format.")] string endDate,
        [Description("Payment, Refund, or Adjustment.")] string? transactionType = null,
        [Description("Transaction subtype such as TaxRemittance or Withholding.")] string? transactionSubType = null,
        [Description("Jurisdiction code, for example US-CA or GB.")] string? taxJurisdiction = null,
        [Description("Tax classification such as VAT or SalesTax.")] string? taxType = null,
        [Description("Completed, Pending, Failed, or Reversed.")] string? status = null,
        [Description("ISO currency code. Defaults to USD; values in different currencies are never combined.")] string currency = "USD",
        [Description("One or two comma-separated dimensions to group by, or None.")] string groupBy = "TaxJurisdiction",
        [Description("GrossAmount, TaxAmount, NetAmount, or TransactionCount.")] string amountField = "GrossAmount",
        [Description("Sum, Average, or Count.")] string aggregation = "Sum",
        [Description("Optional lower bound for gross amount.")] decimal? minGrossAmount = null,
        [Description("Optional upper bound for gross amount.")] decimal? maxGrossAmount = null,
        [Description("Maximum groups and transaction rows to return, from 1 to 100.")] int limit = 20,
        CancellationToken cancellationToken = default)
    {
        // MCP arguments are strings; parse the exact documented format before the shared query
        // validation checks range, currency, aggregation, grouping, and amount bounds.
        if (!DateTime.TryParseExact(startDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var start) ||
            !DateTime.TryParseExact(endDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var end))
        {
            throw new ArgumentException("startDate and endDate must use the YYYY-MM-DD format.");
        }

        var result = await paymentOperations.QueryAsync(
            new PaymentTransactionQuery(
                start,
                end,
                transactionType,
                transactionSubType,
                taxJurisdiction,
                taxType,
                status,
                currency,
                groupBy,
                amountField,
                aggregation,
                minGrossAmount,
                maxGrossAmount,
                limit),
            cancellationToken);
        // MCP tool output is text content, so serialize the typed application result as JSON.
        return JsonSerializer.Serialize(result, JsonOptions);
    }
}
