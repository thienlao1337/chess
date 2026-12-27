namespace Chess.Web.Games;

/// <summary>A request the rules or the state of the game do not allow. Becomes a problem response.</summary>
public sealed class GameRefusedException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    public static GameRefusedException NotFound() => new(StatusCodes.Status404NotFound, "This game does not exist.");

    public static GameRefusedException Conflict(string message) => new(StatusCodes.Status409Conflict, message);
}
