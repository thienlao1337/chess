using System.Text;

namespace Chess.Engine;

/// <summary>Standard Algebraic Notation (SAN), as used in PGN: <c>Nf3</c>, <c>exd5</c>, <c>O-O</c>, <c>e8=Q#</c>.</summary>
public static class Notation
{
    public static string ToSan(Position position, Move move)
    {
        var sb = new StringBuilder();
        Piece piece = position[move.From];

        if ((move.Flags & MoveFlags.CastleKingside) != 0)
        {
            sb.Append("O-O");
        }
        else if ((move.Flags & MoveFlags.CastleQueenside) != 0)
        {
            sb.Append("O-O-O");
        }
        else if (piece.Type == PieceType.Pawn)
        {
            if (move.IsCapture)
            {
                sb.Append((char)('a' + Square.File(move.From))).Append('x');
            }
            sb.Append(Square.Name(move.To));
            if (move.Promotion != PieceType.None)
            {
                sb.Append('=').Append(new Piece(move.Promotion, Color.White).ToFenChar());
            }
        }
        else
        {
            sb.Append(new Piece(piece.Type, Color.White).ToFenChar());
            sb.Append(Disambiguation(position, move, piece));
            if (move.IsCapture)
            {
                sb.Append('x');
            }
            sb.Append(Square.Name(move.To));
        }

        Position after = position.Apply(move);
        if (after.IsInCheck())
        {
            sb.Append(after.LegalMoves().Count == 0 ? '#' : '+');
        }
        return sb.ToString();
    }

    /// <summary>
    /// When two pieces of the same type can reach the same square, SAN adds the file,
    /// the rank, or both of the moving piece — whichever is the first to be unique.
    /// </summary>
    private static string Disambiguation(Position position, Move move, Piece piece)
    {
        var rivals = position.LegalMoves()
            .Where(m => m.To == move.To && m.From != move.From && position[m.From] == piece)
            .Select(m => m.From)
            .ToList();
        if (rivals.Count == 0)
        {
            return "";
        }

        bool fileUnique = rivals.All(sq => Square.File(sq) != Square.File(move.From));
        if (fileUnique)
        {
            return ((char)('a' + Square.File(move.From))).ToString();
        }
        bool rankUnique = rivals.All(sq => Square.Rank(sq) != Square.Rank(move.From));
        if (rankUnique)
        {
            return ((char)('1' + Square.Rank(move.From))).ToString();
        }
        return Square.Name(move.From);
    }

    /// <summary>
    /// Finds the legal move matching user input. Accepts coordinates (<c>e2e4</c>, <c>e2 e4</c>,
    /// <c>e7e8q</c>) and SAN (<c>Nf3</c>, <c>O-O</c>, <c>exd5</c>). Returns null when nothing matches.
    /// </summary>
    public static Move? Parse(Position position, string input)
    {
        string text = input.Trim();
        IReadOnlyList<Move> legal = position.LegalMoves();

        string compact = text.Replace(" ", "").Replace("-", "").ToLowerInvariant();
        if (compact.Length is 4 or 5 && char.IsLetter(compact[0]) && char.IsDigit(compact[1]) && char.IsLetter(compact[2]) && char.IsDigit(compact[3]))
        {
            // Coordinate notation. Without a promotion letter, promote to a queen.
            foreach (Move m in legal)
            {
                string mu = m.ToUci();
                if (mu == compact || (compact.Length == 4 && m.Promotion == PieceType.Queen && mu == compact + "q"))
                {
                    return m;
                }
            }
        }

        string sanInput = Normalize(text);
        foreach (Move m in legal)
        {
            if (Normalize(ToSan(position, m)) == sanInput)
            {
                return m;
            }
        }
        return null;
    }

    private static string Normalize(string san) =>
        san.Replace("+", "").Replace("#", "").Replace("!", "").Replace("?", "").Replace("0", "O").Trim();
}
