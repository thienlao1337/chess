using System.Text;
using Chess.Engine;

namespace Chess.Cli;

/// <summary>Draws the board with Unicode pieces; with colour on, uses 24-bit ANSI square colours.</summary>
public sealed class BoardRenderer
{
    private const string Reset = "\u001b[0m";
    private const string LightSquare = "\u001b[48;2;240;217;181m";
    private const string DarkSquare = "\u001b[48;2;181;136;99m";
    private const string WhiteInk = "\u001b[38;2;255;255;255m";
    private const string BlackInk = "\u001b[38;2;20;20;20m";

    private readonly bool color;

    public BoardRenderer(bool color)
    {
        this.color = color;
    }

    public string Render(Position position, bool flipped)
    {
        var sb = new StringBuilder();
        string files = flipped ? "    h  g  f  e  d  c  b  a" : "    a  b  c  d  e  f  g  h";
        sb.AppendLine(files);

        for (int row = 0; row < 8; row++)
        {
            int rank = flipped ? row : 7 - row;
            sb.Append(' ').Append(rank + 1).Append(' ');
            for (int col = 0; col < 8; col++)
            {
                int file = flipped ? 7 - col : col;
                int square = Square.At(file, rank);
                Piece piece = position[square];
                bool light = ((file + rank) & 1) == 1;

                if (color)
                {
                    sb.Append(light ? LightSquare : DarkSquare);
                    sb.Append(piece.Color == Color.White ? WhiteInk : BlackInk);
                    sb.Append(' ').Append(piece.IsEmpty ? ' ' : Glyph(piece, solid: true)).Append(' ');
                    sb.Append(Reset);
                }
                else
                {
                    sb.Append(' ').Append(piece.IsEmpty ? (light ? '·' : ' ') : Glyph(piece, solid: false)).Append(' ');
                }
            }
            sb.Append(' ').Append(rank + 1).AppendLine();
        }
        sb.Append(files);
        return sb.ToString();
    }

    /// <summary>
    /// With colour, every piece uses the solid glyph and the ink colour tells the sides apart
    /// (outline glyphs are too thin on most terminal fonts). Without colour, the classic
    /// white/black glyph pairs carry the side.
    /// </summary>
    private static char Glyph(Piece piece, bool solid)
    {
        bool whiteGlyph = !solid && piece.Color == Color.White;
        return piece.Type switch
        {
            PieceType.King => whiteGlyph ? '♔' : '♚',
            PieceType.Queen => whiteGlyph ? '♕' : '♛',
            PieceType.Rook => whiteGlyph ? '♖' : '♜',
            PieceType.Bishop => whiteGlyph ? '♗' : '♝',
            PieceType.Knight => whiteGlyph ? '♘' : '♞',
            PieceType.Pawn => whiteGlyph ? '♙' : '♟',
            _ => ' ',
        };
    }
}
