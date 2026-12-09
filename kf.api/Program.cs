using System.Text;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Infrastructure.Services.Crypto;
using KnightFight.Api.Infrastructure.Services.Images;
using KnightFight.Game.Management;
using KnightFight.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;
using Scalar.AspNetCore;

var importMode = args.FirstOrDefault() is "match-history-inventory" or "match-history-backfill";
var builder = WebApplication.CreateBuilder(importMode ? args[1..] : args);

if (importMode)
{
    var options = new DbContextOptionsBuilder<KfContext>().UseNpgsql(BuildConnectionString()).Options;
    using var cancellation = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        cancellation.Cancel();
    };
    Environment.ExitCode = await new LegacyMatchImporter(options, Console.Out)
        .RunAsync(args[0] == "match-history-backfill", cancellation.Token);
    return;
}

builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();

builder.Services.AddTransient<IAuthService, AuthService>();
builder.Services.AddSingleton<IOtpService, OtpService>();
builder.Services.AddSingleton<IOtpSeedsProvider, OtpSeedsProvider>();
builder.Services.AddSingleton<INewcomerNotificationService, NewcomerNotificationService>();
builder.Services.AddSingleton<IDefaultAvatarProvider, DefaultAvatarProvider>();
builder.Services.AddSingleton<IImageService, AvatarImageService>();

// Game services - the API is the first consumer of the kf.game engine.
builder.Services.AddSingleton<IMatchmaker, Matchmaker>();
builder.Services.AddSingleton<IGameManager>(_ => new GameManager());
builder.Services.AddSingleton<LobbyMatchService>();
builder.Services.AddSingleton<ILobbyMatchService>(services => services.GetRequiredService<LobbyMatchService>());
builder.Services.AddSingleton<IMatchEventBroker, MatchEventBroker>();
builder.Services.AddSingleton<MatchHistoryStore>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOptions<RatingOptions>().BindConfiguration("Rating")
    .Validate(options => double.IsFinite(options.InitialRating) &&
        double.IsFinite(options.KFactor) && options.KFactor > 0 &&
        options.PlacementMatches > 0 && options.PlacementOpponents > 0, "Invalid Elo rating configuration.")
    .ValidateOnStart();
builder.Services.AddSingleton<RatingService>();

// Command processing services
builder.Services.AddSingleton<ICommandProcessor, CommandProcessor>();
builder.Services.AddSingleton<IUdpCommandService, UdpCommandService>();
builder.Services.AddHostedService(provider =>
    (UdpCommandService)provider.GetRequiredService<IUdpCommandService>());

// Turn clock — paces the engine's turn loop over live matches
builder.Services.AddSingleton<ITurnService, TurnService>();
builder.Services.AddHostedService(provider =>
    (TurnService)provider.GetRequiredService<ITurnService>());

builder.Services.AddDbContextFactory<KfContext>(opt =>
{
    opt.UseNpgsql(BuildConnectionString(), BuildNpgsqlOptions());
});

builder.Services.RegisterApiEndpoints();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = AuthService.ISSUER,
            ValidAudience = AuthService.AUDIENCE,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(CryptoService.STATIC_KEY)),
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
    options.AddPolicy("Development", policy =>
        policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

var app = builder.Build();

await InitializeDatabaseAsync(app);

app.MapOpenApi("/api/openapi/{documentName}.json");
app.MapScalarApiReference("/api/scalar", options => options.WithOpenApiRoutePattern("/api/openapi/{documentName}.json"));
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/api/openapi/v1.json", "KnightFight API v1");
    options.RoutePrefix = "api/swagger";
    options.EnableTryItOutByDefault();
});

if (app.Environment.IsDevelopment())
    app.UseCors("Development");

app.UseAuthentication();
app.UseAuthorization();

app.MapApiEndpoints();

app.Run();
return;

string BuildConnectionString()
{
    var cs = builder.Configuration.GetConnectionString("DefaultConnection");
    return cs ?? BuildNpgsqlConnectionString().ConnectionString;
}

NpgsqlConnectionStringBuilder BuildNpgsqlConnectionString()
{
    var npgsqlConnectionStringBuilder = new NpgsqlConnectionStringBuilder
    {
        Host = Environment.GetEnvironmentVariable("POSTGRES_HOST") ?? builder.Configuration["POSTGRES_HOST"] ?? "localhost",
        Port = int.TryParse(Environment.GetEnvironmentVariable("POSTGRES_PORT") ?? builder.Configuration["POSTGRES_PORT"], out var p) ? p : 5432,
        Database = Environment.GetEnvironmentVariable("POSTGRES_DB") ?? builder.Configuration["POSTGRES_DB"] ?? "kf_db",
        Username = Environment.GetEnvironmentVariable("POSTGRES_USER") ?? builder.Configuration["POSTGRES_USER"] ?? "kf_user",
        Password = Environment.GetEnvironmentVariable("POSTGRES_PW") ?? builder.Configuration["POSTGRES_PW"] ?? throw new Exception("POSTGRES_PW Is not set"),
    };
    return npgsqlConnectionStringBuilder;
}

Action<NpgsqlDbContextOptionsBuilder>? BuildNpgsqlOptions()
{
    return npgsqlOptions =>
    {
        npgsqlOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorCodesToAdd: null);
    };
}

async Task InitializeDatabaseAsync(WebApplication webApplication)
{
    using var scope = webApplication.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<KfContext>();
    if (dbContext.Database.IsRelational())
    {
        await dbContext.Database.MigrateAsync();
        var importOptions = new DbContextOptionsBuilder<KfContext>().UseNpgsql(BuildConnectionString()).Options;
        if (await new LegacyMatchImporter(importOptions, Console.Out).RunAsync(true, includeImported: false) != 0)
            throw new InvalidOperationException("Match history backfill failed. See the startup import report.");

        await dbContext.Matches.Where(m => m.Lifecycle == MatchLifecycle.Active)
            .ExecuteUpdateAsync(updates => updates.SetProperty(m => m.Lifecycle,
                MatchLifecycle.Interrupted));
    }
    else
    {
        dbContext.Database.EnsureCreated();
    }
}

public partial class Program { }
