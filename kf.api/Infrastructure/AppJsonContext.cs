using System.Text.Json;
using System.Text.Json.Serialization;
using KnightFight.Api.Models.Requests;
using KnightFight.Api.Models.Responses;

namespace KnightFight.Api.Infrastructure;

[JsonSerializable(typeof(CreateChallengerRequest))]
[JsonSerializable(typeof(CreateChallengerResponse))]
[JsonSerializable(typeof(AuthTokenRequest))]
[JsonSerializable(typeof(ChallengerItemResponse))]
[JsonSerializable(typeof(PagedChallengersResponse))]
[JsonSerializable(typeof(ChallengerNewcomerEvent))]
[JsonSerializable(typeof(GetLeaderboardRequest))]
[JsonSerializable(typeof(RankedChallengerResponse))]
[JsonSerializable(typeof(List<RankedChallengerResponse>))]
[JsonSerializable(typeof(RankedChallengerResponse[]))]
[JsonSerializable(typeof(EquipmentWinRateDto))]
[JsonSerializable(typeof(EquipmentStatsResponse))]
[JsonSerializable(typeof(ChallengerStatsResponse))]
[JsonSerializable(typeof(RatingHistoryResponse))]
[JsonSerializable(typeof(MatchDto))]
[JsonSerializable(typeof(List<MatchDto>))]
[JsonSerializable(typeof(MatchDto[]))]
[JsonSerializable(typeof(LobbyPlayerDto))]
[JsonSerializable(typeof(List<LobbyPlayerDto>))]
[JsonSerializable(typeof(LobbyPlayerDto[]))]
[JsonSerializable(typeof(LobbyStatusResponse))]
[JsonSerializable(typeof(LobbyJoinRequest))]
[JsonSerializable(typeof(LobbyJoinResponse))]
[JsonSerializable(typeof(OpenDuelResponse))]
[JsonSerializable(typeof(OpenDuelResponse[]))]
[JsonSerializable(typeof(MatchStateDto))]
[JsonSerializable(typeof(FighterStateDto))]
[JsonSerializable(typeof(BonusStateDto))]
[JsonSerializable(typeof(PositionDto))]
[JsonSerializable(typeof(MatchEventDto))]
[JsonSerializable(typeof(MatchEventFrameDto))]
[JsonSerializable(typeof(NewsItemDto))]
[JsonSerializable(typeof(List<NewsItemDto>))]
[JsonSerializable(typeof(NewsItemDto[]))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
public partial class AppJsonContext : JsonSerializerContext;
