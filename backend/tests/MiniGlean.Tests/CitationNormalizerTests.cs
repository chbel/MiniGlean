using MiniGlean.Api.Chat;

namespace MiniGlean.Tests;

public class CitationNormalizerTests
{
    [Theory]
    [InlineData("Yes 【2】.", "Yes [2].")]
    [InlineData("Yes 【2†L1-L4】 and 【3】", "Yes [2] and [3]")]
    [InlineData("Oui 【2】。 是的。", "Oui [2]. 是的。")]
    [InlineData("Plain [1] and † stay", "Plain [1] and † stay")]
    public void Rewrites_model_style_citations_even_when_split_across_tokens(string input, string expected)
    {
        Assert.Equal(expected, new CitationNormalizer().Next(input));
        var normalizer = new CitationNormalizer();
        Assert.Equal(expected, string.Concat(input.Select(c => normalizer.Next(c.ToString()))));
    }
}
