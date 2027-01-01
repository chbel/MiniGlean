using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Chat;

namespace MiniGlean.Api.Controllers;

[ApiController, Route("api/search")]
public class SearchController(Retriever retriever) : ControllerBase
{
    [HttpGet, EnableRateLimiting(Policies.AiRateLimit)]
    public Task<List<Hit>> Search([Required, StringLength(300)] string q, Guid? collectionId, CancellationToken ct) =>
        retriever.SearchAsync([q.Trim()], new SearchScope(collectionId), 20, ct);
}
