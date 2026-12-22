using ApriP7M.Core.Ui;
using Xunit;

namespace ApriP7M.Core.Tests;

public class ItalianCountTextTests
{
    // "i" o "gli" davanti a un numero, secondo come lo si pronuncia.
    [Theory]
    [InlineData(2, "i")]
    [InlineData(7, "i")]
    [InlineData(8, "gli")]
    [InlineData(10, "i")]
    [InlineData(11, "gli")]
    [InlineData(12, "i")]
    [InlineData(18, "i")]
    [InlineData(80, "gli")]
    [InlineData(89, "gli")]
    [InlineData(110, "i")]
    [InlineData(800, "gli")]
    [InlineData(1000, "i")]
    [InlineData(8000, "gli")]
    [InlineData(11000, "gli")]
    public void DefiniteArticle_FollowsTheSpokenNumber(int count, string expected) =>
        Assert.Equal(expected, ItalianCountText.DefiniteArticle(count));

    [Fact]
    public void ThePlural_PutsArticleAndCountTogether() =>
        Assert.Equal("gli 8 documenti", ItalianCountText.Plural(8, "documenti"));
}
