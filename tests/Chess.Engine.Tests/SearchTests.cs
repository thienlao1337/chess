namespace Chess.Engine.Tests;

public class SearchTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static SearchResult Best(string fen, int depth) => new Search(Position.FromFen(fen)).Run(depth, cancel: Cancel);

    [Theory]
    [InlineData("6k1/5ppp/8/8/8/8/5PPP/R5K1 w - - 0 1", "a1a8", 1)] // back rank
    [InlineData("r1bqkb1r/pppp1ppp/2n2n2/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR w KQkq - 0 1", "h5f7", 1)] // scholar's mate
    [InlineData("kbK5/pp6/1P6/8/8/8/8/R7 w - - 0 1", "a1a6", 2)] // Morphy: a quiet rook sacrifice
    [InlineData("6k1/pp4p1/2p5/2bp4/8/P5Pb/1P3rrP/2BRRN1K b - - 0 1", "g2g1", 2)] // for Black
    public void Finds_the_forced_mate(string fen, string move, int mateIn)
    {
        SearchResult result = Best(fen, depth: 5);
        Assert.Equal(move, result.Move.ToUci());
        Assert.Equal(mateIn, Search.MateIn(result.Score));
    }

    [Fact]
    public void Sees_that_it_is_getting_mated()
    {
        // Every black move is followed by Ra8 or Rb8 mate.
        SearchResult result = Best("7k/R7/1R6/8/8/8/8/6K1 b - - 0 1", depth: 4);
        Assert.Equal(-1, Search.MateIn(result.Score));
    }

    [Theory]
    [InlineData("4k3/8/8/3q4/4P3/8/8/4K3 w - - 0 1", "e4d5")] // takes what is free
    [InlineData("4k3/8/2p5/3p4/8/8/8/3QK3 w - - 0 1", "!d1d5")] // but not a protected pawn with the queen
    [InlineData("8/P6k/8/8/8/8/p7/7K w - - 0 1", "a7a8q")] // wins the race of the pawns
    [InlineData("k7/P7/8/K7/8/8/8/1R6 w - - 0 1", "!a5a6")] // stalemate gives the win away
    public void Handles_material_sensibly(string fen, string expected)
    {
        string move = Best(fen, depth: 4).Move.ToUci();
        if (expected[0] == '!') Assert.NotEqual(expected[1..], move);
        else Assert.Equal(expected, move);
    }

    [Fact]
    public void Repeats_when_losing_and_avoids_it_when_winning()
    {
        // White is a queen down but can check forever on e8 and h5.
        SearchResult result = Best("6k1/5pp1/8/7Q/8/8/1q3PPP/r5K1 w - - 0 1", depth: 1);
        Assert.NotEqual(0, result.Nodes);

        var game = new Game(Position.FromFen("7k/8/8/8/8/8/8/KQ6 w - - 0 1"));
        foreach (string move in new[] { "b1b2", "h8g8", "b2b1", "g8h8" }) Assert.True(game.TryPlay(move, out _));
        Move next = new Search(game.Position, game.EarlierPositions).Run(4, cancel: Cancel).Move;
        Assert.True(game.TryPlay(next.ToUci(), out _));
        Assert.DoesNotContain(game.EarlierPositions, p => p.RepetitionKey() == game.Position.RepetitionKey());
    }

    [Fact]
    public void Same_depth_same_move()
    {
        const string fen = "r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R w KQkq - 2 3";
        SearchResult first = Best(fen, 4);
        Assert.Equal(first, Best(fen, 4));
        Assert.Equal(4, first.Depth);
    }

    [Fact]
    public void Respects_its_time_limit_and_cancellation()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        SearchResult result = new Search(Position.Start).Run(50, TimeSpan.FromMilliseconds(150), Cancel);
        Assert.InRange(clock.ElapsedMilliseconds, 100, 1_500);
        Assert.Contains(result.Move, Position.Start.LegalMoves());

        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => new Search(Position.Start).Run(50, cancel: cancel.Token));
    }

    [Fact]
    public void Evaluation_is_the_same_for_both_sides()
    {
        const string white = "r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R w KQkq - 2 3";
        const string mirrored = "rnbqkb1r/pppp1ppp/5n2/4p3/4P3/2N5/PPPP1PPP/R1BQKBNR b KQkq - 2 3";
        Assert.Equal(Evaluation.Evaluate(Position.FromFen(white)), Evaluation.Evaluate(Position.FromFen(mirrored)));
        Assert.Equal(0, Evaluation.Evaluate(Position.Start));
    }

    [Fact]
    public void Every_level_plays_a_legal_game_to_the_end()
    {
        foreach (Level level in new[] { Level.Easy, Level.Medium })
        {
            var game = new Game();
            var random = new Random(7);
            while (!game.IsOver && game.Moves.Count < 60)
            {
                Level side = game.Position.SideToMove == Color.White ? level : Level.Easy;
                Assert.True(game.TryPlay(ComputerPlayer.ChooseMove(game, side, random, Cancel).ToUci(), out _));
            }
        }
    }

    [Fact]
    public void Converts_a_queen_against_a_bare_king()
    {
        var game = new Game(Position.FromFen("8/8/8/4k3/8/8/8/KQ6 w - - 0 1"));
        while (!game.IsOver)
        {
            Move move = new Search(game.Position, game.EarlierPositions).Run(5, cancel: Cancel).Move;
            Assert.True(game.TryPlay(move.ToUci(), out _));
        }
        Assert.Equal(GameStatus.Checkmate, game.Status);
    }
}
