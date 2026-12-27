using Chess.Engine;

namespace Chess.Web.Games;

public enum Opponent { Computer, Friend }

/// <summary>Colour null means: draw lots.</summary>
public sealed record NewGameRequest(Opponent Opponent, Level Level = Level.Medium, Color? Color = null);

/// <summary>
/// <paramref name="Ply"/> is the number of half-moves the player saw when moving. If the game
/// has moved on since, the server refuses instead of applying the move to another position.
/// </summary>
public sealed record MoveRequest(string Move, int Ply);

public sealed record MoveView(string Uci, string San);

/// <summary>A game as every visitor may see it.</summary>
/// <param name="Positions">The board after each half-move, starting position first (FEN placement).</param>
/// <param name="LegalMoves">For the side to move, in UCI notation. Empty when the game is over.</param>
public sealed record GameView(
    string Id,
    Opponent Opponent,
    Level? Level,
    Color? ComputerColor,
    bool WaitingForFriend,
    Color Turn,
    bool InCheck,
    GameStatus Status,
    string Result,
    IReadOnlyList<MoveView> Moves,
    IReadOnlyList<string> Positions,
    IReadOnlyList<string> LegalMoves,
    int Version);

/// <summary>Handed out once, to the browser that takes the seat. The server keeps only a hash of the token.</summary>
public sealed record SeatView(Color Color, string Token, GameView Game);

public sealed record HintView(string Move);
