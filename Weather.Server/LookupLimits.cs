using Microsoft.AspNetCore.Mvc;
using Weather.Core.Station;

namespace Weather.Server;

/// <summary>
/// Applies <see cref="LookupLimiter"/> to the API. Which requests count, and the answer's wording, are decided in
/// Core (`CheckRequest`, `LimitRefusal`), where they're tested; this only passes the request in and writes the
/// 429. Clients are told apart by IP address (an IPv6 /64), so the site must not sit behind a proxy that hides them.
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
            var query = request.Query.SelectMany(pair => pair.Value.Select(value => KeyValuePair.Create(pair.Key, value)));
            var refusal = limiter.CheckRequest(LookupLimiter.ClientKey(context.Connection.RemoteIpAddress), request.Path.Value ?? "", query);
            if (refusal is null)
            {
                await next(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = refusal.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails { Status = StatusCodes.Status429TooManyRequests, Title = "Too many requests", Detail = refusal.Detail },
                options: null,
                contentType: "application/problem+json");
        });
}
