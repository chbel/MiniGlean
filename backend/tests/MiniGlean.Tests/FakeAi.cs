using System.Runtime.CompilerServices;
using MiniGlean.Api.Ai;
using MiniGlean.Api.Domain;

namespace MiniGlean.Tests;

/// <summary>Deterministic stand-in: texts sharing words get similar vectors, and answers cite the first source.</summary>
public class FakeAi : IAiClient
{
    public bool IsConfigured => true;

    public Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct) => Task.FromResult(texts.Select(Embed).ToArray());

    public Task<string> CompleteAsync(IReadOnlyList<AiMessage> messages, int maxTokens, CancellationToken ct)
    {
        var (system, user) = (messages[0].Content, messages[^1].Content);
        if (system.Contains("You describe documents")) return Task.FromResult("""Sure! {"summary":"A test document.","questions":["What is it?"]}""");
        if (system.Contains("Decide whether")) return Task.FromResult(user.Contains("Zanzibar") ? """{"sufficient":true}""" : """{"sufficient":false,"query":"Zanzibar office"}""");
        var question = user[(user.LastIndexOf("Latest question: ") + 17)..];
        return Task.FromResult(question == "Hello" ? """{"queries":[]}""" : "no json here");
    }

    public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<AiMessage> messages, int maxTokens, [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Yield();
        if (messages[^1].Content.Contains("EXPLODE")) throw new AiUnavailableException("The free AI allowance is used up for now. Try again later.");
        yield return "Here is ";
        yield return messages[^1].Content.Contains("\n[1] ") ? "the answer [1]." : "nothing.";
    }

    private static float[] Embed(string text)
    {
        var vector = new float[Passage.EmbeddingSize];
        foreach (var word in text.ToLowerInvariant().Split([' ', '\n', '.', ',', '?', ':'], StringSplitOptions.RemoveEmptyEntries))
            vector[word.Aggregate(17, (h, c) => unchecked(h * 31 + c)) & 1023] += 1;
        var length = MathF.Sqrt(vector.Sum(x => x * x));
        return vector.Select(x => x / length).ToArray();
    }
}
