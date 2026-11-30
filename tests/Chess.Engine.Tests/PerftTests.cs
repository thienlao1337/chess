using Chess.Engine;

namespace Chess.Engine.Tests;

/// <summary>
/// Perft counts every leaf of the legal move tree to a fixed depth. The expected numbers are the
/// published reference values from the Chess Programming Wiki ("Perft Results"); together these
/// positions exercise castling through check, en passant pins, promotions with capture and
/// discovered checks. A single wrong rule shows up as a different count.
/// </summary>
public class PerftTests
{
    [Theory]
    [InlineData(1, 20)]
    [InlineData(2, 400)]
    [InlineData(3, 8_902)]
    [InlineData(4, 197_281)]
    public void StartingPosition(int depth, long expected) =>
        Assert.Equal(expected, Position.Start.Perft(depth));

    [Theory]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 1, 48)] // "Kiwipete"
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 2, 2_039)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 3, 97_862)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", 4, 43_238)] // en passant pins
    [InlineData("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", 3, 9_467)] // promotions
    [InlineData("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", 3, 62_379)]
    [InlineData("r4rk1/1pp1qppp/p1np1n2/2b1p1B1/2B1P1b1/P1NP1N2/1PP1QPPP/R4RK1 w - - 0 10", 3, 89_890)]
    public void ReferencePositions(string fen, int depth, long expected) =>
        Assert.Equal(expected, Position.FromFen(fen).Perft(depth));
}
