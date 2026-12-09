using Microsoft.AspNetCore.Mvc;

namespace KnightFight.Api.Models.Requests;

public record GetLeaderboardRequest
{
    [FromQuery(Name = "ladder")]
    public string? Ladder { get; init; }

    [FromQuery(Name = "limit")]
    public int? Limit { get; init; }

    [FromQuery]
    public string? Period { get; init; }
    [FromQuery(Name = "sort")]
    public string? Sort { get; init; }
    [FromQuery(Name = "search")]
    public string? Search { get; init; }
}
