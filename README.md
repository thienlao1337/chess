# Console Chess (C# / .NET 8)

[![CI](https://github.com/thienlao1337/chess/actions/workflows/ci.yml/badge.svg)](https://github.com/thienlao1337/chess/actions/workflows/ci.yml)

A complete chess rules engine with a two-player terminal UI. Every rule of the game is implemented
and checked against the published **perft** reference counts, the standard test for chess move generators.

![Chess in the terminal: Italian Game, Black to move, with the list of legal moves](docs/chess.png)

```bash
dotnet run --project src/Chess.Cli
dotnet run --project src/Chess.Cli -- --fen "r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1"
dotnet test
```

## What the engine does

- **Full legal move generation**: all piece moves, castling on both sides (not out of, through, or into check),
  en passant, promotion and underpromotion, pins and discovered checks.
- **Game end**: checkmate, stalemate, threefold repetition, the fifty-move rule, insufficient material
  (including same-coloured bishops), resignation.
- **Notation**: reads and writes FEN; writes SAN with correct disambiguation (`Nbd2`, `R1a3`) and `+`/`#`;
  exports PGN movetext; accepts input as `e2e4`, `e2 e4`, `e7e8q`, `Nf3`, `exd5` or `O-O`.
- **Undo** and a board that can be flipped.

## How it is verified

Perft counts every leaf of the legal move tree to a given depth. A single wrong rule anywhere changes the
number, so matching the [published values](https://www.chessprogramming.org/Perft_Results) for these positions
is strong evidence that move generation is correct:

| Position | Depth | Nodes | What it stresses |
|---|---|---:|---|
| Starting position | 4 | 197,281 | baseline |
| "Kiwipete" | 3 | 97,862 | castling with attacked squares, pins, en passant |
| Position 3 | 4 | 43,238 | en passant that would expose the king |
| Position 4 | 3 | 9,467 | promotions with capture, checks |
| Position 5 | 3 | 62,379 | promotion with discovered check |
| Position 6 | 3 | 89,890 | dense middlegame |

On top of perft, 37 rule tests cover the cases perft can't see: SAN output, draw rules, FEN validation (impossible positions are rejected),
castling rights after a rook is captured, input parsing and undo. 48 tests in total, run by GitHub Actions on every push.

## Design

```
src/
  Chess.Engine/        class library, no I/O
    Types.cs           pieces, squares (a1 = 0 … h8 = 63), moves, castling flags
    Position.cs        immutable position: FEN, attack detection, move generation, Apply, perft
    Notation.cs        SAN writer and a parser for SAN and coordinate input
    Game.cs            history, undo, result and draw rules, PGN
  Chess.Cli/           terminal UI: 24-bit colour board, commands
  Tetris/              a small falling-blocks game (see below)
tests/
  Chess.Engine.Tests/  xUnit: perft + rule tests
```

- **The engine knows nothing about the console.** The UI only calls `Game.TryPlay`, `Position.LegalMoves`
  and `Notation`, so the same library could sit behind a web API or a GUI.
- **Positions are immutable.** `Apply(move)` returns a new position, which makes undo a list pop and
  legality checks trivial: play the move, then ask whether your own king is attacked. A make/unmake
  design with bitboards would be faster; for a two-player game the simple version is fast enough
  (perft 4 from the start runs in well under a second) and much easier to get right.
- **Legal = pseudo-legal minus moves that leave the king in check.** One rule replaces a dozen special cases
  for pins, checks and en passant discoveries.
- The en passant square is recorded only when a capture is actually possible, so identical positions get
  identical FENs and threefold repetition is detected correctly.

Turn colour off with `--no-color` or the `NO_COLOR` environment variable; the board then uses the classic
outline/solid glyph pairs.

## Tetris

![Tetris](docs/tetris.png)

A minimal falling-blocks game in the same solution: three shapes, line clears, 100 points per row.
`←` / `→` move, `↓` drops faster, `Q` quits.

```bash
dotnet run --project src/Tetris
```

## Requirements

[.NET 8 SDK](https://dotnet.microsoft.com/download)
