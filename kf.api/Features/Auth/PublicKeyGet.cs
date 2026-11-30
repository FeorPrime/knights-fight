using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services.Crypto;

namespace KnightFight.Api.Features.Auth;

public class PublicKeyGet() : GetEndpoint(ApiMap.Auth.GET_PUBLIC_KEY)
{
    [Tags("Auth")]
    [EndpointSummary("provides public key for encrypted endpoints")]
    [EndpointDescription("provides public key for encrypted endpoints")]
    public override async Task<IResult> Handler()
    {
        try
        {
            // The key is awaited and wrapped: the SDK and both clients read the
            // PEM from a "result" field. Passing the Task<string> itself to
            // Results.Ok serializes the Task, not the key.
            var pem = await CryptoService.GetPublicKeyPem();
            return Results.Ok(new { result = pem });
        }
        catch (Exception exception)
        {
            return Results.Problem(exception.Message, statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}