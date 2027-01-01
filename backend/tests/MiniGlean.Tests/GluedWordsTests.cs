using MiniGlean.Api.Documents;

namespace MiniGlean.Tests;

public class GluedWordsTests
{
    private static readonly string[] Words = ["those", "building", "the", "models.", "Page", "11", "therefore"];

    [Theory]
    [InlineData("thosebuildingthemodels.\nPage 11", "those building the models.\nPage 11")]
    [InlineData("therefore", "therefore")]
    [InlineData("buildingthemod", "buildingthemod")]
    public void Puts_back_missing_spaces_and_changes_nothing_else(string text, string expected) =>
        Assert.Equal(expected, GluedWords.Separate(text, Words));
}
