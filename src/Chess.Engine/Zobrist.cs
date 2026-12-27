namespace Chess.Engine;

/// <summary>
/// 64-bit position hashes: one random number per (piece, square), castling state, en passant
/// file and side to move, combined with XOR. Covers exactly what the repetition rule compares.
/// </summary>
internal static class Zobrist
{
    private static readonly ulong[] Pieces = new ulong[12 * 64];
    private static readonly ulong[] Castling = new ulong[16];
    private static readonly ulong[] EnPassantFile = new ulong[8];
    private static readonly ulong BlackToMove;

    static Zobrist()
    {
        ulong state = 0x9E3779B97F4A7C15; // fixed seed: the same hashes, and so the same games, on every run
        ulong Next() // SplitMix64
        {
            ulong z = state += 0x9E3779B97F4A7C15;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return z ^ (z >> 31);
        }
        for (int i = 0; i < Pieces.Length; i++) Pieces[i] = Next();
        for (int i = 0; i < Castling.Length; i++) Castling[i] = Next();
        for (int i = 0; i < EnPassantFile.Length; i++) EnPassantFile[i] = Next();
        BlackToMove = Next();
    }

    public static ulong Hash(Position position)
    {
        ulong hash = Castling[(int)position.Castling];
        for (int square = 0; square < 64; square++)
        {
            Piece piece = position[square];
            if (!piece.IsEmpty) hash ^= Pieces[(((int)piece.Type - 1) * 2 + (int)piece.Color) * 64 + square];
        }
        if (position.EnPassantSquare is int ep) hash ^= EnPassantFile[Square.File(ep)];
        return position.SideToMove == Color.Black ? hash ^ BlackToMove : hash;
    }
}
