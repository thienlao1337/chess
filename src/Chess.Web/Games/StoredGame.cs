using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Chess.Engine;
using Chess.Web.Data;

namespace Chess.Web.Games;

/// <summary>A database row together with the game replayed from its moves.</summary>
public sealed class StoredGame
{
    public StoredGame(GameRecord record)
    {
        Record = record;
        foreach (string move in record.Moves.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Game.TryPlay(move, out _)) throw new InvalidDataException($"Game {record.Id}: stored move '{move}' is not legal.");
        }
        if (record.ResignedBy is Color loser) Game.Resign(loser);
    }

    public GameRecord Record { get; }

    public Game Game { get; } = new();

    public Color Turn => Game.Position.SideToMove;

    public bool WaitingForFriend =>
        Record.ComputerColor is null && (Record.WhiteTokenHash is null || Record.BlackTokenHash is null);

    public bool IsComputersTurn => !Game.IsOver && Record.ComputerColor == Turn;

    /// <summary>The colour this token may move, or null for a spectator.</summary>
    public Color? SeatOf(string? token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        byte[] hash = Encoding.ASCII.GetBytes(HashToken(token));
        if (Matches(Record.WhiteTokenHash)) return Color.White;
        return Matches(Record.BlackTokenHash) ? Color.Black : null;

        bool Matches(string? stored) =>
            stored is not null && CryptographicOperations.FixedTimeEquals(hash, Encoding.ASCII.GetBytes(stored));
    }

    public static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Writes the state of <see cref="Game"/> back to the row and counts the version up.</summary>
    public void UpdateRecord(DateTime now)
    {
        Record.Moves = string.Join(' ', Game.Moves.Select(m => m.ToUci()));
        Record.IsOver = Game.IsOver;
        Record.Version++;
        Record.UpdatedAt = now;
    }

    public GameView ToView()
    {
        GameStatus status = Game.Status;
        bool over = status != GameStatus.InProgress;
        return new GameView(
            Record.Id,
            Record.ComputerColor is null ? Opponent.Friend : Opponent.Computer,
            Record.Level,
            Record.ComputerColor,
            WaitingForFriend,
            Turn,
            Game.Position.IsInCheck(),
            status,
            Game.Result,
            [.. Game.Moves.Zip(Game.SanMoves, (move, san) => new MoveView(move.ToUci(), san))],
            [.. Game.EarlierPositions.Append(Game.Position).Select(p => p.ToFen().Split(' ')[0])],
            over ? [] : [.. Game.Position.LegalMoves().Select(m => m.ToUci())],
            Record.Version);
    }

    /// <summary>The game as a PGN file that any chess program opens.</summary>
    public string ToPgn()
    {
        string Name(Color color) => Record.ComputerColor == color ? $"Computer ({Record.Level})" : "Player";
        string date = Record.CreatedAt.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture);
        return $"""
            [Event "Casual game"]
            [Site "?"]
            [Date "{date}"]
            [Round "-"]
            [White "{Name(Color.White)}"]
            [Black "{Name(Color.Black)}"]
            [Result "{Game.Result}"]

            {Game.ToPgnMovetext()}

            """;
    }
}
