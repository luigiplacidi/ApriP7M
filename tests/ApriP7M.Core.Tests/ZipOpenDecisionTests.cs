using ApriP7M.Core.Batch;
using Xunit;

namespace ApriP7M.Core.Tests;

public class ZipOpenDecisionTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(50, true)]
    public void AsksOnlyWhenMoreThanOneDocument(int count, bool ask)
        => Assert.Equal(ask, ZipOpenDecision.ShouldAsk(count));

    [Fact]
    public void QuestionThatCannotBeShownFallsBackToOpening()
        => Assert.Equal(ZipOpenAction.OpenHere, ZipOpenDecision.Resolve(ZipQuestionOutcome.NotShown));

    [Fact]
    public void UserChoicesAreHonoured()
    {
        Assert.Equal(ZipOpenAction.ConvertAll, ZipOpenDecision.Resolve(ZipQuestionOutcome.ConvertAll));
        Assert.Equal(ZipOpenAction.OpenHere, ZipOpenDecision.Resolve(ZipQuestionOutcome.OpenHere));
        Assert.Equal(ZipOpenAction.Nothing, ZipOpenDecision.Resolve(ZipQuestionOutcome.Cancelled));
    }
}
