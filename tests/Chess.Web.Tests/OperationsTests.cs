using System.Net;
using System.Net.Http.Json;
using Chess.Engine;
using Chess.Web.Data;
using Chess.Web.Games;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Chess.Web.Tests;

public class OperationsTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task After_a_restart_games_go_on_and_the_computer_still_answers()
    {
        await using var before = new ChessApp();
        var player = new Player(before.CreateClient());
        await player.CreateAsync(new { opponent = "computer", level = "medium", color = "white" });

        // The server went down after saving the player's move and before the computer's reply.
        await using (ChessDbContext db = await before.Services
            .GetRequiredService<IDbContextFactory<ChessDbContext>>().CreateDbContextAsync(Cancel))
        {
            GameRecord record = await db.Games.SingleAsync(Cancel);
            record.Moves = "e2e4";
            record.Version++;
            await db.SaveChangesAsync(Cancel);
        }

        await using var after = new ChessApp { Database = before.Database };
        var samePlayer = new Player(after.CreateClient()) { GameId = player.GameId, Token = player.Token };
        GameView game = await samePlayer.UntilAsync(g => g.Moves.Count == 2);
        Assert.Equal(Color.White, game.Turn);
        Assert.Equal(HttpStatusCode.OK, (await samePlayer.MoveAsync("g1f3", 2)).StatusCode);
    }

    [Fact]
    public async Task Creating_games_is_rate_limited()
    {
        await using var app = new ChessApp { CreatePerMinute = 2 };
        HttpClient http = app.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (int i = 0; i < 3; i++)
        {
            statuses.Add((await http.PostAsJsonAsync("/api/games", new { opponent = "friend" }, Cancel)).StatusCode);
        }
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task The_schema_has_no_unmigrated_changes()
    {
        await using var app = new ChessApp();
        await using ChessDbContext db = await app.Services
            .GetRequiredService<IDbContextFactory<ChessDbContext>>().CreateDbContextAsync(Cancel);
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
