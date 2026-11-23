namespace Recipes.Api.Tests;

public class TextNormalizerTests
{
    [Theory]
    [InlineData("Šaltibarščiai", "saltibarsciai")]
    [InlineData("ŠALTI", "salti")]
    [InlineData("Ąžuolas ėjo į ūką", "azuolas ejo i uka")]   // every Lithuanian accented letter type
    [InlineData("chocolate cake", "chocolate cake")]         // plain text stays the same
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void ForSearch_removes_accents_and_lowercases(string input, string expected)
    {
        var result = TextNormalizer.ForSearch(input);

        Assert.Equal(expected, result);
    }
}