using System.Text;
using Chess.Engine;

namespace Chess.Cli;

/// <summary>Chess in the terminal, for two players or against the computer.</summary>
public static class Program
{
    private const string Help = """
        Enter a move as coordinates (e2e4, e2 e4, e7e8q) or in SAN (Nf3, exd5, O-O).

          moves    list legal moves          undo     take back the last move
          fen      print the position (FEN)  pgn      print the game so far
          flip     turn the board around     resign   resign the game
          help     show this text            quit     leave
        """;

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        Position start = Position.Start;
        int fenIndex = Array.IndexOf(args, "--fen");
        if (fenIndex >= 0 && fenIndex + 1 < args.Length)
        {
            try
            {
                start = Position.FromFen(args[fenIndex + 1]);
            }
            catch (FormatException ex)
            {
                Console.Error.WriteLine($"Invalid FEN: {ex.Message}");
                return 1;
            }
        }

        Level? computer = null; // plays Black
        int computerIndex = Array.IndexOf(args, "--computer");
        if (computerIndex >= 0)
        {
            string name = computerIndex + 1 < args.Length ? args[computerIndex + 1] : "";
            if (!Enum.TryParse(name, ignoreCase: true, out Level level) || !Enum.IsDefined(level))
            {
                Console.Error.WriteLine("--computer needs a level: easy, medium or hard.");
                return 1;
            }
            computer = level;
        }

        bool color = !args.Contains("--no-color") && Environment.GetEnvironmentVariable("NO_COLOR") is null;
        var renderer = new BoardRenderer(color);
        var game = new Game(start);
        bool flipped = false;
        string? lastMove = null;

        Console.WriteLine(Help);

        while (true)
        {
            if (computer is Level strength && !game.IsOver && game.Position.SideToMove == Color.Black)
            {
                game.TryPlay(ComputerPlayer.ChooseMove(game, strength).ToUci(), out lastMove);
            }
            Console.WriteLine();
            Console.WriteLine(renderer.Render(game.Position, flipped));
            if (lastMove is not null)
            {
                Console.WriteLine($"  Last move: {lastMove}");
            }

            if (game.IsOver)
            {
                Console.WriteLine($"  {Describe(game)}  {game.Result}");
                Console.WriteLine($"  {game.ToPgnMovetext()}");
                Console.WriteLine("  Type 'undo' to take back a move, or 'quit'.");
            }
            else
            {
                string check = game.Position.IsInCheck() ? ", check!" : "";
                Console.WriteLine($"  {game.Position.SideToMove} to move{check}");
            }

            Console.Write("> ");
            string? input = Console.ReadLine();
            if (input is null)
            {
                return 0; // stdin closed
            }
            input = input.Trim();
            if (input.Length == 0)
            {
                continue;
            }

            switch (input.ToLowerInvariant())
            {
                case "quit" or "exit":
                    return 0;
                case "help":
                    Console.WriteLine(Help);
                    break;
                case "moves":
                    var sans = game.Position.LegalMoves().Select(m => Notation.ToSan(game.Position, m)).Order();
                    Console.WriteLine("  " + string.Join(" ", sans));
                    break;
                case "undo":
                    if (!game.Undo())
                    {
                        Console.WriteLine("  Nothing to undo.");
                    }
                    else if (computer is not null && game.Position.SideToMove == Color.Black)
                    {
                        game.Undo(); // the computer's move and the one it answered
                    }
                    lastMove = game.SanMoves.Count > 0 ? game.SanMoves[^1] : null;
                    break;
                case "fen":
                    Console.WriteLine("  " + game.Position.ToFen());
                    break;
                case "pgn":
                    Console.WriteLine("  " + game.ToPgnMovetext());
                    break;
                case "flip":
                    flipped = !flipped;
                    break;
                case "resign":
                    game.Resign();
                    break;
                default:
                    if (game.TryPlay(input, out string? san))
                    {
                        lastMove = san;
                    }
                    else
                    {
                        Console.WriteLine(game.IsOver
                            ? "  The game is over."
                            : $"  '{input}' is not a legal move here. Type 'moves' to see the options.");
                    }
                    break;
            }
        }
    }

    private static string Describe(Game game) => game.Status switch
    {
        GameStatus.Checkmate => $"Checkmate, {game.Position.SideToMove.Opposite()} wins.",
        GameStatus.Stalemate => "Stalemate, draw.",
        GameStatus.FiftyMoveRule => "Fifty moves without a capture or pawn move, draw.",
        GameStatus.ThreefoldRepetition => "Threefold repetition, draw.",
        GameStatus.InsufficientMaterial => "Insufficient material, draw.",
        GameStatus.Resigned => $"{game.Position.SideToMove} resigned.",
        _ => "",
    };
}
