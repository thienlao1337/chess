# Chess (C# / .NET 10)

[![CI](https://github.com/thienlao1337/chess/actions/workflows/ci.yml/badge.svg)](https://github.com/thienlao1337/chess/actions/workflows/ci.yml)

Chess in the browser and in the terminal, on a rules engine and a computer opponent written from scratch.
Play the computer on three levels, or send a friend a link: the ASP.NET Core server checks every move and
both boards update live. The move generator is verified against the published **perft** counts.

![A game against the computer in the browser](docs/web.jpg)

```bash
dotnet run --project src/Chess.Web     # http://localhost:5080
```

or without the .NET SDK:

```bash
docker build -t chess . && docker run --rm -p 8080:8080 -v chess:/data chess     # http://localhost:8080
```

<table>
<tr>
<td width="68%"><img src="docs/lobby.jpg" alt="Start page: choose the computer's strength and your colour, or create a link for a friend"></td>
<td><img src="docs/phone.jpg" alt="The same game on a phone, dark theme, seen from Black's side"></td>
</tr>
</table>

## The web version

- **Moves** by dragging, by two clicks or with the keyboard; screen readers hear every square.
- **Against the computer**: hints and taking moves back. **With a friend**: one link, no accounts; everyone after
  the second player watches.
- Step through the game with the arrow keys, save it as PGN. Light and dark theme, phone to desktop.

### How it works

```
browser ── POST /api/games/{id}/moves ──▶ GameService ──▶ SQLite (moves in UCI notation)
   ▲                                        │      │
   └── Server-Sent Events ◀── GameFeed ◀────┘      └──▶ ComputerQueue ──▶ ComputerOpponent (search)
```

- **The server owns the rules.** The browser gets the list of legal moves with every state and only shows them.
  The stored moves are the truth, the position is replayed from them.
- **A move is answered at once**; the computer thinks in a background service on at most half of the cores, and its
  reply arrives over the event stream. After a restart the service looks for games that still wait for an answer.
- **No lost or doubled moves.** Every request says which half-move it belongs to, and a version column makes sure
  that only one of two simultaneous writers wins; the other one gets `409 Conflict`.
- **Seats, not accounts.** Whoever takes a colour receives a random token; the database keeps its SHA-256 hash only.
- Rate limits per address, a strict Content-Security-Policy, problem details for errors, OpenAPI at `/openapi/v1.json`,
  a health check at `/healthz`. The front end is plain JavaScript modules, without a build step or dependencies.

## The computer opponent

`Search` is an iterative-deepening alpha-beta (principal variation) search with a transposition table keyed by
Zobrist hashes, a quiescence search for captures, and move ordering by remembered move, captures and killer moves.
The evaluation counts material and piece placement. It visits about a million positions per second on one core.

| Level | What it does |
|---|---|
| Easy | one move ahead, then picks at random among the moves that are nearly as good |
| Medium | three half-moves ahead plus all captures |
| Hard | as deep as it gets in 1.2 seconds, usually 6 or 7 half-moves |

## In the terminal

```bash
dotnet run --project src/Chess.Cli                        # two players
dotnet run --project src/Chess.Cli -- --computer medium   # you play White
dotnet run --project src/Chess.Cli -- --fen "r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1"
```

![Chess in the terminal: Italian Game, Black to move, with the list of legal moves](docs/chess.png)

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

On top of perft, rule tests cover what perft cannot see: SAN output, draw rules, FEN validation (impossible positions are rejected),
castling rights after a rook is captured, input parsing and undo. The search has to find known mates, keep a won game won and
avoid stalemate. The API tests run the real application with a real database file: two people playing to checkmate, six browsers
racing for one seat, the same move sent six times, a restart in the middle of the computer's turn.

```bash
dotnet test                      # engine and API
node --test tests/web/*.mjs      # the browser's own logic
```

## Design

```
src/
  Chess.Engine/        class library, no I/O
    Types.cs           pieces, squares (a1 = 0 … h8 = 63), moves, castling flags
    Position.cs        immutable position: FEN, attack detection, move generation, Apply, perft
    Notation.cs        SAN writer and a parser for SAN and coordinate input
    Game.cs            history, undo, result and draw rules, PGN
    Search.cs          the computer's search; Evaluation.cs, Zobrist.cs, ComputerPlayer.cs
  Chess.Web/           ASP.NET Core: REST API, event stream, SQLite, the web page in wwwroot
  Chess.Cli/           terminal UI: 24-bit colour board, commands
  Tetris/              a small falling-blocks game (see below)
tests/
  Chess.Engine.Tests/  perft, rules, search
  Chess.Web.Tests/     the API, end to end
  web/                 browser logic
```

- **The engine knows nothing about its users.** The terminal and the web API call the same few methods:
  `Game.TryPlay`, `Position.LegalMoves`, `Notation` and `ComputerPlayer`.
- **Positions are immutable.** `Apply(move)` returns a new position, which makes undo a list pop and
  legality checks trivial: play the move, then ask whether your own king is attacked. A make/unmake
  design with bitboards would be faster; this one is much easier to get right, and still fast enough
  for the computer to look six half-moves ahead.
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

[.NET 10 SDK](https://dotnet.microsoft.com/download), or Docker for the web version.
