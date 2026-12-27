using System.Diagnostics;

namespace Chess.Engine;

/// <summary>What a search found.</summary>
/// <param name="Move">The best move.</param>
/// <param name="Score">Centipawns for the side to move; see <see cref="Search.MateIn"/> for forced mates.</param>
/// <param name="Depth">The last depth, in half-moves, that was searched completely.</param>
/// <param name="Nodes">Positions visited.</param>
public sealed record SearchResult(Move Move, int Score, int Depth, long Nodes);

/// <summary>
/// Finds the best move with iterative deepening: principal variation search over alpha-beta, a
/// transposition table, and a quiescence search that plays out captures so the evaluation never
/// looks at a position in the middle of an exchange. One instance per search; not thread-safe.
/// </summary>
public sealed class Search
{
    private const int Infinity = 32_000;
    private const int Mate = 31_000;
    private const int MaxPly = 100;
    private const int TableSize = 1 << 18;
    /// <summary>How often the clock is read: every 1024 nodes, about once a millisecond.</summary>
    private const long ClockMask = 1023;

    private enum Bound : byte { None, Exact, Lower, Upper }

    private readonly record struct Entry(ulong Key, Move Move, short Score, sbyte Depth, Bound Bound);

    private readonly Entry[] table = new Entry[TableSize];
    private readonly Move[] killers = new Move[MaxPly + 1];
    private readonly HashSet<ulong> played = [];
    private readonly ulong[] line = new ulong[MaxPly + 1];
    private readonly Position root;
    private Stopwatch clock = new();
    private TimeSpan timeLimit;
    private CancellationToken cancellation;
    private long nodes;

    /// <param name="root">The position to search. It must have at least one legal move.</param>
    /// <param name="history">Earlier positions of the game, so that repetitions are recognised.</param>
    public Search(Position root, IEnumerable<Position>? history = null)
    {
        this.root = root;
        foreach (Position earlier in history ?? []) played.Add(Zobrist.Hash(earlier));
    }

    /// <summary>Moves until the forced mate a score stands for (negative: getting mated), or null.</summary>
    public static int? MateIn(int score) => Math.Abs(score) < Mate - MaxPly
        ? null
        : Math.Sign(score) * ((Mate - Math.Abs(score) + 1) / 2);

    /// <summary>
    /// Searches deeper and deeper until a limit is reached. The result always comes from a
    /// completed depth, so the same depth gives the same move however fast the machine is.
    /// </summary>
    public SearchResult Run(int maxDepth, TimeSpan? limit = null, CancellationToken cancel = default)
    {
        clock = Stopwatch.StartNew();
        timeLimit = limit ?? TimeSpan.MaxValue;
        cancellation = cancel;
        nodes = 0;

        IReadOnlyList<Move> legal = root.LegalMoves();
        if (legal.Count == 0) throw new InvalidOperationException("The game is over: there is no move to find.");

        var best = new SearchResult(legal[0], 0, 0, 0);
        for (int depth = 1; depth <= Math.Min(maxDepth, MaxPly / 2); depth++)
        {
            try
            {
                int score = Visit(root, depth, 0, -Infinity, Infinity);
                best = new SearchResult(table[Index(Zobrist.Hash(root))].Move, score, depth, nodes);
            }
            catch (OutOfTimeException)
            {
                break;
            }
            if (MateIn(best.Score) is not null) break; // deeper searches cannot improve on a forced mate
        }
        cancellation.ThrowIfCancellationRequested();
        return best with { Nodes = nodes };
    }

    /// <summary>Scores every legal move on its own, best first. Used by the weaker levels to choose among them.</summary>
    public IReadOnlyList<(Move Move, int Score)> ScoreMoves(int depth)
    {
        clock = Stopwatch.StartNew();
        timeLimit = TimeSpan.MaxValue;
        line[0] = Zobrist.Hash(root);
        return root.LegalMoves()
            .Select(move => (Move: move, Score: -Visit(root.Apply(move), depth - 1, 1, -Infinity, Infinity)))
            .OrderByDescending(scored => scored.Score)
            .ToList();
    }

    private int Visit(Position position, int depth, int ply, int alpha, int beta)
    {
        CheckTime();
        ulong key = Zobrist.Hash(position);
        if (ply > 0 && IsDraw(position, key, ply)) return 0;
        bool inCheck = position.IsInCheck();
        if (inCheck && ply < MaxPly / 2) depth++; // never stop in the middle of a forced reply
        if (depth <= 0 || ply >= MaxPly) return Quiesce(position, ply, alpha, beta);

        ref Entry entry = ref table[Index(key)];
        Move remembered = default;
        if (entry.Bound != Bound.None && entry.Key == key)
        {
            remembered = entry.Move;
            int known = FromTable(entry.Score, ply);
            bool usable = entry.Bound == Bound.Exact
                || (entry.Bound == Bound.Lower && known >= beta)
                || (entry.Bound == Bound.Upper && known <= alpha);
            if (ply > 0 && entry.Depth >= depth && usable) return known;
        }

        line[ply] = key;
        int originalAlpha = alpha;
        int best = -Infinity;
        Move bestMove = default;
        foreach (Move move in Ordered(position, position.PseudoLegalMoves(), remembered, killers[ply]))
        {
            Position next = position.Apply(move);
            if (next.IsInCheck(position.SideToMove)) continue;

            int score;
            if (best == -Infinity)
            {
                score = -Visit(next, depth - 1, ply + 1, -beta, -alpha);
            }
            else
            {
                // Assume the first move was best and only prove the others are not better.
                score = -Visit(next, depth - 1, ply + 1, -alpha - 1, -alpha);
                if (score > alpha && score < beta) score = -Visit(next, depth - 1, ply + 1, -beta, -alpha);
            }

            if (score > best)
            {
                best = score;
                bestMove = move;
            }
            alpha = Math.Max(alpha, score);
            if (alpha >= beta)
            {
                if (!move.IsCapture) killers[ply] = move;
                break;
            }
        }

        if (best == -Infinity) return inCheck ? ply - Mate : 0; // no legal move: mate or stalemate

        Bound bound = best <= originalAlpha ? Bound.Upper : best >= beta ? Bound.Lower : Bound.Exact;
        entry = new Entry(key, bestMove, ToTable(best, ply), (sbyte)Math.Min(depth, 100), bound);
        return best;
    }

    /// <summary>Only captures and promotions (all replies when in check) until the position is quiet.</summary>
    private int Quiesce(Position position, int ply, int alpha, int beta)
    {
        CheckTime();
        bool inCheck = position.IsInCheck();
        int best = inCheck ? ply - Mate : Evaluation.Evaluate(position);
        if (ply >= MaxPly) return inCheck ? Evaluation.Evaluate(position) : best;
        if (best >= beta) return best;
        alpha = Math.Max(alpha, best);

        List<Move> moves = position.PseudoLegalMoves();
        if (!inCheck) moves.RemoveAll(m => !m.IsCapture && m.Promotion != PieceType.Queen);
        foreach (Move move in Ordered(position, moves, default, default))
        {
            Position next = position.Apply(move);
            if (next.IsInCheck(position.SideToMove)) continue;
            int score = -Quiesce(next, ply + 1, -beta, -alpha);
            best = Math.Max(best, score);
            alpha = Math.Max(alpha, score);
            if (alpha >= beta) break;
        }
        return best;
    }

    /// <summary>A single repetition already counts as a draw: whoever wanted to avoid it could have.</summary>
    private bool IsDraw(Position position, ulong key, int ply)
    {
        if (position.HalfmoveClock >= 100 || position.HasInsufficientMaterial()) return true;
        if (played.Contains(key)) return true;
        for (int i = ply - 2; i >= 0; i -= 2)
        {
            if (line[i] == key) return true;
        }
        return false;
    }

    /// <summary>Alpha-beta cuts most when the best move comes first: remembered move, captures, killer, the rest.</summary>
    private static List<Move> Ordered(Position position, List<Move> moves, Move remembered, Move killer)
    {
        int Priority(Move move)
        {
            if (move == remembered) return 1_000_000;
            int priority = move.Promotion == PieceType.None ? 0 : 50_000 + Evaluation.PieceValue(move.Promotion);
            if (move.IsCapture)
            {
                // Most valuable victim first, then the least valuable attacker. En passant lands on an empty square.
                int victim = Math.Max(Evaluation.PieceValue(position[move.To].Type), Evaluation.PieceValue(PieceType.Pawn));
                return priority + 100_000 + victim * 10 - Evaluation.PieceValue(position[move.From].Type) / 10;
            }
            return move == killer ? priority + 10_000 : priority;
        }

        return moves.Count < 2 ? moves : [.. moves.OrderByDescending(Priority)];
    }

    private void CheckTime()
    {
        if ((++nodes & ClockMask) != 0) return;
        if (cancellation.IsCancellationRequested || clock.Elapsed > timeLimit) throw new OutOfTimeException();
    }

    private static int Index(ulong key) => (int)(key & (TableSize - 1));

    // Mate scores count from the root, but a position in the table is reached at different depths.
    private static short ToTable(int score, int ply) =>
        (short)(score > Mate - MaxPly ? score + ply : score < MaxPly - Mate ? score - ply : score);

    private static int FromTable(int score, int ply) =>
        score > Mate - MaxPly ? score - ply : score < MaxPly - Mate ? score + ply : score;

    private sealed class OutOfTimeException : Exception;
}
