using Chess.Engine;

namespace Chess.Engine.Tests;

public class RulesTests
{
    private static Game Play(params string[] moves)
    {
        var game = new Game();
        foreach (string m in moves)
        {
            Assert.True(game.TryPlay(m, out _), $"'{m}' should be legal after {game.ToPgnMovetext()}");
        }
        return game;
    }

    [Fact]
    public void Fen_round_trips()
    {
        const string fen = "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1";
        Assert.Equal(fen, Position.FromFen(fen).ToFen());
        Assert.Equal(Position.StartFen, Position.Start.ToFen());
    }

    [Fact]
    public void Fen_with_four_fields_defaults_the_clocks()
    {
        Position p = Position.FromFen("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq -");
        Assert.Equal(0, p.HalfmoveClock);
        Assert.Equal(1, p.FullmoveNumber);
    }

    [Theory]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP w KQkq - 0 1")]   // 7 ranks
    [InlineData("rnbqkbnr/pppppppp/9/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1")] // 9 squares
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR x KQkq - 0 1")] // bad side
    [InlineData("8/8/8/8/8/8/8/8 w - - 0 1")]                              // no kings
    [InlineData("4k3/8/8/8/8/8/8/4K2K w - - 0 1")]                         // two white kings
    [InlineData("P3k3/8/8/8/8/8/8/4K3 w - - 0 1")]                         // pawn on the last rank
    [InlineData("4k2R/8/8/8/8/8/8/4K3 w - - 0 1")]                         // black in check, white to move
    [InlineData("4k3/8/8/8/8/8/8/4K3 w - e3 0 1")]                         // en passant on the wrong rank
    [InlineData("4k3/8/8/8/8/8/8/4K3 w - - -5 1")]                         // negative halfmove clock
    [InlineData("4k3/8/8/8/8/8/8/4K3 w - - x 1")]                          // non-numeric clock
    [InlineData("4k3/8/8/8/8/8/8/4K3 w - - 0 0")]                          // fullmove starts at 1
    public void Invalid_fen_is_rejected(string fen) =>
        Assert.Throws<FormatException>(() => Position.FromFen(fen));

    [Fact]
    public void Castling_rights_without_the_king_or_rook_at_home_are_dropped()
    {
        Position p = Position.FromFen("r3k3/8/8/8/8/8/8/4K2R w KQkq - 0 1");
        Assert.Equal(CastlingRights.WhiteKingside | CastlingRights.BlackQueenside, p.Castling);
        Assert.Equal("r3k3/8/8/8/8/8/8/4K2R w Kq - 0 1", p.ToFen());
    }

    [Fact]
    public void Scholars_mate_is_checkmate_and_white_wins()
    {
        Game game = Play("e4", "e5", "Bc4", "Nc6", "Qh5", "Nf6", "Qxf7");
        Assert.Equal(GameStatus.Checkmate, game.Status);
        Assert.Equal("1-0", game.Result);
        Assert.Equal("1. e4 e5 2. Bc4 Nc6 3. Qh5 Nf6 4. Qxf7# 1-0", game.ToPgnMovetext());
    }

    [Fact]
    public void Fools_mate_is_checkmate_and_black_wins()
    {
        Game game = Play("f3", "e5", "g4", "Qh4");
        Assert.Equal(GameStatus.Checkmate, game.Status);
        Assert.Equal("0-1", game.Result);
        Assert.Equal("Qh4#", game.SanMoves[^1]);
    }

    [Fact]
    public void Stalemate_is_a_draw()
    {
        // Black king on a8 has no moves and is not in check.
        var game = new Game(Position.FromFen("k7/8/1Q6/8/8/8/8/7K b - - 0 1"));
        Assert.Equal(GameStatus.Stalemate, game.Status);
        Assert.Equal("1/2-1/2", game.Result);
    }

    [Fact]
    public void Both_castling_moves_are_generated_and_move_the_rook()
    {
        Position p = Position.FromFen("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1");
        var game = new Game(p);

        Assert.True(game.TryPlay("O-O", out string? san));
        Assert.Equal("O-O", san);
        Assert.Equal(new Piece(PieceType.King, Color.White), game.Position["g1"]);
        Assert.Equal(new Piece(PieceType.Rook, Color.White), game.Position["f1"]);
        Assert.True(game.Position["h1"].IsEmpty);

        Assert.True(game.TryPlay("e8c8", out san));
        Assert.Equal("O-O-O", san);
        Assert.Equal(new Piece(PieceType.Rook, Color.Black), game.Position["d8"]);
        Assert.Equal(CastlingRights.None, game.Position.Castling);
    }

    [Fact]
    public void Cannot_castle_out_of_or_through_check()
    {
        // Black rook on f8 covers f1: kingside castling would pass through an attacked square.
        Position through = Position.FromFen("4kr2/8/8/8/8/8/8/R3K2R w KQ - 0 1");
        Assert.DoesNotContain(through.LegalMoves(), m => m.IsCastle && Square.Name(m.To) == "g1");
        Assert.Contains(through.LegalMoves(), m => m.IsCastle && Square.Name(m.To) == "c1");

        // Black rook on e8 gives check: no castling at all.
        Position inCheck = Position.FromFen("4r1k1/8/8/8/8/8/8/R3K2R w KQ - 0 1");
        Assert.DoesNotContain(inCheck.LegalMoves(), m => m.IsCastle);
    }

    [Fact]
    public void Capturing_a_rook_on_its_home_square_removes_that_castling_right()
    {
        // White bishop on b7 takes the rook on a8.
        Position p = Position.FromFen("r3k2r/1B6/8/8/8/8/8/4K3 w kq - 0 1");
        Move capture = Notation.Parse(p, "Bxa8")!.Value;
        Assert.Equal(CastlingRights.BlackKingside, p.Apply(capture).Castling);
    }

    [Fact]
    public void En_passant_capture_removes_the_passed_pawn()
    {
        Game game = Play("e4", "a6", "e5", "d5");
        Assert.Equal("d6", Square.Name(game.Position.EnPassantSquare!.Value));

        Assert.True(game.TryPlay("exd6", out string? san));
        Assert.Equal("exd6", san);
        Assert.True(game.Position["d5"].IsEmpty);
        Assert.Equal(new Piece(PieceType.Pawn, Color.White), game.Position["d6"]);
    }

    [Fact]
    public void En_passant_square_is_only_recorded_when_a_capture_is_possible()
    {
        Game game = Play("e4");
        Assert.Null(game.Position.EnPassantSquare);
        Assert.Equal("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1", game.Position.ToFen());
    }

    [Fact]
    public void Promotion_defaults_to_queen_and_accepts_underpromotion()
    {
        Position p = Position.FromFen("8/P6k/8/8/8/8/8/K7 w - - 0 1");

        Move queen = Notation.Parse(p, "a7a8")!.Value;
        Assert.Equal(PieceType.Queen, queen.Promotion);

        Move knight = Notation.Parse(p, "a8=N")!.Value;
        Assert.Equal(PieceType.Knight, knight.Promotion);
        Assert.Equal("a8=N", Notation.ToSan(p, knight));
        Assert.Equal(4, p.LegalMoves().Count(m => m.Promotion != PieceType.None));
    }

    [Fact]
    public void San_disambiguates_by_file_then_rank()
    {
        // Knights on b1 and f3 can both reach d2.
        Position files = Position.FromFen("4k3/8/8/8/8/5N2/8/1N2K3 w - - 0 1");
        Assert.Equal("Nbd2", Notation.ToSan(files, Notation.Parse(files, "b1d2")!.Value));

        // Rooks on a1 and a5 share a file, so the rank is used.
        Position ranks = Position.FromFen("4k3/8/8/R7/8/8/8/R3K3 w - - 0 1");
        Assert.Equal("R1a3", Notation.ToSan(ranks, Notation.Parse(ranks, "a1a3")!.Value));
    }

    [Fact]
    public void A_pinned_piece_cannot_move_off_the_pin()
    {
        // White knight on e2 is pinned to the king by the rook on e8.
        Position p = Position.FromFen("4r1k1/8/8/8/8/8/4N3/4K3 w - - 0 1");
        Assert.DoesNotContain(p.LegalMoves(), m => Square.Name(m.From) == "e2");
    }

    [Fact]
    public void Threefold_repetition_is_a_draw()
    {
        Game game = Play("Nf3", "Nf6", "Ng1", "Ng8", "Nf3", "Nf6", "Ng1", "Ng8");
        Assert.Equal(GameStatus.ThreefoldRepetition, game.Status);
        Assert.Equal("1/2-1/2", game.Result);
    }

    [Fact]
    public void Fifty_move_rule_is_a_draw()
    {
        var game = new Game(Position.FromFen("4k3/8/8/8/8/8/8/R3K3 w - - 100 80"));
        Assert.Equal(GameStatus.FiftyMoveRule, game.Status);
    }

    [Theory]
    [InlineData("4k3/8/8/8/8/8/8/4K3 w - - 0 1", true)]      // K v K
    [InlineData("4k3/8/8/8/8/8/8/2B1K3 w - - 0 1", true)]    // K+B v K
    [InlineData("4k3/8/8/8/8/8/8/1N2K3 w - - 0 1", true)]    // K+N v K
    [InlineData("2b1k3/8/8/8/8/8/8/2B1K3 w - - 0 1", false)] // bishops on opposite colours
    [InlineData("3bk3/8/8/8/8/8/8/2B1K3 w - - 0 1", true)]   // bishops on the same colour
    [InlineData("4k3/8/8/8/8/8/8/1NN1K3 w - - 0 1", false)]  // two knights: mate is possible
    [InlineData("4k3/8/8/8/8/8/P7/4K3 w - - 0 1", false)]    // a pawn can promote
    public void Insufficient_material(string fen, bool expected) =>
        Assert.Equal(expected, Position.FromFen(fen).HasInsufficientMaterial());

    [Fact]
    public void Illegal_input_is_rejected_without_changing_the_game()
    {
        var game = new Game();
        Assert.False(game.TryPlay("e2e5", out _));
        Assert.False(game.TryPlay("Ke2", out _));
        Assert.False(game.TryPlay("hello", out _));
        Assert.Empty(game.SanMoves);
        Assert.Equal(Position.StartFen, game.Position.ToFen());
    }

    [Fact]
    public void Undo_restores_the_previous_position()
    {
        Game game = Play("e4", "e5");
        Assert.True(game.Undo());
        Assert.Equal("e4", Assert.Single(game.SanMoves));
        Assert.Equal(Color.Black, game.Position.SideToMove);
    }

    [Fact]
    public void Resigning_ends_the_game_and_undo_takes_it_back()
    {
        Game game = Play("e4");
        game.Resign(); // Black to move, Black resigns
        Assert.Equal(GameStatus.Resigned, game.Status);
        Assert.Equal("1-0", game.Result);
        Assert.False(game.TryPlay("e5", out _));

        Assert.True(game.Undo());
        Assert.Equal(GameStatus.InProgress, game.Status);
    }
}
