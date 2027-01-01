using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiniGlean.Api.Ai;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Chat;
using MiniGlean.Api.Common;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Controllers;

public record AskRequest([Required, StringLength(4000)] string Question, Guid? ConversationId, Guid? CollectionId, Guid? DocumentId, bool Deep);

[ApiController, Route("api/chat")]
public class ChatController(AppDbContext db, CurrentUser current, RagAgent agent, IAiClient ai, IOptions<JsonOptions> json, ILogger<ChatController> logger) : ControllerBase
{
    /// <summary>
    /// Streams server-sent events: conversation, step, sources, token, then done or error.
    /// Question and answer are saved together at the end, so a failed attempt leaves no half-finished conversation.
    /// </summary>
    [HttpPost, EnableRateLimiting(Policies.AiRateLimit)]
    public async Task Ask(AskRequest r, CancellationToken ct)
    {
        if (!ai.IsConfigured) throw new AiUnavailableException("AI is not set up yet. Ask your administrator to add the AI settings on the server.");

        var question = r.Question.Trim();
        var conversation = r.ConversationId is { } id
            ? await db.Conversations.FirstOrDefaultAsync(c => c.Id == id && c.UserId == current.UserId, ct) ?? throw ApiException.NotFound("Conversation")
            : new Conversation { UserId = current.UserId, Title = question.Length > 80 ? question[..79].TrimEnd() + "…" : question };
        var history = r.ConversationId is null ? [] : await LoadHistoryAsync(conversation.Id, ct);

        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache, no-transform";
        Response.Headers["X-Accel-Buffering"] = "no";
        var events = new EventWriter(Response, json.Value.JsonSerializerOptions, ct);
        await events.WriteAsync("conversation", new { conversation.Id, conversation.Title });

        var asked = new Message { Role = MessageRole.User, Content = question, ConversationId = conversation.Id };
        var (answer, sources) = (new StringBuilder(), new List<Source>());
        string? error = null;
        try
        {
            await agent.RunAsync(question, history, new SearchScope(r.CollectionId, r.DocumentId), r.Deep, answer, sources, events, ct);
            if (answer.Length == 0) error = "The model returned an empty answer. Try again.";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (ApiException e)
        {
            error = e.Message;
        }
        catch (Exception e)
        {
            logger.LogError(e, "Answering failed");
            error = "Something went wrong while answering. Try again.";
        }

        Message? reply = null;
        if (answer.Length > 0)
        {
            // Keep what was written even if the person pressed stop, so the conversation matches what they saw.
            reply = new Message
            {
                Role = MessageRole.Assistant,
                Content = answer.ToString(),
                ConversationId = conversation.Id,
                Sources = sources,
                CitedDocumentIds = RagAgent.CitedDocuments(answer.ToString(), sources),
            };
            conversation.UpdatedAt = DateTime.UtcNow;
            if (r.ConversationId is null) db.Conversations.Add(conversation);
            db.Messages.AddRange(asked, reply);
            await db.SaveChangesAsync(CancellationToken.None);
        }

        if (ct.IsCancellationRequested) return;
        if (error is not null) await events.WriteAsync("error", new { message = error });
        else await events.WriteAsync("done", new { messageId = reply!.Id });
    }

    private async Task<List<AiMessage>> LoadHistoryAsync(Guid conversationId, CancellationToken ct)
    {
        var recent = await db.Messages.Where(m => m.ConversationId == conversationId).OrderByDescending(m => m.Id).Take(8)
            .Select(m => new { m.Role, m.Content }).ToListAsync(ct);
        recent.Reverse();
        // Old source numbers mean nothing next to the new sources.
        return recent.Select(m => m.Role == MessageRole.User
            ? new AiMessage("user", m.Content)
            : new AiMessage("assistant", System.Text.RegularExpressions.Regex.Replace(m.Content, @"\[\d{1,2}\]", ""))).ToList();
    }

    private class EventWriter(HttpResponse response, JsonSerializerOptions options, CancellationToken ct) : IAnswerListener
    {
        public async Task WriteAsync(string name, object data)
        {
            await response.WriteAsync($"event: {name}\ndata: {JsonSerializer.Serialize(data, options)}\n\n", ct);
            await response.Body.FlushAsync(ct);
        }

        public Task StepAsync(string kind, string detail) => WriteAsync("step", new { kind, detail });
        public Task SourcesAsync(IReadOnlyList<Source> sources) => WriteAsync("sources", sources);
        public Task TokenAsync(string text) => WriteAsync("token", new { text });
    }
}
