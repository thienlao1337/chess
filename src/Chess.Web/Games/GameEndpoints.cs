using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc;

namespace Chess.Web.Games;

public static class GameEndpoints
{
    public const string TokenHeader = "X-Player-Token";
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(20);

    public static void MapGameEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder games = app.MapGroup("/api/games").AddEndpointFilter(RefusalsToProblems);

        games.MapPost("/", async (NewGameRequest request, GameService service, CancellationToken cancel) =>
        {
            SeatView seat = await service.CreateAsync(request, cancel);
            return TypedResults.Created($"/api/games/{seat.Game.Id}", seat);
        }).RequireRateLimiting(RateLimits.Create);

        games.MapGet("/{id}", async (string id, GameService service, CancellationToken cancel) =>
            TypedResults.Ok((await service.GetAsync(id, cancel)).ToView()));

        games.MapGet("/{id}/pgn", async (string id, GameService service, CancellationToken cancel) =>
            TypedResults.Text((await service.GetAsync(id, cancel)).ToPgn(), "application/x-chess-pgn"));

        games.MapGet("/{id}/events", async (
            string id, GameService service, GameFeed feed, IHostApplicationLifetime lifetime, CancellationToken cancel) =>
        {
            await service.GetAsync(id, cancel); // a 404 is only possible before the stream starts
            return TypedResults.ServerSentEvents(Events(id, service, feed, lifetime.ApplicationStopping, cancel));
        });

        RouteGroupBuilder play = games.MapGroup("/{id}").RequireRateLimiting(RateLimits.Play);
        play.MapPost("/join", async (string id, [FromHeader(Name = TokenHeader)] string? token, GameService service, CancellationToken cancel) =>
            TypedResults.Ok(await service.JoinAsync(id, token, cancel)));
        play.MapPost("/moves", async (
            string id, MoveRequest request, [FromHeader(Name = TokenHeader)] string? token, GameService service, CancellationToken cancel) =>
            TypedResults.Ok(await service.MoveAsync(id, token, request, cancel)));
        play.MapPost("/undo", async (string id, [FromHeader(Name = TokenHeader)] string? token, GameService service, CancellationToken cancel) =>
            TypedResults.Ok(await service.UndoAsync(id, token, cancel)));
        play.MapPost("/resign", async (string id, [FromHeader(Name = TokenHeader)] string? token, GameService service, CancellationToken cancel) =>
            TypedResults.Ok(await service.ResignAsync(id, token, cancel)));
        play.MapPost("/hint", async (string id, [FromHeader(Name = TokenHeader)] string? token, GameService service, CancellationToken cancel) =>
            TypedResults.Ok(await service.HintAsync(id, token, cancel)));
    }

    /// <summary>The current state first, then every new one. Browsers reconnect on their own and start over.</summary>
    private static async IAsyncEnumerable<SseItem<GameView?>> Events(
        string id, GameService service, GameFeed feed, CancellationToken stopping, [EnumeratorCancellation] CancellationToken cancel)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(stopping, cancel);
        using GameFeed.Subscription subscription = feed.Subscribe(id); // before reading, so no change falls in between
        yield return new SseItem<GameView?>((await service.GetAsync(id, cancel)).ToView(), "game");

        while (!ended.IsCancellationRequested)
        {
            GameView? next = null;
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(ended.Token))
            {
                wait.CancelAfter(KeepAlive);
                try
                {
                    next = await subscription.Reader.ReadAsync(wait.Token);
                }
                catch (OperationCanceledException) when (!ended.IsCancellationRequested)
                {
                    // Nothing happened for a while: send a ping so that proxies keep the connection open.
                }
                catch (OperationCanceledException)
                {
                    yield break;
                }
            }
            yield return new SseItem<GameView?>(next, next is null ? "ping" : "game");
        }
    }

    private static async ValueTask<object?> RefusalsToProblems(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (GameRefusedException refusal)
        {
            return TypedResults.Problem(refusal.Message, statusCode: refusal.StatusCode);
        }
    }
}
