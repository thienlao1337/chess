using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Chess.Web;

/// <summary>Requests per minute and client address. Every game costs a row and every move costs thinking time.</summary>
public sealed class RateLimits
{
    public const string Section = "RateLimits";
    public const string Create = "create";
    public const string Play = "play";

    public int CreatePerMinute { get; init; } = 20;

    public int PlayPerMinute { get; init; } = 120;

    public void Configure(RateLimiterOptions options)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy(Create, context => PerMinute(context, CreatePerMinute));
        options.AddPolicy(Play, context => PerMinute(context, PlayPerMinute));
    }

    private static RateLimitPartition<string> PerMinute(HttpContext context, int permits) =>
        RateLimitPartition.GetSlidingWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permits, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6,
            });
}
