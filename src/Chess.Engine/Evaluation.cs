namespace Chess.Engine;

/// <summary>
/// Static evaluation: material plus piece-square tables (Tomasz Michniewski's "simplified
/// evaluation function"). Scores are centipawns: 100 is one pawn.
/// </summary>
public static class Evaluation
{
    // Tables are written as seen by White, rank 8 first, so they read like a board.
    private static readonly int[] Pawn =
    [
          0,   0,   0,   0,   0,   0,   0,   0,
         50,  50,  50,  50,  50,  50,  50,  50,
         10,  10,  20,  30,  30,  20,  10,  10,
          5,   5,  10,  25,  25,  10,   5,   5,
          0,   0,   0,  20,  20,   0,   0,   0,
          5,  -5, -10,   0,   0, -10,  -5,   5,
          5,  10,  10, -20, -20,  10,  10,   5,
          0,   0,   0,   0,   0,   0,   0,   0,
    ];

    private static readonly int[] Knight =
    [
        -50, -40, -30, -30, -30, -30, -40, -50,
        -40, -20,   0,   0,   0,   0, -20, -40,
        -30,   0,  10,  15,  15,  10,   0, -30,
        -30,   5,  15,  20,  20,  15,   5, -30,
        -30,   0,  15,  20,  20,  15,   0, -30,
        -30,   5,  10,  15,  15,  10,   5, -30,
        -40, -20,   0,   5,   5,   0, -20, -40,
        -50, -40, -30, -30, -30, -30, -40, -50,
    ];

    private static readonly int[] Bishop =
    [
        -20, -10, -10, -10, -10, -10, -10, -20,
        -10,   0,   0,   0,   0,   0,   0, -10,
        -10,   0,   5,  10,  10,   5,   0, -10,
        -10,   5,   5,  10,  10,   5,   5, -10,
        -10,   0,  10,  10,  10,  10,   0, -10,
        -10,  10,  10,  10,  10,  10,  10, -10,
        -10,   5,   0,   0,   0,   0,   5, -10,
        -20, -10, -10, -10, -10, -10, -10, -20,
    ];

    private static readonly int[] Rook =
    [
          0,   0,   0,   0,   0,   0,   0,   0,
          5,  10,  10,  10,  10,  10,  10,   5,
         -5,   0,   0,   0,   0,   0,   0,  -5,
         -5,   0,   0,   0,   0,   0,   0,  -5,
         -5,   0,   0,   0,   0,   0,   0,  -5,
         -5,   0,   0,   0,   0,   0,   0,  -5,
         -5,   0,   0,   0,   0,   0,   0,  -5,
          0,   0,   0,   5,   5,   0,   0,   0,
    ];

    private static readonly int[] Queen =
    [
        -20, -10, -10,  -5,  -5, -10, -10, -20,
        -10,   0,   0,   0,   0,   0,   0, -10,
        -10,   0,   5,   5,   5,   5,   0, -10,
         -5,   0,   5,   5,   5,   5,   0,  -5,
          0,   0,   5,   5,   5,   5,   0,  -5,
        -10,   5,   5,   5,   5,   5,   0, -10,
        -10,   0,   5,   0,   0,   0,   0, -10,
        -20, -10, -10,  -5,  -5, -10, -10, -20,
    ];

    private static readonly int[] KingMiddlegame =
    [
        -30, -40, -40, -50, -50, -40, -40, -30,
        -30, -40, -40, -50, -50, -40, -40, -30,
        -30, -40, -40, -50, -50, -40, -40, -30,
        -30, -40, -40, -50, -50, -40, -40, -30,
        -20, -30, -30, -40, -40, -30, -30, -20,
        -10, -20, -20, -20, -20, -20, -20, -10,
         20,  20,   0,   0,   0,   0,  20,  20,
         20,  30,  10,   0,   0,  10,  30,  20,
    ];

    private static readonly int[] KingEndgame =
    [
        -50, -40, -30, -20, -20, -30, -40, -50,
        -30, -20, -10,   0,   0, -10, -20, -30,
        -30, -10,  20,  30,  30,  20, -10, -30,
        -30, -10,  30,  40,  40,  30, -10, -30,
        -30, -10,  30,  40,  40,  30, -10, -30,
        -30, -10,  20,  30,  30,  20, -10, -30,
        -30, -30,   0,   0,   0,   0, -30, -30,
        -50, -30, -30, -30, -30, -30, -30, -50,
    ];

    /// <summary>Below this much material (without pawns and kings, both sides) the king should come out.</summary>
    private const int EndgameMaterial = 2600;

    public static int PieceValue(PieceType type) => type switch
    {
        PieceType.Pawn => 100,
        PieceType.Knight => 320,
        PieceType.Bishop => 330,
        PieceType.Rook => 500,
        PieceType.Queen => 900,
        _ => 0,
    };

    /// <summary>The score from the point of view of the side to move: positive means it stands better.</summary>
    public static int Evaluate(Position position)
    {
        int score = 0;
        int material = 0;
        int whiteKing = 0, blackKing = 0;

        for (int square = 0; square < 64; square++)
        {
            Piece piece = position[square];
            if (piece.IsEmpty) continue;

            bool white = piece.Color == Color.White;
            if (piece.Type == PieceType.King)
            {
                if (white) whiteKing = square; else blackKing = square;
                continue;
            }

            int value = PieceValue(piece.Type);
            if (piece.Type != PieceType.Pawn) material += value;
            value += Table(piece.Type)[TableIndex(square, white)];
            score += white ? value : -value;
        }

        bool endgame = material <= EndgameMaterial;
        int[] king = endgame ? KingEndgame : KingMiddlegame;
        score += king[TableIndex(whiteKing, white: true)] - king[TableIndex(blackKing, white: false)];
        if (endgame) score += MopUp(score, whiteKing, blackKing);

        return position.SideToMove == Color.White ? score : -score;
    }

    /// <summary>
    /// With a decisive lead, drive the bare king to the edge and bring one's own king closer.
    /// Without this the search sees no difference between moves until mate is within its horizon.
    /// </summary>
    private static int MopUp(int score, int whiteKing, int blackKing)
    {
        if (Math.Abs(score) < 400) return 0;
        int loser = score > 0 ? blackKing : whiteKing;
        int fromCentre = Math.Max(3 - Square.File(loser), Square.File(loser) - 4)
            + Math.Max(3 - Square.Rank(loser), Square.Rank(loser) - 4);
        int apart = Math.Abs(Square.File(whiteKing) - Square.File(blackKing))
            + Math.Abs(Square.Rank(whiteKing) - Square.Rank(blackKing));
        int bonus = 10 * fromCentre + 4 * (14 - apart);
        return score > 0 ? bonus : -bonus;
    }

    private static int[] Table(PieceType type) => type switch
    {
        PieceType.Pawn => Pawn,
        PieceType.Knight => Knight,
        PieceType.Bishop => Bishop,
        PieceType.Rook => Rook,
        _ => Queen,
    };

    private static int TableIndex(int square, bool white) => white ? square ^ 56 : square;
}
