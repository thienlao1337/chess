using System.Threading.Channels;
using Chess.Engine;

namespace Chess.Web.Games;

/// <summary>Games in which it is the computer's turn.</summary>
public sealed class ComputerQueue
{
    private readonly Channel<string> games = Channel.CreateUnbounded<string>();

    public ChannelReader<string> Reader => games.Reader;

    public void Enqueue(string gameId) => games.Writer.TryWrite(gameId);
}

/// <summary>
/// Thinks for the computer, outside the requests: a player's move is answered at once and the reply
/// arrives over the event stream. Half of the processor cores are left to everything else.
/// </summary>
public sealed class ComputerOpponent(ComputerQueue queue, IServiceProvider services, ILogger<ComputerOpponent> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        GameService games = services.GetRequiredService<GameService>();
        foreach (string id in await games.WaitingForComputerAsync(stoppingToken)) queue.Enqueue(id);

        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2),
            CancellationToken = stoppingToken,
        };
        await Parallel.ForEachAsync(queue.Reader.ReadAllAsync(stoppingToken), options, (id, cancel) => AnswerAsync(games, id, cancel));
    }

    private async ValueTask AnswerAsync(GameService games, string id, CancellationToken cancel)
    {
        try
        {
            StoredGame game = await games.GetAsync(id, cancel);
            if (!game.IsComputersTurn || game.Record.Level is not Level level) return;
            Move move = ComputerPlayer.ChooseMove(game.Game, level, cancel: cancel);
            await games.ComputerMoveAsync(id, move, game.Record.Version, cancel);
        }
        catch (GameRefusedException)
        {
            // The player resigned in the meantime. Nothing left to answer.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "No computer move in game {GameId}", id); // one bad game must not stop the others
        }
    }
}
