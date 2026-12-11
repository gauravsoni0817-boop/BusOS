using Microsoft.AspNetCore.Mvc;
using BusOS.Contracts;

namespace BusOS.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class HealthController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(HealthStatus), StatusCodes.Status200OK)]
    public ActionResult<HealthStatus> Get()
    {
        return Ok(new HealthStatus(
            "healthy",
            "BusOS API",
            Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production",
            DateTimeOffset.UtcNow));
    }
}
