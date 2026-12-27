using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using Chess.Engine;
using Chess.Web.Games;

namespace Chess.Web.Tests;

public class GameApiTests(ChessApp app) : IClassFixture<ChessApp>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Player NewPlayer() => new(app.CreateClient());

    private async Task<(Player White, Player Black)> TwoFriendsAsync()
    {
        Player white = NewPlayer(), black = NewPlayer();
        SeatView seat = await white.CreateAsync(new { opponent = "friend", color = "white" });
        Assert.Equal(Color.White, seat.Color);
        Assert.True(seat.Game.WaitingForFriend);
        Assert.Equal(Color.Black, (await black.JoinAsync(seat.Game.Id)).Color);
        return (white, black);
    }

    private static async Task<GameView> OkAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GameView>(ChessApp.Json, Cancel))!;
    }

    private static async Task RefusedAsync(HttpStatusCode expected, string detail, HttpResponseMessage response)
    {
        Assert.Equal(expected, response.StatusCode);
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Contains(detail, problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Two_people_play_to_checkmate()
    {
        (Player white, Player black) = await TwoFriendsAsync();
        await OkAsync(await white.MoveAsync("f2f3", 0));
        await OkAsync(await black.MoveAsync("e7e5", 1));
        await OkAsync(await white.MoveAsync("g2g4", 2));
        GameView end = await OkAsync(await black.MoveAsync("d8h4", 3));

        Assert.Equal(GameStatus.Checkmate, end.Status);
        Assert.Equal("0-1", end.Result);
        Assert.Equal("Qh4#", end.Moves[^1].San);
        Assert.Equal(5, end.Positions.Count);
        Assert.Empty(end.LegalMoves);
        await RefusedAsync(HttpStatusCode.Conflict, "over", await white.MoveAsync("a2a3", 4));

        string pgn = await app.CreateClient().GetStringAsync($"/api/games/{end.Id}/pgn", Cancel);
        Assert.Contains("[Result \"0-1\"]", pgn);
        Assert.Contains("1. f3 e5 2. g4 Qh4# 0-1", pgn);
    }

    [Fact]
    public async Task Moves_are_checked_on_the_server()
    {
        (Player white, Player black) = await TwoFriendsAsync();
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "not legal", await white.MoveAsync("e2e5", 0));
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "not legal", await white.MoveAsync("", 0));
        await RefusedAsync(HttpStatusCode.Conflict, "not your turn", await black.MoveAsync("e7e5", 0));
        await RefusedAsync(HttpStatusCode.Conflict, "moved on", await white.MoveAsync("e2e4", 1));

        Player stranger = NewPlayer();
        stranger.GameId = white.GameId;
        await RefusedAsync(HttpStatusCode.Forbidden, "watching", await stranger.MoveAsync("e2e4", 0));
        stranger.Token = "made-up";
        await RefusedAsync(HttpStatusCode.Forbidden, "watching", await stranger.PostAsync("resign"));
        Assert.Empty((await white.StateAsync()).Moves);
    }

    [Fact]
    public async Task A_seat_is_given_away_once()
    {
        Player host = NewPlayer();
        SeatView seat = await host.CreateAsync(new { opponent = "friend", color = "black" });
        await RefusedAsync(HttpStatusCode.Conflict, "already playing", await host.PostAsync("join"));

        Player[] friends = [.. Enumerable.Range(0, 6).Select(_ => NewPlayer())];
        foreach (Player friend in friends) friend.GameId = seat.Game.Id;
        HttpResponseMessage[] answers = await Task.WhenAll(friends.Select(f => f.PostAsync("join")));
        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        Assert.All(answers.Where(a => a.StatusCode != HttpStatusCode.OK), a => Assert.Equal(HttpStatusCode.Conflict, a.StatusCode));
    }

    [Fact]
    public async Task The_same_move_sent_twice_is_played_once()
    {
        (Player white, _) = await TwoFriendsAsync();
        HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => white.MoveAsync("e2e4", 0)));
        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        Assert.Single((await white.StateAsync()).Moves);
    }

    [Fact]
    public async Task Waiting_games_and_friends_have_no_undo_or_hints()
    {
        Player host = NewPlayer();
        await host.CreateAsync(new { opponent = "friend", color = "white" });
        await RefusedAsync(HttpStatusCode.Conflict, "not joined", await host.MoveAsync("e2e4", 0));
        await RefusedAsync(HttpStatusCode.Conflict, "two people", await host.PostAsync("undo"));
        await RefusedAsync(HttpStatusCode.Conflict, "two people", await host.PostAsync("hint"));
    }

    [Fact]
    public async Task The_computer_answers_and_lets_you_take_back()
    {
        Player player = NewPlayer();
        await player.CreateAsync(new { opponent = "computer", level = "medium", color = "white" });
        await RefusedAsync(HttpStatusCode.Conflict, "no move to take back", await player.PostAsync("undo"));

        GameView mine = await OkAsync(await player.MoveAsync("e2e4", 0));
        Assert.Single(mine.Moves);
        GameView answered = await player.UntilAsync(g => g.Moves.Count == 2);
        Assert.Equal(Color.White, answered.Turn);

        HttpResponseMessage hint = await player.PostAsync("hint");
        Assert.Contains((await hint.Content.ReadFromJsonAsync<HintView>(ChessApp.Json, Cancel))!.Move, answered.LegalMoves);
        Assert.Empty((await OkAsync(await player.PostAsync("undo"))).Moves);
    }

    [Fact]
    public async Task The_computer_opens_when_it_has_white()
    {
        Player player = NewPlayer();
        SeatView seat = await player.CreateAsync(new { opponent = "computer", level = "easy", color = "black" });
        Assert.Equal(Color.White, seat.Game.ComputerColor);
        await player.UntilAsync(g => g.Moves.Count == 1);
        await RefusedAsync(HttpStatusCode.Conflict, "no move to take back", await player.PostAsync("undo"));

        GameView resigned = await OkAsync(await player.PostAsync("resign"));
        Assert.Equal((GameStatus.Resigned, "1-0"), (resigned.Status, resigned.Result));
        Assert.Equal("1-0", (await player.StateAsync()).Result); // also after loading it again
    }

    [Fact]
    public async Task Every_change_reaches_the_event_stream()
    {
        (Player white, Player black) = await TwoFriendsAsync();
        using HttpResponseMessage response = await app.CreateClient().GetAsync(
            $"/api/games/{white.GameId}/events", HttpCompletionOption.ResponseHeadersRead, Cancel);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        await using Stream body = await response.Content.ReadAsStreamAsync(Cancel);
        await using IAsyncEnumerator<SseItem<string>> events = SseParser.Create(body).EnumerateAsync(Cancel).GetAsyncEnumerator(Cancel);

        async Task<GameView> NextAsync()
        {
            Assert.True(await events.MoveNextAsync());
            Assert.Equal("game", events.Current.EventType);
            return JsonSerializer.Deserialize<GameView>(events.Current.Data, ChessApp.Json)!;
        }

        Assert.Empty((await NextAsync()).Moves); // the state so far comes first
        await white.MoveAsync("d2d4", 0);
        Assert.Equal("d4", Assert.Single((await NextAsync()).Moves).San);
        await black.PostAsync("resign");
        Assert.Equal("1-0", (await NextAsync()).Result);
    }

    [Theory]
    [InlineData("""{"opponent":"martian"}""")]
    [InlineData("""{"opponent":7}""")]
    [InlineData("""{""")]
    public async Task Malformed_requests_are_the_clients_fault(string body)
    {
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        HttpResponseMessage response = await app.CreateClient().PostAsync("/api/games", content, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_games_and_pages()
    {
        HttpClient http = app.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/games/nope", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/games/nope/events", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/nope", Cancel)).StatusCode);
        Assert.Equal("text/html", (await http.GetAsync("/g/whatever", Cancel)).Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/healthz", Cancel)).StatusCode);
    }

    [Fact]
    public async Task A_token_is_never_part_of_the_public_state()
    {
        (Player white, _) = await TwoFriendsAsync();
        string json = await app.CreateClient().GetStringAsync($"/api/games/{white.GameId}", Cancel);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(StoredGame.HashToken(white.Token!), json);
    }
}
