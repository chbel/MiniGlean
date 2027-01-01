using MiniGlean.Api.Common;

namespace MiniGlean.Api.Ai;

public record AiMessage(string Role, string Content);

public class AiUnavailableException(string message) : ApiException(503, message);

public interface IAiClient
{
    bool IsConfigured { get; }
    Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct);
    Task<string> CompleteAsync(IReadOnlyList<AiMessage> messages, int maxTokens, CancellationToken ct);
    IAsyncEnumerable<string> StreamAsync(IReadOnlyList<AiMessage> messages, int maxTokens, CancellationToken ct);
}

public class AiOptions
{
    /// <summary>Shortcut for Cloudflare Workers AI. BaseUrl wins when both are set.</summary>
    public string CloudflareAccountId { get; set; } = "";
    /// <summary>Any OpenAI-compatible API, ending in /v1.</summary>
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string ChatModel { get; set; } = "";
    /// <summary>Lighter model used when the main one is busy or over its limit.</summary>
    public string FallbackChatModel { get; set; } = "";
    public string EmbeddingModel { get; set; } = "";

    public string? Endpoint =>
        BaseUrl.Length > 0 ? BaseUrl.TrimEnd('/')
        : CloudflareAccountId.Length > 0 ? $"https://api.cloudflare.com/client/v4/accounts/{CloudflareAccountId}/ai/v1"
        : null;
}
