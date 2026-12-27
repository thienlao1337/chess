using Chess.Engine;
using Microsoft.EntityFrameworkCore;

namespace Chess.Web.Data;

/// <summary>One stored game. The moves are the truth; the position is replayed from them.</summary>
public sealed class GameRecord
{
    public required string Id { get; init; }

    /// <summary>Moves in UCI notation, separated by spaces.</summary>
    public string Moves { get; set; } = "";

    /// <summary>SHA-256 of the secret that lets a browser move this colour. Null: the seat is free or the computer's.</summary>
    public string? WhiteTokenHash { get; set; }

    public string? BlackTokenHash { get; set; }

    /// <summary>The colour the computer plays, or null in a game between two people.</summary>
    public Color? ComputerColor { get; init; }

    public Level? Level { get; init; }

    public Color? ResignedBy { get; set; }

    /// <summary>Kept next to the moves so unfinished games can be found without replaying all of them.</summary>
    public bool IsOver { get; set; }

    /// <summary>Counts up with every change; two writers cannot both save version n + 1.</summary>
    public int Version { get; set; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; set; }
}

public sealed class ChessDbContext(DbContextOptions<ChessDbContext> options) : DbContext(options)
{
    public DbSet<GameRecord> Games => Set<GameRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<GameRecord>(game =>
        {
            game.Property(g => g.Id).HasMaxLength(16);
            game.Property(g => g.WhiteTokenHash).HasMaxLength(64);
            game.Property(g => g.BlackTokenHash).HasMaxLength(64);
            game.Property(g => g.ComputerColor).HasConversion<string>().HasMaxLength(8);
            game.Property(g => g.Level).HasConversion<string>().HasMaxLength(8);
            game.Property(g => g.ResignedBy).HasConversion<string>().HasMaxLength(8);
            game.Property(g => g.Version).IsConcurrencyToken();
            game.HasIndex(g => new { g.IsOver, g.ComputerColor });
        });
}
