using System.Text;
using System.Text.RegularExpressions;

namespace MiniGlean.Api.Documents;

/// <summary>
/// Some PDFs position words without storing spaces, so text comes out as "thosebuildingthemodels".
/// Word positions reveal the gaps but lose the reading order of columns, so they are only used to put spaces back.
/// </summary>
public static partial class GluedWords
{
    public static string Separate(string text, IReadOnlyList<string> words)
    {
        var known = words.ToHashSet();
        var joined = new StringBuilder();
        var starts = new HashSet<int>();
        foreach (var word in words)
        {
            starts.Add(joined.Length);
            joined.Append(word);
        }
        starts.Add(joined.Length);
        var all = joined.ToString();

        return Token().Replace(text, match =>
        {
            var token = match.Value;
            if (known.Contains(token)) return token;
            for (var at = all.IndexOf(token, StringComparison.Ordinal); at >= 0; at = all.IndexOf(token, at + 1, StringComparison.Ordinal))
            {
                if (!starts.Contains(at) || !starts.Contains(at + token.Length)) continue;
                var spaced = new StringBuilder(token);
                for (var i = token.Length - 1; i > 0; i--)
                    if (starts.Contains(at + i)) spaced.Insert(i, ' ');
                return spaced.ToString();
            }
            return token;
        });
    }

    [GeneratedRegex(@"\S{4,}")]
    private static partial Regex Token();
}
