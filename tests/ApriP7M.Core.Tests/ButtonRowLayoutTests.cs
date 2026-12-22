using ApriP7M.Core.Ui;
using Xunit;

namespace ApriP7M.Core.Tests;

public class ButtonRowLayoutTests
{
    [Fact]
    public void NormalTextAndEnoughRoomKeepsRow()
        => Assert.False(ButtonRowLayout.ShouldStack(1.0, 900, 700));

    [Fact]
    public void NormalTextButNarrowStacks()
        => Assert.True(ButtonRowLayout.ShouldStack(1.0, 600, 700));

    [Fact]
    public void LargeTextAlwaysStacksEvenInWideWindow()
        => Assert.True(ButtonRowLayout.ShouldStack(1.5, 2000, 400));

    [Fact]
    public void NeededWidthGrowsWithTextScale()
    {
        // 700 px bastano a testo normale, ma a 125% ne servono 875.
        Assert.False(ButtonRowLayout.ShouldStack(1.0, 800, 700));
        Assert.True(ButtonRowLayout.ShouldStack(1.25, 800, 700));
    }

    [Fact]
    public void NotYetMeasuredKeepsRowAtNormalText()
        => Assert.False(ButtonRowLayout.ShouldStack(1.0, 0, 700));

    [Fact]
    public void ScaleBelowOneIsTreatedAsOne()
        => Assert.False(ButtonRowLayout.ShouldStack(0.5, 800, 700));
}
