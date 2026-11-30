namespace Chess.Engine;

public enum PieceType { None = 0, Pawn, Knight, Bishop, Rook, Queen, King }

public enum Color { White, Black }

public static class ColorExtensions
{
    public static Color Opposite(this Color color) => color == Color.White ? Color.Black : Color.White;
}

/// <summary>A piece on the board. <c>default(Piece)</c> is an empty square.</summary>
public readonly record struct Piece(PieceType Type, Color Color)
{
    public static readonly Piece Empty = default;

    public bool IsEmpty => Type == PieceType.None;

    /// <summary>FEN letter: uppercase for White, lowercase for Black.</summary>
    public char ToFenChar()
    {
        char c = Type switch
        {
            PieceType.Pawn => 'p',
            PieceType.Knight => 'n',
            PieceType.Bishop => 'b',
            PieceType.Rook => 'r',
            PieceType.Queen => 'q',
            PieceType.King => 'k',
            _ => '.',
        };
        return Color == Color.White ? char.ToUpperInvariant(c) : c;
    }

    public static Piece FromFenChar(char c)
    {
        PieceType type = char.ToLowerInvariant(c) switch
        {
            'p' => PieceType.Pawn,
            'n' => PieceType.Knight,
            'b' => PieceType.Bishop,
            'r' => PieceType.Rook,
            'q' => PieceType.Queen,
            'k' => PieceType.King,
            _ => throw new FormatException($"Unknown piece letter '{c}'."),
        };
        return new Piece(type, char.IsUpper(c) ? Color.White : Color.Black);
    }

    public override string ToString() => IsEmpty ? "." : ToFenChar().ToString();
}

[Flags]
public enum CastlingRights
{
    None = 0,
    WhiteKingside = 1,
    WhiteQueenside = 2,
    BlackKingside = 4,
    BlackQueenside = 8,
    All = WhiteKingside | WhiteQueenside | BlackKingside | BlackQueenside,
}

[Flags]
public enum MoveFlags
{
    None = 0,
    Capture = 1,
    DoublePawnPush = 2,
    EnPassant = 4,
    CastleKingside = 8,
    CastleQueenside = 16,
}

/// <summary>Squares are 0..63: a1 = 0, h1 = 7, a8 = 56, h8 = 63.</summary>
public static class Square
{
    public static int File(int square) => square & 7;

    public static int Rank(int square) => square >> 3;

    public static int At(int file, int rank) => rank * 8 + file;

    public static bool IsOnBoard(int file, int rank) => file is >= 0 and < 8 && rank is >= 0 and < 8;

    public static string Name(int square) => $"{(char)('a' + File(square))}{(char)('1' + Rank(square))}";

    public static int Parse(string name)
    {
        if (name.Length != 2 || name[0] < 'a' || name[0] > 'h' || name[1] < '1' || name[1] > '8')
        {
            throw new FormatException($"'{name}' is not a square. Use a file a-h and a rank 1-8, e.g. e4.");
        }
        return At(name[0] - 'a', name[1] - '1');
    }
}

public readonly record struct Move(int From, int To, PieceType Promotion = PieceType.None, MoveFlags Flags = MoveFlags.None)
{
    public bool IsCapture => (Flags & MoveFlags.Capture) != 0;

    public bool IsCastle => (Flags & (MoveFlags.CastleKingside | MoveFlags.CastleQueenside)) != 0;

    /// <summary>Long algebraic / UCI notation, e.g. <c>e2e4</c> or <c>e7e8q</c>.</summary>
    public string ToUci()
    {
        string promo = Promotion == PieceType.None ? "" : new Piece(Promotion, Color.Black).ToFenChar().ToString();
        return Square.Name(From) + Square.Name(To) + promo;
    }

    public override string ToString() => ToUci();
}
