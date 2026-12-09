using KnightFight.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Infrastructure;

public class KfContext(DbContextOptions<KfContext> options) : DbContext(options)
{
    public DbSet<ChallengerModel> Challengers => Set<ChallengerModel>();
    public DbSet<StoredMatchTurn> StoredMatchTurns => Set<StoredMatchTurn>();

    public DbSet<PersistedMatch> Matches => Set<PersistedMatch>();
    public DbSet<MatchParticipant> MatchParticipants => Set<MatchParticipant>();
    public DbSet<MatchTurn> MatchTurns => Set<MatchTurn>();
    public DbSet<MatchResult> MatchResults => Set<MatchResult>();
    public DbSet<MatchItemUse> MatchItemUses => Set<MatchItemUse>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ConfigureMatches(modelBuilder);
        modelBuilder.Entity<StoredMatchTurn>().HasKey(t => new { t.MatchId, t.TurnNumber });
        
        modelBuilder.Entity<ChallengerModel>()
            .ToTable("Challengers", table => table.HasCheckConstraint(
                "CK_Challengers_Avatar_SingleSource",
                "(\"AvatarBlob\" IS NOT NULL AND \"DefaultAvatarIndex\" IS NULL) OR (\"AvatarBlob\" IS NULL AND \"DefaultAvatarIndex\" IS NOT NULL)"));

        // Apply config to every entity inheriting BaseEntity
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(BaseModel).IsAssignableFrom(entityType.ClrType)) continue;
            modelBuilder.Entity(entityType.ClrType)
                .Property(nameof(BaseModel.CreatedAt))
                .IsRequired();

            modelBuilder.Entity(entityType.ClrType)
                .Property(nameof(BaseModel.UpdatedAt))
                .IsRequired();
        }
        
    }
    
    private static void ConfigureMatches(ModelBuilder modelBuilder)
    {
        var match = modelBuilder.Entity<PersistedMatch>();
        match.ToTable("Matches", table => table.HasCheckConstraint(
            "CK_Matches_Lifecycle", """ "Lifecycle" IN ('Active', 'Finished', 'Interrupted') """));
        match.Property(m => m.Lifecycle).HasConversion<string>();
        match.Property(m => m.InitialSnapshotJson).HasColumnType("jsonb");
        match.HasIndex(m => new { m.StartedAt, m.Id });
        match.HasOne<MatchTurn>().WithMany()
            .HasForeignKey(m => new { m.Id, m.LatestTurnNumber })
            .OnDelete(DeleteBehavior.Restrict);

        var participant = modelBuilder.Entity<MatchParticipant>();
        participant.ToTable("MatchParticipants", table => table.HasCheckConstraint(
            "CK_MatchParticipants_Slot", """ "Slot" IN (1, 2, 3, 4) """));
        participant.HasKey(p => new { p.MatchId, p.Slot });
        participant.HasOne<PersistedMatch>().WithMany().HasForeignKey(p => p.MatchId);
        participant.HasOne<ChallengerModel>().WithMany().HasForeignKey(p => p.ChallengerId)
            .OnDelete(DeleteBehavior.SetNull);

        var turn = modelBuilder.Entity<MatchTurn>();
        turn.ToTable("MatchTurns", table =>
        {
            table.HasCheckConstraint("CK_MatchTurns_Number", """ "TurnNumber" >= 0 """);
            table.HasCheckConstraint("CK_MatchTurns_Version", """ "PayloadVersion" > 0 """);
        });
        turn.HasKey(t => new { t.MatchId, t.TurnNumber });
        turn.HasOne<PersistedMatch>().WithMany().HasForeignKey(t => t.MatchId)
            .OnDelete(DeleteBehavior.Restrict);
        turn.Property(t => t.PayloadJson).HasColumnType("jsonb");

        var result = modelBuilder.Entity<MatchResult>();
        result.ToTable("MatchResults", table =>
        {
            table.HasCheckConstraint("CK_MatchResults_Outcome", """ "Outcome" IN (0, 1, 2, 3, 4) """);
            table.HasCheckConstraint("CK_MatchResults_Credit", """
                ("Fighter1CreditedId" IS NULL AND "Fighter2CreditedId" IS NULL)
                OR ("Fighter1CreditedId" IS NOT NULL AND "Fighter2CreditedId" IS NOT NULL
                    AND "Fighter1CreditedId" <> "Fighter2CreditedId")
                """);
        });
        result.HasKey(r => r.MatchId);
        result.HasOne<MatchTurn>().WithMany()
            .HasForeignKey(r => new { r.MatchId, r.TerminalTurnNumber })
            .OnDelete(DeleteBehavior.Restrict);

        var itemUse = modelBuilder.Entity<MatchItemUse>();
        itemUse.ToTable("MatchItemUses", table =>
        {
            table.HasCheckConstraint("CK_MatchItemUses_Slot", "\"FighterSlot\" IN (1, 2, 3, 4)");
            table.HasCheckConstraint("CK_MatchItemUses_Category", "\"Category\" IN ('Weapon', 'Offhand', 'Bonus')");
        });
        itemUse.Property(use => use.Category).HasConversion<string>();
        itemUse.HasKey(use => new { use.MatchId, use.FighterSlot, use.Category, use.ItemName });
        itemUse.HasOne<MatchParticipant>().WithMany()
            .HasForeignKey(use => new { use.MatchId, Slot = use.FighterSlot })
            .OnDelete(DeleteBehavior.Cascade);
        itemUse.HasIndex(use => new { use.Category, use.ItemName });
    }

    public override int SaveChanges()
    {
        ApplyTimestamps();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyTimestamps();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void ApplyTimestamps()
    {
        var now = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<BaseModel>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.UpdatedAt = now;
                    break;

                case EntityState.Modified:
                    // Prevent accidental overwrite
                    entry.Property(nameof(BaseModel.CreatedAt)).IsModified = false;
                    entry.Entity.UpdatedAt = now;
                    break;
            }
        }
    }
}
