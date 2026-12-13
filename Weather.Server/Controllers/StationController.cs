using Microsoft.AspNetCore.Mvc;
using Weather.Core.Locations;
using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Server.Controllers;

[ApiController]
[Route("api")]
public class StationController(StationService stations, StationLookup lookup) : ControllerBase
{
    private const string OpenMeteoSource = "open-meteo";

    [HttpGet("stations")]
    public async Task<ActionResult<IReadOnlyList<StationSummary>>> List(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await stations.GetStationsAsync(cancellationToken));
        }
        catch (StationListUnavailableException exception)
        {
            // Not a shorter list, which a browser would read as its saved station being gone.
            return Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet("stations/lookup")]
    public async Task<ActionResult<StationMatch>> LookUp([FromQuery] string? q, [FromQuery] string? source = null)
    {
        var query = q?.Trim() ?? "";
        if (source == OpenMeteoSource)
        {
            return await LookUpOpenMeteo(query);
        }

        if (!StationLookup.IsValidQuery(query))
        {
            return Problem("Enter a 5-digit ZIP code or a station ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            var match = await lookup.FindAsync(query);
            if (match is not null)
            {
                return match;
            }

            return Problem(
                LocationResolver.IsValidZip(query)
                    ? "No station near that ZIP code has reported in the last hour."
                    : "No station with that ID has reported in the last hour. Station IDs are case sensitive.",
                statusCode: StatusCodes.Status404NotFound);
        }
        catch (StationLookupUnavailableException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet("station")]
    public async Task<ActionResult<StationReport>> Get([FromQuery] string? id)
    {
        var report = await stations.GetReportAsync(string.IsNullOrWhiteSpace(id) ? null : id.Trim());
        return report is null
            ? Problem("That isn't a valid station ID.", statusCode: StatusCodes.Status404NotFound)
            : report;
    }

    [HttpGet("station/history")]
    public async Task<ActionResult<StationWeekHistory>> GetWeek([FromQuery] string? id)
    {
        var history = await stations.GetWeekHistoryAsync(string.IsNullOrWhiteSpace(id) ? null : id.Trim());
        return history is null
            ? Problem("That isn't a valid station ID.", statusCode: StatusCodes.Status404NotFound)
            : history;
    }

    private async Task<ActionResult<StationMatch>> LookUpOpenMeteo(string zip)
    {
        if (!LocationResolver.IsValidZip(zip))
        {
            return Problem("Enter a 5-digit ZIP code.", statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            var match = await lookup.FindOpenMeteoAsync(zip);
            return match is null
                ? Problem("That ZIP code wasn't found.", statusCode: StatusCodes.Status404NotFound)
                : match;
        }
        catch (StationLookupUnavailableException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
