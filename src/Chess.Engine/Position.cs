using System.Globalization;
using System.Text;

namespace Chess.Engine;

/// <summary>
/// An immutable chess position: piece placement, side to move, castling rights,
/// en passant target and move clocks. <see cref="Apply"/> returns a new position.
/// </summary>
public sealed class Position
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private static readonly (int df, int dr)[] KnightSteps =
        { (1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2) };

    private static readonly (int df, int dr)[] KingSteps =
        { (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1) };

    private static readonly (int df, int dr)[] RookDirections = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    private static readonly (int df, int dr)[] BishopDirections = { (1, 1), (1, -1), (-1, 1), (-1, -1) };

    private static readonly PieceType[] PromotionPieces =
        { PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight };

    private readonly Piece[] board;
    private string? repetitionKey; // built on demand, compared often

    private Position(Piece[] board, Color sideToMove, CastlingRights castling, int? enPassant, int halfmoveClock, int fullmoveNumber)
    {
        this.board = board;
        SideToMove = sideToMove;
        Castling = castling;
        EnPassantSquare = enPassant;
        HalfmoveClock = halfmoveClock;
        FullmoveNumber = fullmoveNumber;
    }

    public static Position Start { get; } = FromFen(StartFen);

    public Color SideToMove { get; }

    public CastlingRights Castling { get; }

    /// <summary>The square a pawn passed over on the previous double push, if any.</summary>
    public int? EnPassantSquare { get; }

    public int HalfmoveClock { get; }

    public int FullmoveNumber { get; }

    public Piece this[int square] => board[square];

    public Piece this[string square] => board[Square.Parse(square)];

    // ------------------------------------------------------------------ FEN

    public static Position FromFen(string fen)
    {
        string[] parts = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4)
        {
            throw new FormatException("FEN needs at least 4 fields: placement, side, castling, en passant.");
        }

        var squares = new Piece[64];
        string[] ranks = parts[0].Split('/');
        if (ranks.Length != 8)
        {
            throw new FormatException("FEN placement must have 8 ranks.");
        }

        for (int i = 0; i < 8; i++)
        {
            int rank = 7 - i;
            int file = 0;
            foreach (char c in ranks[i])
            {
                if (char.IsDigit(c))
                {
                    file += c - '0';
                }
                else
                {
                    if (file > 7)
                    {
                        throw new FormatException($"Rank {rank + 1} has more than 8 squares.");
                    }
                    squares[Square.At(file, rank)] = Piece.FromFenChar(c);
                    file++;
                }
            }
            if (file != 8)
            {
                throw new FormatException($"Rank {rank + 1} must describe exactly 8 squares.");
            }
        }

        Color side = parts[1] switch
        {
            "w" => Color.White,
            "b" => Color.Black,
            _ => throw new FormatException("Side to move must be 'w' or 'b'."),
        };

        CastlingRights castling = CastlingRights.None;
        if (parts[2] != "-")
        {
            foreach (char c in parts[2])
            {
                castling |= c switch
                {
                    'K' => CastlingRights.WhiteKingside,
                    'Q' => CastlingRights.WhiteQueenside,
                    'k' => CastlingRights.BlackKingside,
                    'q' => CastlingRights.BlackQueenside,
                    _ => throw new FormatException($"Unknown castling flag '{c}'."),
                };
            }
        }

        int? ep = parts[3] == "-" ? null : Square.Parse(parts[3]);
        if (ep is int epSquare && Square.Rank(epSquare) != (side == Color.White ? 5 : 2))
        {
            throw new FormatException($"En passant square '{parts[3]}' is impossible with {side} to move.");
        }

        int halfmove = parts.Length > 4 ? ParseClock(parts[4], "Halfmove clock", min: 0) : 0;
        int fullmove = parts.Length > 5 ? ParseClock(parts[5], "Fullmove number", min: 1) : 1;

        ValidatePlacement(squares, side);
        castling &= PossibleCastling(squares);

        return new Position(squares, side, castling, ep, halfmove, fullmove);
    }

    private static int ParseClock(string text, string name, int min)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < min)
        {
            throw new FormatException($"{name} must be a whole number of at least {min}, got '{text}'.");
        }
        return value;
    }

    /// <summary>Rejects placements no game can reach, which the move generator is not built for.</summary>
    private static void ValidatePlacement(Piece[] squares, Color side)
    {
        foreach (Color color in new[] { Color.White, Color.Black })
        {
            int kings = squares.Count(p => p.Type == PieceType.King && p.Color == color);
            if (kings != 1)
            {
                throw new FormatException($"{color} must have exactly one king, found {kings}.");
            }
        }

        for (int file = 0; file < 8; file++)
        {
            if (squares[Square.At(file, 0)].Type == PieceType.Pawn || squares[Square.At(file, 7)].Type == PieceType.Pawn)
            {
                throw new FormatException("Pawns cannot stand on the first or last rank.");
            }
        }

        var position = new Position(squares, side, CastlingRights.None, null, 0, 1);
        if (position.IsInCheck(side.Opposite()))
        {
            throw new FormatException($"{side.Opposite()} is in check but it is {side}'s move.");
        }
    }

    /// <summary>Castling rights only survive while the king and that rook are still on their home squares.</summary>
    private static CastlingRights PossibleCastling(Piece[] squares)
    {
        bool Has(string square, PieceType type, Color color) => squares[Square.Parse(square)] == new Piece(type, color);

        CastlingRights possible = CastlingRights.None;
        if (Has("e1", PieceType.King, Color.White))
        {
            if (Has("h1", PieceType.Rook, Color.White)) possible |= CastlingRights.WhiteKingside;
            if (Has("a1", PieceType.Rook, Color.White)) possible |= CastlingRights.WhiteQueenside;
        }
        if (Has("e8", PieceType.King, Color.Black))
        {
            if (Has("h8", PieceType.Rook, Color.Black)) possible |= CastlingRights.BlackKingside;
            if (Has("a8", PieceType.Rook, Color.Black)) possible |= CastlingRights.BlackQueenside;
        }
        return possible;
    }

    public string ToFen()
    {
        var sb = new StringBuilder();
        AppendPlacementSideCastlingEp(sb);
        sb.Append(' ').Append(HalfmoveClock).Append(' ').Append(FullmoveNumber);
        return sb.ToString();
    }

    /// <summary>
    /// The first four FEN fields. Two positions with the same key are "the same position"
    /// for the threefold repetition rule.
    /// </summary>
    public string RepetitionKey()
    {
        if (repetitionKey is null)
        {
            var sb = new StringBuilder();
            AppendPlacementSideCastlingEp(sb);
            repetitionKey = sb.ToString();
        }
        return repetitionKey;
    }

    private void AppendPlacementSideCastlingEp(StringBuilder sb)
    {
        for (int rank = 7; rank >= 0; rank--)
        {
            int empty = 0;
            for (int file = 0; file < 8; file++)
            {
                Piece p = board[Square.At(file, rank)];
                if (p.IsEmpty)
                {
                    empty++;
                    continue;
                }
                if (empty > 0)
                {
                    sb.Append(empty);
                    empty = 0;
                }
                sb.Append(p.ToFenChar());
            }
            if (empty > 0)
            {
                sb.Append(empty);
            }
            if (rank > 0)
            {
                sb.Append('/');
            }
        }

        sb.Append(SideToMove == Color.White ? " w " : " b ");

        if (Castling == CastlingRights.None)
        {
            sb.Append('-');
        }
        else
        {
            if (Castling.HasFlag(CastlingRights.WhiteKingside)) sb.Append('K');
            if (Castling.HasFlag(CastlingRights.WhiteQueenside)) sb.Append('Q');
            if (Castling.HasFlag(CastlingRights.BlackKingside)) sb.Append('k');
            if (Castling.HasFlag(CastlingRights.BlackQueenside)) sb.Append('q');
        }

        sb.Append(' ').Append(EnPassantSquare is int ep ? Square.Name(ep) : "-");
    }

    // ------------------------------------------------------------------ attacks

    public int KingSquare(Color color)
    {
        for (int sq = 0; sq < 64; sq++)
        {
            if (board[sq].Type == PieceType.King && board[sq].Color == color)
            {
                return sq;
            }
        }
        throw new InvalidOperationException($"{color} has no king on the board.");
    }

    public bool IsInCheck(Color color) => IsSquareAttacked(KingSquare(color), color.Opposite());

    public bool IsInCheck() => IsInCheck(SideToMove);

    /// <summary>Is <paramref name="square"/> attacked by any piece of color <paramref name="by"/>?</summary>
    public bool IsSquareAttacked(int square, Color by)
    {
        int f = Square.File(square);
        int r = Square.Rank(square);

        // Pawns attack diagonally forward, so look one rank "behind" the square from the attacker's view.
        int pawnRank = by == Color.White ? r - 1 : r + 1;
        foreach (int df in new[] { -1, 1 })
        {
            if (Square.IsOnBoard(f + df, pawnRank) && board[Square.At(f + df, pawnRank)] == new Piece(PieceType.Pawn, by))
            {
                return true;
            }
        }

        if (AttackedByStepper(f, r, by, KnightSteps, PieceType.Knight) || AttackedByStepper(f, r, by, KingSteps, PieceType.King))
        {
            return true;
        }

        return AttackedBySlider(f, r, by, RookDirections, PieceType.Rook)
            || AttackedBySlider(f, r, by, BishopDirections, PieceType.Bishop);
    }

    private bool AttackedByStepper(int f, int r, Color by, (int df, int dr)[] steps, PieceType type)
    {
        foreach (var (df, dr) in steps)
        {
            if (Square.IsOnBoard(f + df, r + dr) && board[Square.At(f + df, r + dr)] == new Piece(type, by))
            {
                return true;
            }
        }
        return false;
    }

    private bool AttackedBySlider(int f, int r, Color by, (int df, int dr)[] directions, PieceType straightOrDiagonal)
    {
        foreach (var (df, dr) in directions)
        {
            int nf = f + df, nr = r + dr;
            while (Square.IsOnBoard(nf, nr))
            {
                Piece p = board[Square.At(nf, nr)];
                if (!p.IsEmpty)
                {
                    if (p.Color == by && (p.Type == straightOrDiagonal || p.Type == PieceType.Queen))
                    {
                        return true;
                    }
                    break;
                }
                nf += df;
                nr += dr;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ move generation

    /// <summary>All legal moves for the side to move.</summary>
    public IReadOnlyList<Move> LegalMoves()
    {
        var legal = new List<Move>(48);
        foreach (Move m in PseudoLegalMoves())
        {
            Position next = Apply(m);
            if (!next.IsInCheck(SideToMove))
            {
                legal.Add(m);
            }
        }
        return legal;
    }

    /// <summary>Moves that follow the pieces' rules but may leave the own king in check.</summary>
    internal List<Move> PseudoLegalMoves()
    {
        var moves = new List<Move>(64);
        Color us = SideToMove;

        for (int sq = 0; sq < 64; sq++)
        {
            Piece p = board[sq];
            if (p.IsEmpty || p.Color != us)
            {
                continue;
            }

            switch (p.Type)
            {
                case PieceType.Pawn:
                    AddPawnMoves(sq, moves);
                    break;
                case PieceType.Knight:
                    AddStepperMoves(sq, KnightSteps, moves);
                    break;
                case PieceType.Bishop:
                    AddSliderMoves(sq, BishopDirections, moves);
                    break;
                case PieceType.Rook:
                    AddSliderMoves(sq, RookDirections, moves);
                    break;
                case PieceType.Queen:
                    AddSliderMoves(sq, RookDirections, moves);
                    AddSliderMoves(sq, BishopDirections, moves);
                    break;
                case PieceType.King:
                    AddStepperMoves(sq, KingSteps, moves);
                    AddCastlingMoves(sq, moves);
                    break;
            }
        }
        return moves;
    }

    private void AddPawnMoves(int from, List<Move> moves)
    {
        Color us = SideToMove;
        int dir = us == Color.White ? 1 : -1;
        int startRank = us == Color.White ? 1 : 6;
        int lastRank = us == Color.White ? 7 : 0;
        int f = Square.File(from);
        int r = Square.Rank(from);

        int oneRank = r + dir;
        if (Square.IsOnBoard(f, oneRank) && board[Square.At(f, oneRank)].IsEmpty)
        {
            AddPawnMove(from, Square.At(f, oneRank), MoveFlags.None, oneRank == lastRank, moves);

            int twoRank = r + 2 * dir;
            if (r == startRank && board[Square.At(f, twoRank)].IsEmpty)
            {
                moves.Add(new Move(from, Square.At(f, twoRank), PieceType.None, MoveFlags.DoublePawnPush));
            }
        }

        foreach (int df in new[] { -1, 1 })
        {
            int tf = f + df;
            if (!Square.IsOnBoard(tf, oneRank))
            {
                continue;
            }
            int to = Square.At(tf, oneRank);
            Piece target = board[to];
            if (!target.IsEmpty && target.Color != us)
            {
                AddPawnMove(from, to, MoveFlags.Capture, oneRank == lastRank, moves);
            }
            else if (EnPassantSquare == to)
            {
                moves.Add(new Move(from, to, PieceType.None, MoveFlags.Capture | MoveFlags.EnPassant));
            }
        }
    }

    private static void AddPawnMove(int from, int to, MoveFlags flags, bool promotes, List<Move> moves)
    {
        if (!promotes)
        {
            moves.Add(new Move(from, to, PieceType.None, flags));
            return;
        }
        foreach (PieceType promo in PromotionPieces)
        {
            moves.Add(new Move(from, to, promo, flags));
        }
    }

    private void AddStepperMoves(int from, (int df, int dr)[] steps, List<Move> moves)
    {
        int f = Square.File(from), r = Square.Rank(from);
        foreach (var (df, dr) in steps)
        {
            if (!Square.IsOnBoard(f + df, r + dr))
            {
                continue;
            }
            int to = Square.At(f + df, r + dr);
            Piece target = board[to];
            if (target.IsEmpty)
            {
                moves.Add(new Move(from, to));
            }
            else if (target.Color != SideToMove)
            {
                moves.Add(new Move(from, to, PieceType.None, MoveFlags.Capture));
            }
        }
    }

    private void AddSliderMoves(int from, (int df, int dr)[] directions, List<Move> moves)
    {
        int f = Square.File(from), r = Square.Rank(from);
        foreach (var (df, dr) in directions)
        {
            int nf = f + df, nr = r + dr;
            while (Square.IsOnBoard(nf, nr))
            {
                int to = Square.At(nf, nr);
                Piece target = board[to];
                if (target.IsEmpty)
                {
                    moves.Add(new Move(from, to));
                }
                else
                {
                    if (target.Color != SideToMove)
                    {
                        moves.Add(new Move(from, to, PieceType.None, MoveFlags.Capture));
                    }
                    break;
                }
                nf += df;
                nr += dr;
            }
        }
    }

    private void AddCastlingMoves(int kingSquare, List<Move> moves)
    {
        Color us = SideToMove;
        Color them = us.Opposite();
        int homeRank = us == Color.White ? 0 : 7;
        if (kingSquare != Square.At(4, homeRank) || IsSquareAttacked(kingSquare, them))
        {
            return;
        }

        CastlingRights kingside = us == Color.White ? CastlingRights.WhiteKingside : CastlingRights.BlackKingside;
        CastlingRights queenside = us == Color.White ? CastlingRights.WhiteQueenside : CastlingRights.BlackQueenside;
        var rook = new Piece(PieceType.Rook, us);

        // King may not pass through or land on an attacked square; the squares between king and rook must be empty.
        if (Castling.HasFlag(kingside)
            && board[Square.At(7, homeRank)] == rook
            && board[Square.At(5, homeRank)].IsEmpty
            && board[Square.At(6, homeRank)].IsEmpty
            && !IsSquareAttacked(Square.At(5, homeRank), them)
            && !IsSquareAttacked(Square.At(6, homeRank), them))
        {
            moves.Add(new Move(kingSquare, Square.At(6, homeRank), PieceType.None, MoveFlags.CastleKingside));
        }

        if (Castling.HasFlag(queenside)
            && board[Square.At(0, homeRank)] == rook
            && board[Square.At(1, homeRank)].IsEmpty
            && board[Square.At(2, homeRank)].IsEmpty
            && board[Square.At(3, homeRank)].IsEmpty
            && !IsSquareAttacked(Square.At(3, homeRank), them)
            && !IsSquareAttacked(Square.At(2, homeRank), them))
        {
            moves.Add(new Move(kingSquare, Square.At(2, homeRank), PieceType.None, MoveFlags.CastleQueenside));
        }
    }

    // ------------------------------------------------------------------ making moves

    /// <summary>
    /// Returns the position after <paramref name="move"/>. The move is assumed to be at least
    /// pseudo-legal (use <see cref="LegalMoves"/> to get one); it is not validated here.
    /// </summary>
    public Position Apply(Move move)
    {
        var next = (Piece[])board.Clone();
        Piece moving = next[move.From];
        Piece captured = next[move.To];
        Color us = SideToMove;

        next[move.To] = move.Promotion != PieceType.None ? new Piece(move.Promotion, us) : moving;
        next[move.From] = Piece.Empty;

        if ((move.Flags & MoveFlags.EnPassant) != 0)
        {
            int capturedPawn = Square.At(Square.File(move.To), Square.Rank(move.From));
            next[capturedPawn] = Piece.Empty;
        }

        int homeRank = Square.Rank(move.From);
        if ((move.Flags & MoveFlags.CastleKingside) != 0)
        {
            next[Square.At(5, homeRank)] = next[Square.At(7, homeRank)];
            next[Square.At(7, homeRank)] = Piece.Empty;
        }
        else if ((move.Flags & MoveFlags.CastleQueenside) != 0)
        {
            next[Square.At(3, homeRank)] = next[Square.At(0, homeRank)];
            next[Square.At(0, homeRank)] = Piece.Empty;
        }

        CastlingRights castling = Castling & ~(LostRights(move.From) | LostRights(move.To));

        // Record the en passant square only when an enemy pawn is next to the pushed pawn and could
        // take it. Otherwise identical positions would get different FENs and repetition keys.
        int? ep = null;
        if ((move.Flags & MoveFlags.DoublePawnPush) != 0)
        {
            int toFile = Square.File(move.To), toRank = Square.Rank(move.To);
            var enemyPawn = new Piece(PieceType.Pawn, us.Opposite());
            bool capturable = (toFile > 0 && next[Square.At(toFile - 1, toRank)] == enemyPawn)
                || (toFile < 7 && next[Square.At(toFile + 1, toRank)] == enemyPawn);
            if (capturable)
            {
                ep = (move.From + move.To) / 2;
            }
        }

        bool resetsClock = moving.Type == PieceType.Pawn || !captured.IsEmpty;
        int halfmove = resetsClock ? 0 : HalfmoveClock + 1;
        int fullmove = us == Color.Black ? FullmoveNumber + 1 : FullmoveNumber;

        return new Position(next, us.Opposite(), castling, ep, halfmove, fullmove);
    }

    /// <summary>Castling rights lost when a piece moves from, or is captured on, a king/rook home square.</summary>
    private static CastlingRights LostRights(int square) => square switch
    {
        4 => CastlingRights.WhiteKingside | CastlingRights.WhiteQueenside,
        0 => CastlingRights.WhiteQueenside,
        7 => CastlingRights.WhiteKingside,
        60 => CastlingRights.BlackKingside | CastlingRights.BlackQueenside,
        56 => CastlingRights.BlackQueenside,
        63 => CastlingRights.BlackKingside,
        _ => CastlingRights.None,
    };

    // ------------------------------------------------------------------ draws by material

    /// <summary>
    /// True when neither side can possibly mate: K vs K, K+minor vs K, or
    /// K+B vs K+B with both bishops on the same square colour.
    /// </summary>
    public bool HasInsufficientMaterial()
    {
        var minors = new List<(PieceType type, int square)>();
        for (int sq = 0; sq < 64; sq++)
        {
            Piece p = board[sq];
            switch (p.Type)
            {
                case PieceType.None:
                case PieceType.King:
                    continue;
                case PieceType.Knight:
                case PieceType.Bishop:
                    minors.Add((p.Type, sq));
                    break;
                default:
                    return false; // a pawn, rook or queen can always mate in principle
            }
        }

        if (minors.Count <= 1)
        {
            return true;
        }

        // Any number of bishops that all stand on squares of one colour cannot mate.
        if (minors.All(m => m.type == PieceType.Bishop))
        {
            int shade = SquareShade(minors[0].square);
            return minors.All(m => SquareShade(m.square) == shade);
        }
        return false;
    }

    private static int SquareShade(int square) => (Square.File(square) + Square.Rank(square)) & 1;

    // ------------------------------------------------------------------ perft

    /// <summary>
    /// Counts leaf nodes of the legal move tree to the given depth. The standard way to
    /// verify a move generator: published counts exist for well-known test positions.
    /// </summary>
    public long Perft(int depth)
    {
        if (depth == 0)
        {
            return 1;
        }
        IReadOnlyList<Move> moves = LegalMoves();
        if (depth == 1)
        {
            return moves.Count;
        }
        long nodes = 0;
        foreach (Move m in moves)
        {
            nodes += Apply(m).Perft(depth - 1);
        }
        return nodes;
    }
}
