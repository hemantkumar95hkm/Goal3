using PaymentTransactionExplorer.Api.Data;
using Microsoft.AspNetCore.Mvc;

namespace PaymentTransactionExplorer.Api.Controllers;

/// <summary>Exposes read-only usage summaries for successful local tool operations.</summary>
[ApiController]
[Route("api")]
public sealed class UsageController(IToolUsageRepository usageRepository) : ControllerBase
{
    /// <summary>Returns the rolling 30-day usage summary.</summary>
    [HttpGet("usage")]
    public async Task<IActionResult> Usage(CancellationToken cancellationToken)
        => Ok(await usageRepository.GetUsageSummaryAsync(cancellationToken));
}
