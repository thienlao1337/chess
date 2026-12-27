using System.Text;

namespace Chess.Engine;

public enum GameStatus
{
    InProgress,
    Checkmate,
    Stalemate,
    FiftyMoveRule,
    ThreefoldRepetition,
    InsufficientMaterial,
    Resigned,
}

/// <summary>A game: the current position, the move history (for undo and PGN) and the result.</summary>
public sealed class Game
{
    private readonly List<Position> positions = new();
    private readonly List<string> sanMoves = new();
    private readonly List<Move> moves = new();
    private Color? resignedBy;

    public Game(Position? start = null)
    {
        positions.Add(start ?? Position.Start);
    }

    public Position Position => positions[^1];

    /// <summary>Every position before the current one, oldest first.</summary>
    public IEnumerable<Position> EarlierPositions => positions.Take(positions.Count - 1);

    public IReadOnlyList<string> SanMoves => sanMoves;

    public IReadOnlyList<Move> Moves => moves;

    public GameStatus Status
    {
        get
        {
            if (resignedBy is not null) return GameStatus.Resigned;

            Position p = Position;
            if (p.LegalMoves().Count == 0)
            {
                return p.IsInCheck() ? GameStatus.Checkmate : GameStatus.Stalemate;
            }
            if (p.HalfmoveClock >= 100) return GameStatus.FiftyMoveRule;
            if (p.HasInsufficientMaterial()) return GameStatus.InsufficientMaterial;

            string key = p.RepetitionKey();
            if (positions.Count(x => x.RepetitionKey() == key) >= 3) return GameStatus.ThreefoldRepetition;

            return GameStatus.InProgress;
        }
    }

    public bool IsOver => Status != GameStatus.InProgress;

    /// <summary>"1-0", "0-1", "1/2-1/2", or "*" while the game is in progress.</summary>
    public string Result => Status switch
    {
        GameStatus.InProgress => "*",
        GameStatus.Checkmate => Position.SideToMove == Color.White ? "0-1" : "1-0",
        GameStatus.Resigned => resignedBy == Color.White ? "0-1" : "1-0",
        _ => "1/2-1/2",
    };

    /// <summary>Plays a move given in coordinate notation or SAN. Returns false if it is not legal.</summary>
    public bool TryPlay(string input, out string? san)
    {
        san = null;
        if (IsOver)
        {
            return false;
        }
        Move? move = Notation.Parse(Position, input);
        if (move is null)
        {
            return false;
        }
        san = Notation.ToSan(Position, move.Value);
        sanMoves.Add(san);
        moves.Add(move.Value);
        positions.Add(Position.Apply(move.Value));
        return true;
    }

    public bool Undo()
    {
        if (resignedBy is not null)
        {
            resignedBy = null;
            return true;
        }
        if (positions.Count <= 1)
        {
            return false;
        }
        positions.RemoveAt(positions.Count - 1);
        sanMoves.RemoveAt(sanMoves.Count - 1);
        moves.RemoveAt(moves.Count - 1);
        return true;
    }

    /// <summary>Resigns for the side to move, or for the given side: either player may give up at any time.</summary>
    public void Resign(Color? by = null)
    {
        if (!IsOver) resignedBy = by ?? Position.SideToMove;
    }

    /// <summary>The move list in PGN movetext form, e.g. <c>1. e4 e5 2. Nf3 Nc6 *</c>.</summary>
    public string ToPgnMovetext()
    {
        var sb = new StringBuilder();
        Position start = positions[0];
        int moveNumber = start.FullmoveNumber;
        bool whiteToMove = start.SideToMove == Color.White;

        for (int i = 0; i < sanMoves.Count; i++)
        {
            if (whiteToMove)
            {
                sb.Append(moveNumber).Append(". ");
            }
            else if (i == 0)
            {
                sb.Append(moveNumber).Append("... ");
            }
            sb.Append(sanMoves[i]).Append(' ');
            if (!whiteToMove)
            {
                moveNumber++;
            }
            whiteToMove = !whiteToMove;
        }
        sb.Append(Result);
        return sb.ToString();
    }
}
