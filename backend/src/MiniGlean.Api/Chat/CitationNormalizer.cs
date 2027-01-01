using System.Text;

namespace MiniGlean.Api.Chat;

/// <summary>
/// gpt-oss sometimes cites in its own style, such as 【2】 or 【2†L1-L4】, and may end that sentence with "。".
/// Rewrites those to [2] and "." while the answer streams.
/// </summary>
public class CitationNormalizer
{
    private bool _inside;
    private bool _skipping;
    private bool _afterCitation;

    public string Next(string token)
    {
        var text = new StringBuilder(token.Length);
        foreach (var c in token)
        {
            if (c == '【') (_inside, _skipping) = (true, false);
            else if (_inside && c == '†') _skipping = true;

            if (c == '】') (_inside, _skipping) = (false, false);
            if (!_skipping) text.Append(c switch { '【' => '[', '】' => ']', '。' when _afterCitation => '.', _ => c });
            _afterCitation = c is '】' or ']';
        }
        return text.ToString();
    }
}
