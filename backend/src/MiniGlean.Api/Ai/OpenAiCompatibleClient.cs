using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Ai;

/// <summary>Talks to any OpenAI-compatible host of open-weight models, such as Cloudflare Workers AI or Groq.</summary>
public class OpenAiCompatibleClient(HttpClient http, IOptions<AiOptions> options, ILogger<OpenAiCompatibleClient> logger) : IAiClient
{
    private const int EmbeddingBatch = 32;
    private readonly AiOptions _options = options.Value;

    public bool IsConfigured => _options.Endpoint is not null && _options.ApiKey.Length > 0;

    public async Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
    {
        var vectors = new List<float[]>(texts.Count);
        foreach (var batch in texts.Chunk(EmbeddingBatch))
        {
            using var response = await SendAsync("embeddings", [new { model = _options.EmbeddingModel, input = batch }], ct);
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var items = json.RootElement.GetProperty("data").EnumerateArray()
                .Select(e => e.GetProperty("embedding").EnumerateArray().Select(n => n.GetSingle()).ToArray()).ToList();
            if (items.Count != batch.Length || items.Any(v => v.Length != Passage.EmbeddingSize))
                throw new AiUnavailableException($"The embedding model must return {Passage.EmbeddingSize} numbers per text. Check Ai__EmbeddingModel.");
            vectors.AddRange(items);
        }
        return [.. vectors];
    }

    public async Task<string> CompleteAsync(IReadOnlyList<AiMessage> messages, int maxTokens, CancellationToken ct)
    {
        using var response = await SendAsync("chat/completions", ChatBodies(messages, maxTokens, stream: false), ct);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<AiMessage> messages, int maxTokens, [EnumeratorCancellation] CancellationToken ct)
    {
        using var response = await SendAsync("chat/completions", ChatBodies(messages, maxTokens, stream: true), ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (!line.StartsWith("data:")) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") yield break;
            if (ReadDelta(data) is { Length: > 0 } text) yield return text;
        }
    }

    /// <summary>Reasoning models also stream their thinking in other fields; only "content" is the answer.</summary>
    private static string? ReadDelta(string data)
    {
        using var json = JsonDocument.Parse(data);
        return json.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0
            && choices[0].TryGetProperty("delta", out var delta)
            && delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String
            ? content.GetString() : null;
    }

    private object[] ChatBodies(IReadOnlyList<AiMessage> messages, int maxTokens, bool stream) =>
        new[] { _options.ChatModel, _options.FallbackChatModel }.Where(m => m.Length > 0).Select(model =>
        {
            var body = new Dictionary<string, object>
            {
                ["model"] = model,
                ["messages"] = messages.Select(m => new { role = m.Role, content = m.Content }),
                ["max_tokens"] = maxTokens,
                ["temperature"] = 0.2,
                ["stream"] = stream,
            };
            if (model.Contains("gpt-oss")) body["reasoning_effort"] = "low";
            return (object)body;
        }).ToArray();

    /// <summary>Tries each body in turn, twice, moving on when the host is busy, limited or failing.</summary>
    private async Task<HttpResponseMessage> SendAsync(string path, object[] bodies, CancellationToken ct)
    {
        if (!IsConfigured) throw new AiUnavailableException("AI is not set up yet. Add the Ai__CloudflareAccountId and Ai__ApiKey settings on the server.");

        HttpStatusCode? last = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (attempt > 0) await Task.Delay(TimeSpan.FromSeconds(1.5), ct);
            foreach (var body in bodies)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{_options.Endpoint}/{path}") { Content = JsonContent.Create(body) };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
                HttpResponseMessage response;
                try
                {
                    response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                }
                catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
                {
                    logger.LogWarning(e, "AI request to {Path} failed", path);
                    continue;
                }
                if (response.IsSuccessStatusCode) return response;

                last = response.StatusCode;
                var detail = await response.Content.ReadAsStringAsync(ct);
                response.Dispose();
                logger.LogWarning("AI request to {Path} returned {Status}: {Detail}", path, (int)last, detail.Length > 500 ? detail[..500] : detail);
                if (last is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    throw new AiUnavailableException("The AI provider rejected the server's API key.");
            }
        }
        throw new AiUnavailableException(last == HttpStatusCode.TooManyRequests
            ? "The free AI allowance is used up for now. Try again later."
            : "The AI provider is not responding. Try again in a moment.");
    }
}
