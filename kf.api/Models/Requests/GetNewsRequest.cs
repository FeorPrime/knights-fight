using Microsoft.AspNetCore.Mvc;

namespace KnightFight.Api.Models.Requests;

public record GetNewsRequest
{
    [FromQuery(Name = "limit")]
    public int? Limit { get; init; }
}
