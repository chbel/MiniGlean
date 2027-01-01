using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Common;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Controllers;

public record ConversationDto(Guid Id, string Title, bool Pinned, DateTime UpdatedAt);
public record MessageDto(Guid Id, MessageRole Role, string Content, List<Source> Sources, bool? Helpful, DateTime CreatedAt);
public record ConversationDetailDto(Guid Id, string Title, bool Pinned, List<MessageDto> Messages);
public record UpdateConversationRequest([Required, StringLength(120)] string Title, bool Pinned);
public record FeedbackRequest(bool? Helpful);

[ApiController, Route("api/conversations")]
public class ConversationsController(AppDbContext db, CurrentUser current) : ControllerBase
{
    private IQueryable<Conversation> Mine => db.Conversations.Where(c => c.UserId == current.UserId);

    [HttpGet]
    public Task<List<ConversationDto>> List(CancellationToken ct) =>
        Mine.OrderByDescending(c => c.Pinned).ThenByDescending(c => c.UpdatedAt).Take(100)
            .Select(c => new ConversationDto(c.Id, c.Title, c.Pinned, c.UpdatedAt)).ToListAsync(ct);

    [HttpGet("{id:guid}")]
    public async Task<ConversationDetailDto> Get(Guid id, CancellationToken ct)
    {
        var conversation = await Mine.AsNoTracking().Include(c => c.Messages.OrderBy(m => m.Id)).FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw ApiException.NotFound("Conversation");
        return new(conversation.Id, conversation.Title, conversation.Pinned,
            conversation.Messages.Select(m => new MessageDto(m.Id, m.Role, m.Content, m.Sources, m.Helpful, m.CreatedAt)).ToList());
    }

    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateConversationRequest r, CancellationToken ct) =>
        await Mine.Where(c => c.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Title, r.Title.Trim()).SetProperty(c => c.Pinned, r.Pinned), ct) > 0
            ? NoContent() : throw ApiException.NotFound("Conversation");

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await Mine.Where(c => c.Id == id).ExecuteDeleteAsync(ct) > 0 ? NoContent() : throw ApiException.NotFound("Conversation");

    [HttpPut("messages/{messageId:guid}/feedback")]
    public async Task<IActionResult> Feedback(Guid messageId, FeedbackRequest r, CancellationToken ct) =>
        await db.Messages.Where(m => m.Id == messageId && m.Role == MessageRole.Assistant && m.Conversation.UserId == current.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Helpful, r.Helpful), ct) > 0
            ? NoContent() : throw ApiException.NotFound("Message");
}
