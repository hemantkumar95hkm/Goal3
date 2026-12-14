using Microsoft.AspNetCore.Mvc;

namespace PaymentTransactionExplorer.Api.Controllers;

/// <summary>Provides root service information and a lightweight health response.</summary>
[ApiController]
public sealed class HealthController : ControllerBase
{
    /// <summary>Describes the service and its primary REST and MCP entry points.</summary>
    [HttpGet("/")]
    public IActionResult Root() => Ok(new { name = "Payment Transaction Assistant", status = "ready", api = "/api", mcp = "/mcp" });

    /// <summary>Confirms that the HTTP application is responding.</summary>
    [HttpGet("api/health")]
    public IActionResult Health() => Ok(new { status = "ok" });
}
