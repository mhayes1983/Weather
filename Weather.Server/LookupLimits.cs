using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Weather.Core.Station;

namespace Weather.Server;

/// <summary>
/// Applies <see cref="LookupLimiter"/> to the API: <c>/api/stations/lookup</c> counts every lookup, and any request
/// naming a looked-up station (<c>id</c> or <c>station</c>) counts that station once per window. Over a limit it
/// answers 429 with Retry-After and a problem whose detail the client shows. Clients are told apart by IP address,
/// so the site must not sit behind a proxy that hides them.
/// </summary>
public static class LookupLimits
{
    public static IApplicationBuilder UseLookupLimits(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (!request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                await next(context);
                return;
            }

            var limiter = context.RequestServices.GetRequiredService<LookupLimiter>();
            var client = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var lookup = request.Path.Equals("/api/stations/lookup", StringComparison.OrdinalIgnoreCase);
            var stationId = request.Query["id"].FirstOrDefault() ?? request.Query["station"].FirstOrDefault();
            var wait = lookup ? limiter.CheckLookup(client) : limiter.CheckStation(client, stationId);
            if (wait is not { } retryAfter)
            {
                await next(context);
                return;
            }

            var minutes = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalMinutes));
            var detail = string.Create(
                CultureInfo.InvariantCulture,
                $"{(lookup ? "Too many station lookups" : "Too many new stations")} from this address. Try again in {minutes} minute{(minutes == 1 ? "" : "s")}.");
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails { Status = StatusCodes.Status429TooManyRequests, Title = "Too many requests", Detail = detail },
                options: null,
                contentType: "application/problem+json");
        });
}
