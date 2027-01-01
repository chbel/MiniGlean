using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Ai;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Controllers;

public record DayCount(DateOnly Day, int Questions);
public record CitedDocument(Guid Id, string Title, int Answers);
public record InsightsDto(int Documents, int Passages, int Members, int Questions, int WithoutSources, int Helpful, int NotHelpful,
    List<DayCount> Days, List<CitedDocument> TopDocuments);
public record StatusDto(bool AiReady);

[ApiController, Route("api")]
public class InsightsController(AppDbContext db, CurrentUser current, IAiClient ai) : ControllerBase
{
    private const int Days = 30;

    [HttpGet("status")]
    public StatusDto Status() => new(ai.IsConfigured);

    /// <summary>Totals only. Conversations stay private, so no question text or author is included.</summary>
    [HttpGet("insights"), Authorize(Policies.Admin)]
    public async Task<InsightsDto> Insights(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var since = today.AddDays(1 - Days).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var answers = await db.Messages.Where(m => m.Role == MessageRole.Assistant && m.CreatedAt >= since)
            .Select(m => new { m.CreatedAt, m.Helpful, m.CitedDocumentIds }).ToListAsync(ct);

        var perDay = answers.CountBy(a => DateOnly.FromDateTime(a.CreatedAt)).ToDictionary();
        var top = answers.SelectMany(a => a.CitedDocumentIds).CountBy(id => id).OrderByDescending(x => x.Value).Take(5).ToDictionary();
        var titles = await db.Documents.Where(d => top.Keys.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Title, ct);

        return new(
            await db.Documents.CountAsync(d => d.Status == DocumentStatus.Ready, ct),
            await db.Passages.CountAsync(ct),
            await db.Memberships.CountAsync(m => m.WorkspaceId == current.WorkspaceId, ct),
            answers.Count,
            answers.Count(a => a.CitedDocumentIds.Count == 0),
            answers.Count(a => a.Helpful == true),
            answers.Count(a => a.Helpful == false),
            Enumerable.Range(0, Days).Select(i => today.AddDays(i + 1 - Days)).Select(d => new DayCount(d, perDay.GetValueOrDefault(d))).ToList(),
            top.Where(t => titles.ContainsKey(t.Key)).Select(t => new CitedDocument(t.Key, titles[t.Key], t.Value)).ToList());
    }
}
