namespace MiniGlean.Api.Documents;

public record Chunk(int? Page, string Text);

/// <summary>Cuts pages into overlapping passages, preferring to end at a paragraph, line, sentence or word.</summary>
public static class Chunker
{
    public const int MaxLength = 1000;
    public const int Overlap = 150;
    private static readonly string[] Boundaries = ["\n\n", "\n", ". ", "? ", "! ", "؟ ", "; ", " "];

    public static List<Chunk> Split(IEnumerable<PageText> pages)
    {
        var chunks = new List<Chunk>();
        foreach (var page in pages)
        {
            var start = 0;
            while (start < page.Text.Length)
            {
                var end = FindEnd(page.Text, start);
                var text = page.Text[start..end].Trim();
                if (text.Length > 0) chunks.Add(new(page.Number, text));
                if (end == page.Text.Length) break;
                start = FindOverlapStart(page.Text, start, end);
            }
        }
        return chunks;
    }

    private static int FindEnd(string text, int start)
    {
        if (text.Length - start <= MaxLength) return text.Length;
        var window = text.AsSpan(start, MaxLength);
        foreach (var boundary in Boundaries)
        {
            // Ignore boundaries in the first half, which would make needlessly small passages.
            var at = window.LastIndexOf(boundary);
            if (at >= MaxLength / 2) return start + at + boundary.Length;
        }
        var end = start + MaxLength;
        return char.IsLowSurrogate(text[end]) ? end - 1 : end;
    }

    private static int FindOverlapStart(string text, int start, int end)
    {
        var from = Math.Max(start + 1, end - Overlap);
        var space = text.AsSpan(from, end - from).IndexOfAny(' ', '\n');
        return space >= 0 && from + space + 1 < end ? from + space + 1 : end;
    }
}
