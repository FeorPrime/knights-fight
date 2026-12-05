using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Models;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Infrastructure.Services.Crypto;
using KnightFight.Api.Models.Requests;
using KnightFight.Api.Models.Responses;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace KnightFight.Api.Features.Auth;

public class AuthGetTokens(IAuthService authService, IOtpService otpService, IOtpSeedsProvider seedsProvider, IDbContextFactory<KfContext> factory, ILogger<AuthGetTokens> logger, IHttpContextAccessor httpContextAccessor, IConfiguration configuration)
    : EncryptedPostEndpoint<AuthTokenRequest>(ApiMap.Auth.LOGIN)
{
    private const string USER_NOT_ALLOWED = "User not allowed!";

    private async Task<ExceptResult<AuthTokenResponse>> GetAuthToken(AuthTokenRequest request, string? publicKey, KfContext kfc)
    {
        //1. Check user creds
        var challenger = await kfc.Challengers.SingleOrDefaultAsync(ch => ch.ChallengerName == request.ChallengerName);
        if (challenger is null || challenger.Secret != await CryptoService.GetHash(request.Secret) || string.IsNullOrEmpty(publicKey) || string.IsNullOrEmpty(request.Secret))
        {
            return ExceptResult<AuthTokenResponse>.Failure(USER_NOT_ALLOWED);
        }
        
        //2. Generate token
        var jwtToken = authService.GenerateToken(challenger);
        var otpSeed = otpService.GenerateOtpSeed();
        var token = "JWT:" + jwtToken + "__OTP:" + otpSeed;
        
        var seedIsStored = await seedsProvider.ForceAdd(challenger.ChallengerName, otpSeed);
        
        if (seedIsStored.IsError)
        {
            return ExceptResult<AuthTokenResponse>.Failure(seedIsStored.Problem);
        }

        //3. Encrypt key with users public key
        var result = await CryptoService.Encrypt(publicKey, token);
        
        var advertisedHost = configuration["UdpSettings:AdvertisedHost"];
        var host = string.IsNullOrWhiteSpace(advertisedHost)
            ? httpContextAccessor.HttpContext!.Request.Host.Host
            : advertisedHost.Trim();
        var udpAddress = await ResolveUdpAddress(host);

        return ExceptResult<AuthTokenResponse>.Success(result with { UdpHost = udpAddress });
    }

    private static async Task<string> ResolveUdpAddress(string host)
    {
        if (IPAddress.TryParse(host, out var address)) return address.ToString();

        var addresses = await Dns.GetHostAddressesAsync(host);
        return addresses.FirstOrDefault(candidate => candidate.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.ToString()
               ?? addresses.FirstOrDefault()?.ToString()
               ?? throw new InvalidOperationException($"The API host '{host}' did not resolve to an IP address.");
    }

    [Tags("Auth")]
    [EndpointSummary("Provides encrypted JWT and OTP credentials and the UDP host for a challenger")]
    [EndpointDescription("Provides encrypted JWT and OTP credentials and the UDP host for a challenger")]
    public override async Task<IResult> Handler([FromBody] EncryptedRequest data)
    {
        return await base.Handler(data);
    }
    
    protected override async Task<IResult> Handle(AuthTokenRequest request, string? openPayload)
    {
        await using var kfc = await factory.CreateDbContextAsync();

        var result = await GetAuthToken(request, openPayload, kfc);

        if (result.IsSuccess)
        {
            if(logger.IsEnabled(LogLevel.Information)) logger.LogInformation("Token generated successfully");
            return Results.Ok(result);
        }

        if (logger.IsEnabled(LogLevel.Error)) logger.LogError("Token generation failed :{Problem}",result.Problem);
        
        return Results.Forbid();
    }
}
