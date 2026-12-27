namespace Chess.Engine;

public enum Level { Easy, Medium, Hard }

/// <summary>Turns a search into an opponent of a given strength.</summary>
public static class ComputerPlayer
{
    /// <summary>Easy picks at random among moves at most this much worse than the best one it sees.</summary>
    private const int EasyTolerance = 90;

    private static readonly TimeSpan HardTime = TimeSpan.FromMilliseconds(1_200);

    /// <summary>
    /// The computer's move in a game that is not over. Easy looks one exchange ahead and is not picky,
    /// Medium looks three half-moves ahead, Hard as deep as it gets in a little over a second.
    /// </summary>
    public static Move ChooseMove(Game game, Level level, Random? random = null, CancellationToken cancel = default)
    {
        if (game.IsOver) throw new InvalidOperationException("The game is over.");
        var search = new Search(game.Position, game.EarlierPositions);
        return level switch
        {
            Level.Easy => AnyDecentMove(search.ScoreMoves(depth: 1), random ?? Random.Shared),
            Level.Medium => search.Run(maxDepth: 3, cancel: cancel).Move,
            Level.Hard => search.Run(maxDepth: 50, HardTime, cancel).Move,
            _ => throw new ArgumentOutOfRangeException(nameof(level)),
        };
    }

    private static Move AnyDecentMove(IReadOnlyList<(Move Move, int Score)> scored, Random random)
    {
        if (Search.MateIn(scored[0].Score) > 0) return scored[0].Move; // even a beginner plays a mate in one
        List<(Move Move, int Score)> decent = [.. scored.Where(s => s.Score >= scored[0].Score - EasyTolerance)];
        return decent[random.Next(decent.Count)].Move;
    }
}
