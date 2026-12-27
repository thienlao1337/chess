using System.Security.Cryptography;
using Chess.Engine;
using Chess.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Chess.Web.Games;

/// <summary>Everything that can happen to a game. Each change is saved, then published to its viewers.</summary>
public sealed class GameService(
    IDbContextFactory<ChessDbContext> databases, GameFeed feed, ComputerQueue computer, TimeProvider clock)
{
    /// <summary>No look-alikes such as l and 1: people may read a link out loud.</summary>
    private const string IdAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int HintDepth = 6;
    private static readonly TimeSpan HintTime = TimeSpan.FromMilliseconds(400);

    public async Task<SeatView> CreateAsync(NewGameRequest request, CancellationToken cancel)
    {
        Color color = request.Color ?? (Color)RandomNumberGenerator.GetInt32(2);
        bool againstComputer = request.Opponent == Opponent.Computer;
        string token = NewToken();
        string hash = StoredGame.HashToken(token);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        var record = new GameRecord
        {
            Id = RandomNumberGenerator.GetString(IdAlphabet, 10),
            WhiteTokenHash = color == Color.White ? hash : null,
            BlackTokenHash = color == Color.Black ? hash : null,
            ComputerColor = againstComputer ? color.Opposite() : null,
            Level = againstComputer ? request.Level : null,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await using ChessDbContext db = await databases.CreateDbContextAsync(cancel);
        db.Games.Add(record);
        await db.SaveChangesAsync(cancel);

        var game = new StoredGame(record);
        if (game.IsComputersTurn) computer.Enqueue(record.Id);
        return new SeatView(color, token, game.ToView());
    }

    public async Task<StoredGame> GetAsync(string id, CancellationToken cancel)
    {
        await using ChessDbContext db = await databases.CreateDbContextAsync(cancel);
        return await LoadAsync(db, id, cancel);
    }

    /// <summary>Takes the free seat of a game between two people. The first one to open the link gets it.</summary>
    public async Task<SeatView> JoinAsync(string id, string? token, CancellationToken cancel)
    {
        string newToken = NewToken();
        Color color = default;
        GameView view = await ChangeAsync(id, game =>
        {
            if (game.SeatOf(token) is not null) throw GameRefusedException.Conflict("You are already playing in this game.");
            if (!game.WaitingForFriend) throw GameRefusedException.Conflict("Both seats in this game are taken.");
            color = game.Record.WhiteTokenHash is null ? Color.White : Color.Black;
            if (color == Color.White) game.Record.WhiteTokenHash = StoredGame.HashToken(newToken);
            else game.Record.BlackTokenHash = StoredGame.HashToken(newToken);
        }, cancel);
        return new SeatView(color, newToken, view);
    }

    public Task<GameView> MoveAsync(string id, string? token, MoveRequest request, CancellationToken cancel) =>
        ChangeAsync(id, game =>
        {
            Color seat = RequireSeat(game, token);
            RequireRunning(game);
            if (game.WaitingForFriend) throw GameRefusedException.Conflict("Your friend has not joined yet.");
            if (request.Ply != game.Game.Moves.Count) throw GameRefusedException.Conflict("The game has moved on.");
            if (seat != game.Turn) throw GameRefusedException.Conflict("It is not your turn.");
            if (request.Move is not { Length: > 0 and <= 12 } || !game.Game.TryPlay(request.Move, out _))
            {
                throw new GameRefusedException(StatusCodes.Status422UnprocessableEntity, "This move is not legal here.");
            }
        }, cancel);

    /// <summary>Plays the computer's move, unless the game has changed while it was thinking.</summary>
    public Task<GameView> ComputerMoveAsync(string id, Move move, int version, CancellationToken cancel) =>
        ChangeAsync(id, game =>
        {
            if (game.Record.Version != version || !game.IsComputersTurn || !game.Game.TryPlay(move.ToUci(), out _))
            {
                throw GameRefusedException.Conflict("The game has moved on.");
            }
        }, cancel);

    public Task<GameView> ResignAsync(string id, string? token, CancellationToken cancel) =>
        ChangeAsync(id, game =>
        {
            Color seat = RequireSeat(game, token);
            RequireRunning(game);
            game.Record.ResignedBy = seat;
            game.Game.Resign(seat);
        }, cancel);

    /// <summary>Back to the player's previous decision. Only against the computer, which does not mind.</summary>
    public Task<GameView> UndoAsync(string id, string? token, CancellationToken cancel) =>
        ChangeAsync(id, game =>
        {
            Color seat = RequireSeat(game, token);
            if (game.Record.ComputerColor is null) throw GameRefusedException.Conflict("Moves count in a game between two people.");
            if (game.Record.ResignedBy is not null) throw GameRefusedException.Conflict("This game is over.");
            if (game.IsComputersTurn) throw GameRefusedException.Conflict("The computer is thinking.");

            int target = game.Game.Moves.Count - 1;
            if (target % 2 != (int)seat) target--; // even plies are White's turn
            if (target < 0) throw GameRefusedException.Conflict("There is no move to take back.");
            while (game.Game.Moves.Count > target) game.Game.Undo();
        }, cancel);

    /// <summary>The move the engine would play. Only against the computer: between people it would be cheating.</summary>
    public async Task<HintView> HintAsync(string id, string? token, CancellationToken cancel)
    {
        StoredGame game = await GetAsync(id, cancel);
        Color seat = RequireSeat(game, token);
        RequireRunning(game);
        if (game.Record.ComputerColor is null) throw GameRefusedException.Conflict("No hints in a game between two people.");
        if (seat != game.Turn) throw GameRefusedException.Conflict("It is not your turn.");
        var search = new Search(game.Game.Position, game.Game.EarlierPositions);
        SearchResult best = await Task.Run(() => search.Run(HintDepth, HintTime, cancel), cancel);
        return new HintView(best.Move.ToUci());
    }

    /// <summary>Games in which the computer still owes a move, for example after a restart.</summary>
    public async Task<IReadOnlyList<string>> WaitingForComputerAsync(CancellationToken cancel)
    {
        await using ChessDbContext db = await databases.CreateDbContextAsync(cancel);
        List<GameRecord> running = await db.Games.AsNoTracking()
            .Where(g => !g.IsOver && g.ComputerColor != null)
            .ToListAsync(cancel);
        return [.. running.Where(g => new StoredGame(g).IsComputersTurn).Select(g => g.Id)];
    }

    private async Task<GameView> ChangeAsync(string id, Action<StoredGame> change, CancellationToken cancel)
    {
        await using ChessDbContext db = await databases.CreateDbContextAsync(cancel);
        StoredGame game = await LoadAsync(db, id, cancel);
        change(game);
        game.UpdateRecord(clock.GetUtcNow().UtcDateTime);
        try
        {
            await db.SaveChangesAsync(cancel);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw GameRefusedException.Conflict("The game has moved on.");
        }

        GameView view = game.ToView();
        feed.Publish(view);
        if (game.IsComputersTurn) computer.Enqueue(id);
        return view;
    }

    private static async Task<StoredGame> LoadAsync(ChessDbContext db, string id, CancellationToken cancel) =>
        new(await db.Games.FindAsync([id], cancel) ?? throw GameRefusedException.NotFound());

    private static Color RequireSeat(StoredGame game, string? token) =>
        game.SeatOf(token) ?? throw new GameRefusedException(StatusCodes.Status403Forbidden, "You are watching this game, not playing it.");

    private static void RequireRunning(StoredGame game)
    {
        if (game.Game.IsOver) throw GameRefusedException.Conflict("This game is over.");
    }

    private static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
}
