using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Chess.Web.Games;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace Chess.Web.Tests;

/// <summary>The real application with a database file of its own.</summary>
public sealed class ChessApp : WebApplicationFactory<Program>
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>The database file. Give one to continue where another instance stopped; that one deletes it.</summary>
    public string Database
    {
        get;
        init { field = value; ownsDatabase = false; }
    } = Path.Combine(Path.GetTempPath(), $"chess-{Guid.NewGuid():N}.db");

    public int CreatePerMinute { get; init; } = 1_000;

    private readonly bool ownsDatabase = true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Chess", $"Data Source={Database}");
        builder.UseSetting("RateLimits:CreatePerMinute", CreatePerMinute.ToString());
        builder.UseSetting("RateLimits:PlayPerMinute", "100000");
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (!ownsDatabase) return;
        SqliteConnection.ClearAllPools();
        foreach (string suffix in new[] { "", "-shm", "-wal" }) File.Delete(Database + suffix);
    }
}

/// <summary>A browser as the API sees it: an HTTP client and, once seated, the token of its seat.</summary>
public sealed class Player(HttpClient http)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public string? Token { get; set; }

    public string GameId { get; set; } = "";

    public async Task<SeatView> CreateAsync(object request)
    {
        HttpResponseMessage response = await http.PostAsJsonAsync("/api/games", request, Cancel);
        return await SitDownAsync(response);
    }

    public async Task<SeatView> JoinAsync(string gameId)
    {
        GameId = gameId;
        return await SitDownAsync(await PostAsync("join"));
    }

    public async Task<GameView> StateAsync() =>
        (await http.GetFromJsonAsync<GameView>($"/api/games/{GameId}", ChessApp.Json, Cancel))!;

    public Task<HttpResponseMessage> MoveAsync(string move, int ply) => PostAsync("moves", new { move, ply });

    public async Task<HttpResponseMessage> PostAsync(string action, object? body = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/games/{GameId}/{action}");
        if (Token is not null) request.Headers.Add(GameEndpoints.TokenHeader, Token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await http.SendAsync(request, Cancel);
    }

    /// <summary>Polls until the game looks as expected; for replies the computer sends in its own time.</summary>
    public async Task<GameView> UntilAsync(Func<GameView, bool> expected)
    {
        for (int i = 0; i < 200; i++)
        {
            GameView game = await StateAsync();
            if (expected(game)) return game;
            await Task.Delay(25, Cancel);
        }
        throw new TimeoutException("The game never reached the expected state.");
    }

    private async Task<SeatView> SitDownAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        SeatView seat = (await response.Content.ReadFromJsonAsync<SeatView>(ChessApp.Json, Cancel))!;
        (Token, GameId) = (seat.Token, seat.Game.Id);
        return seat;
    }
}
