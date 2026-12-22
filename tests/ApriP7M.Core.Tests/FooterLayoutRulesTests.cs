using ApriP7M.Core.Ui;
using Xunit;

namespace ApriP7M.Core.Tests;

public class FooterLayoutRulesTests
{
    [Fact]
    public void ButtonsAndHintFitSideBySide()
        => Assert.Equal(FooterLayout.Beside, FooterLayoutRules.Decide(1000, 480, 240, hasHint: true, spacing: 12));

    [Fact]
    public void HintGoesAboveWhenOnlyButtonsFit()
        => Assert.Equal(FooterLayout.HintAbove, FooterLayoutRules.Decide(650, 480, 240, hasHint: true, spacing: 12));

    [Fact]
    public void ButtonsStayInARowAtTheirNaturalWidthWhenTheyFit()
        => Assert.Equal(FooterLayout.HintAbove, FooterLayoutRules.Decide(480, 480, 240, hasHint: true, spacing: 12));

    [Fact]
    public void ButtonsGoToAColumnOnlyWhenTheyDoNotFit()
        => Assert.Equal(FooterLayout.Column, FooterLayoutRules.Decide(479, 480, 240, hasHint: true, spacing: 12));

    [Fact]
    public void WithoutHintButtonsStayBesideWhenTheyFit()
        => Assert.Equal(FooterLayout.Beside, FooterLayoutRules.Decide(500, 480, 240, hasHint: false, spacing: 12));

    [Fact]
    public void NotYetMeasuredKeepsTheRow()
        => Assert.Equal(FooterLayout.Beside, FooterLayoutRules.Decide(0, 480, 240, hasHint: true, spacing: 12));
}
