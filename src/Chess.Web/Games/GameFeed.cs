using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Chess.Web.Games;

/// <summary>
/// Passes every new state of a game to the browsers that have it open. Only the newest state
/// matters, so a slow reader skips the ones in between instead of filling up memory.
/// </summary>
public sealed class GameFeed
{
    private const int MaxSubscribersPerGame = 50;
    private readonly ConcurrentDictionary<string, HashSet<Channel<GameView>>> games = new();

    public Subscription Subscribe(string gameId)
    {
        Channel<GameView> channel = Channel.CreateBounded<GameView>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        while (true)
        {
            HashSet<Channel<GameView>> channels = games.GetOrAdd(gameId, _ => []);
            lock (channels)
            {
                // The last subscriber may have left, and removed the set, between the two lines above.
                if (!games.TryGetValue(gameId, out HashSet<Channel<GameView>>? current) || current != channels) continue;
                if (channels.Count >= MaxSubscribersPerGame)
                {
                    throw new GameRefusedException(StatusCodes.Status503ServiceUnavailable, "Too many people are watching this game.");
                }
                channels.Add(channel);
            }
            return new Subscription(channel.Reader, () => Unsubscribe(gameId, channels, channel));
        }
    }

    public void Publish(GameView game)
    {
        if (!games.TryGetValue(game.Id, out HashSet<Channel<GameView>>? channels)) return;
        lock (channels)
        {
            foreach (Channel<GameView> channel in channels) channel.Writer.TryWrite(game);
        }
    }

    private void Unsubscribe(string gameId, HashSet<Channel<GameView>> channels, Channel<GameView> channel)
    {
        lock (channels)
        {
            channels.Remove(channel);
            if (channels.Count == 0) games.TryRemove(KeyValuePair.Create(gameId, channels));
        }
    }

    public sealed class Subscription(ChannelReader<GameView> reader, Action unsubscribe) : IDisposable
    {
        public ChannelReader<GameView> Reader { get; } = reader;

        public void Dispose() => unsubscribe();
    }
}
