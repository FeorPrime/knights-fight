using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KnightFight.Api.Infrastructure;

public sealed class KfContextDesignFactory : IDesignTimeDbContextFactory<KfContext>
{
    public KfContext CreateDbContext(string[] args)
    {
        // Schema generation requires provider metadata only. Applying a migration
        // requires an explicit connection supplied to the EF command.
        var options = new DbContextOptionsBuilder<KfContext>()
            .UseNpgsql("Host=localhost;Port=1;Database=knightfight_design")
            .Options;
        return new KfContext(options);
    }
}
