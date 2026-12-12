using Microsoft.AspNetCore.Mvc;
using Weather.Core.Accuracy;
using Weather.Core.Models;

namespace Weather.Server.Controllers;

[ApiController]
[Route("api/accuracy")]
public class AccuracyController(AccuracyService accuracy) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AccuracyReport>> Get([FromQuery] string? station)
    {
        var report = await accuracy.GetAsync(string.IsNullOrWhiteSpace(station) ? null : station.Trim());
        return report is null
            ? Problem("That isn't a valid station ID.", statusCode: StatusCodes.Status404NotFound)
            : report;
    }
}
