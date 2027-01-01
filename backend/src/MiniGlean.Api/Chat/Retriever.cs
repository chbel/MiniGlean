using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Ai;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace MiniGlean.Api.Chat;

public record SearchScope(Guid? CollectionId = null, Guid? DocumentId = null);
public record Hit(long PassageId, Guid DocumentId, string Title, int? Page, string Text);

/// <summary>
/// Hybrid search: meaning (vectors) finds paraphrases, words (full text) finds exact names and codes.
/// Reciprocal rank fusion then favours passages that rank well in several lists.
/// </summary>
public partial class Retriever(AppDbContext db, IAiClient ai)
{
    private const int Candidates = 24;
    private const int FusionConstant = 60;

    /// <summary>Beyond this cosine distance a passage is unrelated, even if it is the nearest one.</summary>
    private const double MaxDistance = 0.65;

    public async Task<List<Hit>> SearchAsync(IReadOnlyList<string> queries, SearchScope scope, int limit, CancellationToken ct)
    {
        var passages = db.Passages.Where(p => p.Document.Status == DocumentStatus.Ready);
        if (scope.CollectionId is { } collectionId) passages = passages.Where(p => p.Document.CollectionId == collectionId);
        if (scope.DocumentId is { } documentId) passages = passages.Where(p => p.DocumentId == documentId);

        var rankings = new List<List<long>>();
        var vectors = await ai.EmbedAsync(queries, ct);
        for (var i = 0; i < queries.Count; i++)
        {
            var vector = new Vector(vectors[i]);
            rankings.Add(await passages.Where(p => p.Embedding.CosineDistance(vector) < MaxDistance)
                .OrderBy(p => p.Embedding.CosineDistance(vector)).Take(Candidates).Select(p => p.Id).ToListAsync(ct));

            if (ToTsQuery(queries[i]) is { } words)
                rankings.Add(await passages.Where(p => p.SearchVector.Matches(EF.Functions.ToTsQuery("simple", words)))
                    .OrderByDescending(p => p.SearchVector.RankCoverDensity(EF.Functions.ToTsQuery("simple", words)))
                    .Take(Candidates).Select(p => p.Id).ToListAsync(ct));
        }

        var best = Fuse(rankings).Take(limit).ToList();
        var hits = await db.Passages.Where(p => best.Contains(p.Id))
            .Select(p => new Hit(p.Id, p.DocumentId, p.Document.Title, p.Page, p.Text)).ToDictionaryAsync(h => h.PassageId, ct);
        return best.Where(hits.ContainsKey).Select(id => hits[id]).ToList();
    }

    public static IEnumerable<long> Fuse(IEnumerable<List<long>> rankings) =>
        rankings.SelectMany(r => r.Select((id, rank) => (id, score: 1.0 / (FusionConstant + rank + 1))))
            .GroupBy(x => x.id).OrderByDescending(g => g.Sum(x => x.score)).ThenBy(g => g.Key).Select(g => g.Key);

    /// <summary>Any word may match. Keeping only letters and digits also makes the text safe as a tsquery.</summary>
    public static string? ToTsQuery(string text)
    {
        var words = Word().Matches(text.ToLowerInvariant()).Select(m => m.Value).Where(w => w.Length > 2 || w.Any(char.IsDigit)).Distinct().Take(16).ToList();
        return words.Count > 0 ? string.Join(" | ", words) : null;
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
