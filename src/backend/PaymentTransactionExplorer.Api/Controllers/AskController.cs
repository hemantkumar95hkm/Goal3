using PaymentTransactionExplorer.Api.Models;
using PaymentTransactionExplorer.Api.Application;
using PaymentTransactionExplorer.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace PaymentTransactionExplorer.Api.Controllers;

/// <summary>HTTP boundary for natural-language transaction questions.</summary>
[ApiController]
[Route("api")]
public sealed class AskController(AskService askService) : ControllerBase
{
    /// <summary>Validates the request shape, delegates orchestration, and maps application/provider failures to HTTP.</summary>
    [HttpPost("ask")]
    public async Task<IActionResult> Ask([FromBody] AskRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
        {
            return BadRequest(new { error = "Question is required." });
        }

        try
        {
            return Ok(await askService.AskAsync(request.Question, cancellationToken));
        }
        catch (IntentProviderException exception)
        {
            // Provider configuration and throttling have distinct client-visible statuses;
            // other provider failures are reported as upstream gateway failures.
            var statusCode = exception.Failure switch
            {
                IntentProviderFailure.NotConfigured => StatusCodes.Status503ServiceUnavailable,
                IntentProviderFailure.RateLimited => StatusCodes.Status429TooManyRequests,
                _ => StatusCodes.Status502BadGateway
            };
            return Problem(title: "Intent provider request failed", detail: exception.Message, statusCode: statusCode);
        }
        catch (AskException exception)
        {
            // Intent/query failures are application-level errors; expose their safe message,
            // not an implementation exception or provider payload.
            return Problem(
                title: "Could not interpret the request",
                detail: exception.Message,
                statusCode: StatusCodes.Status502BadGateway);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (InvalidOperationException)
        {
            return Problem(
                title: "The transaction service could not complete the request.",
                statusCode: StatusCodes.Status502BadGateway);
        }
    }
}
