using PaymentTransactionExplorer.Api.Application;
using PaymentTransactionExplorer.Api.Data;
using PaymentTransactionExplorer.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace PaymentTransactionExplorer.Api.Controllers;

/// <summary>REST endpoints for transaction dimensions, structured queries, and tool discovery.</summary>
[ApiController]
[Route("api")]
public sealed class PaymentTransactionsController(IPaymentOperations paymentOperations, TimeProvider timeProvider) : ControllerBase
{
    /// <summary>Returns the public names and descriptions of the MCP operations.</summary>
    [HttpGet("tools")]
    public IActionResult Tools()
        => Ok(TransactionToolDefinitions.All);

    /// <summary>Lists the supported filter values and query fields for the current synthetic dataset.</summary>
    [HttpGet("transactions/dimensions")]
    public async Task<IActionResult> Dimensions(CancellationToken cancellationToken)
        => Ok(await paymentOperations.GetDimensionsAsync(cancellationToken));

    [HttpPost("transactions/query")]
    public async Task<IActionResult> Query(
        [FromBody] PaymentTransactionQueryRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            // Default to the most recent 30 calendar days, inclusive, when callers omit dates.
            // The application layer still validates the resulting range and all query fields.
            var endDate = request.EndDate?.Date ?? timeProvider.GetUtcNow().UtcDateTime.Date;
            var startDate = request.StartDate?.Date ?? endDate.AddDays(-29);
            var query = new PaymentTransactionQuery(
                startDate,
                endDate,
                request.TransactionType,
                request.TransactionSubType,
                request.TaxJurisdiction,
                request.TaxType,
                request.Status,
                request.Currency ?? "USD",
                request.GroupBy,
                request.AmountField,
                request.Aggregation,
                request.MinGrossAmount,
                request.MaxGrossAmount,
                request.Limit);
            return Ok(await paymentOperations.QueryAsync(query, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            // Query validation is represented as an argument error by the shared application boundary.
            return BadRequest(new { error = exception.Message });
        }
    }
}
