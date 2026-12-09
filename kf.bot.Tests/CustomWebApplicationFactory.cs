using KnightFight.Api.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KnightFight.Bot.Tests;

public class CustomWebApplicationFactory : WebApplicationFactory<KfContext>
{
    private readonly string _dbName = Guid.NewGuid().ToString();

    public CustomWebApplicationFactory() => UseKestrel(0);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["UdpSettings:Port"] = "0",
            ["TurnSettings:IntervalMs"] = "250",
            ["Lobby:FreeForAllEnabled"] = "true",
            ["Lobby:WaitSeconds"] = "1",
            ["Lobby:PollIntervalMs"] = "25"
        }));

        builder.ConfigureServices(services =>
        {
            var descriptors = services.Where(d =>
                d.ServiceType == typeof(DbContextOptions<KfContext>) ||
                d.ServiceType == typeof(IDbContextFactory<KfContext>) ||
                d.ServiceType == typeof(KfContext) ||
                d.ServiceType.Namespace?.StartsWith("Microsoft.EntityFrameworkCore") == true ||
                d.ServiceType.Namespace?.StartsWith("Npgsql.EntityFrameworkCore") == true).ToList();
            foreach (var descriptor in descriptors) services.Remove(descriptor);
            services.AddDbContextFactory<KfContext>(options => options.UseInMemoryDatabase(_dbName));
        });
    }
}
