using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Features.Health;

public sealed class HealthGet(IDbContextFactory<KfContext> factory) : GetEndpoint(ApiMap.HEALTH)
{
    [Tags("Health")]
    [EndpointSummary("Check API readiness")]
    public override async Task<IResult> Handler()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await using var context = await factory.CreateDbContextAsync();
        try
        {
            return await context.Database.CanConnectAsync(timeout.Token)
                ? Results.Text("online")
                : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
