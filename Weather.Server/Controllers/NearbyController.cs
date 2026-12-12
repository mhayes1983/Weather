using Microsoft.AspNetCore.Mvc;
using Weather.Core.Models;
using Weather.Core.Nearby;

namespace Weather.Server.Controllers;

/// <summary>Detail near a station that needs only its location: rain in the next hour, outdoor air, aurora and rivers.</summary>
[ApiController]
[Route("api")]
public class NearbyController(
    NowcastService nowcast,
    AirQualityService air,
    AuroraService aurora,
    RiverService rivers) : ControllerBase
{
    [HttpGet("nowcast")]
    public async Task<ActionResult<NowcastReport>> GetNowcast([FromQuery] string? station) =>
        Found(await nowcast.GetAsync(Station(station)));

    [HttpGet("air")]
    public async Task<ActionResult<AirReport>> GetAir([FromQuery] string? station) =>
        Found(await air.GetAsync(Station(station)));

    [HttpGet("aurora")]
    public async Task<ActionResult<AuroraReport>> GetAurora([FromQuery] string? station) =>
        Found(await aurora.GetAsync(Station(station)));

    [HttpGet("rivers")]
    public async Task<ActionResult<RiverReport>> GetRivers([FromQuery] string? station) =>
        Found(await rivers.GetAsync(Station(station)));

    private static string? Station(string? station) => string.IsNullOrWhiteSpace(station) ? null : station.Trim();

    private ActionResult<T> Found<T>(T? report) where T : class =>
        report is null ? Problem("That isn't a valid station ID.", statusCode: StatusCodes.Status404NotFound) : report;
}
