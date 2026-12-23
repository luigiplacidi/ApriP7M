using System;
using ApriP7M.Core.Support;
using Xunit;

namespace ApriP7M.Core.Tests;

public class SupportPromptsTests
{
    private static SupportState State(
        int successfulOpens = 0,
        int largeConversions = 0,
        DateTime? lastInviteUtc = null,
        bool optedOut = false,
        bool reviewAsked = false,
        bool invitedThisSession = false,
        int opensAtLastInvite = 0)
        => new(successfulOpens, largeConversions, lastInviteUtc, optedOut, reviewAsked, invitedThisSession, opensAtLastInvite);

    // --- OptedOut: mai, tranne UpdateNotes (che resta solo testo nelle novità) ---

    [Fact]
    public void ShouldInvite_OptedOut_AfterUse_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 3, optedOut: true);

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterUse, state, now));
    }

    [Fact]
    public void ShouldInvite_OptedOut_UpdateNotes_StillTrue()
    {
        var now = DateTime.UtcNow;
        var state = State(optedOut: true);

        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.UpdateNotes, state, now));
    }

    // --- InvitedThisSession: mai un secondo invito nella stessa sessione ---

    [Fact]
    public void ShouldInvite_InvitedThisSession_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 3, invitedThisSession: true);

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterUse, state, now));
    }

    [Fact]
    public void ShouldInvite_NotInvitedThisSession_True()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 3, invitedThisSession: false);

        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterUse, state, now));
    }

    // --- AfterUse (dopo un salvataggio o una stampa): dal 3° documento aperto in
    // poi; dopo un invito, di nuovo solo con almeno 10 documenti in più e 7 giorni ---

    [Fact]
    public void ShouldInvite_AfterUse_BelowThreshold_False()
    {
        var now = DateTime.UtcNow;
        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterUse, State(successfulOpens: 2), now));
    }

    [Fact]
    public void ShouldInvite_AfterUse_AtThreshold_True()
    {
        var now = DateTime.UtcNow;
        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterUse, State(successfulOpens: 3), now));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(12)]
    public void ShouldInvite_AfterUse_PastThresholdNeverInvited_True(int opens)
    {
        // Prima la regola chiedeva ESATTAMENTE il 3°, 13°, 23° documento al
        // momento del salvataggio: chi salvava al 4° non vedeva mai l'invito.
        var now = DateTime.UtcNow;
        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterUse, State(successfulOpens: opens), now));
    }

    [Fact]
    public void ShouldInvite_AfterUse_TenMoreOpensAndAWeekLater_True()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 13, lastInviteUtc: now.AddDays(-7), opensAtLastInvite: 3);
        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterUse, state, now));
    }

    [Fact]
    public void ShouldInvite_AfterUse_FewerThanTenMoreOpens_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 12, lastInviteUtc: now.AddDays(-30), opensAtLastInvite: 3);
        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterUse, state, now));
    }

    [Fact]
    public void ShouldInvite_AfterUse_LessThanAWeekSinceLastInvite_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 40, lastInviteUtc: now.AddDays(-6), opensAtLastInvite: 3);
        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterUse, state, now));
    }
    // --- AfterLargeConversion: documentsInRun >= 10 e almeno 30 giorni dall'ultimo invito (o mai invitato) ---

    [Fact]
    public void ShouldInvite_AfterLargeConversion_FewerThan10Documents_False()
    {
        var now = DateTime.UtcNow;
        var state = State();

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterLargeConversion, state, now, documentsInRun: 9));
    }

    [Fact]
    public void ShouldInvite_AfterLargeConversion_AtLeast10Documents_NeverInvited_True()
    {
        var now = DateTime.UtcNow;
        var state = State();

        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterLargeConversion, state, now, documentsInRun: 10));
    }

    [Fact]
    public void ShouldInvite_AfterLargeConversion_LastInviteLessThan30DaysAgo_False()
    {
        var now = DateTime.UtcNow;
        var state = State(lastInviteUtc: now.AddDays(-29));

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterLargeConversion, state, now, documentsInRun: 10));
    }

    [Fact]
    public void ShouldInvite_AfterLargeConversion_LastInvite30DaysAgoOrMore_True()
    {
        var now = DateTime.UtcNow;
        var state = State(lastInviteUtc: now.AddDays(-30));

        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterLargeConversion, state, now, documentsInRun: 10));
    }

    // --- ReviewRequest: una volta sola, quando SuccessfulOpens >= 5 e !ReviewAsked ---

    [Fact]
    public void ShouldInvite_ReviewRequest_BelowThreshold_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 4);

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.ReviewRequest, state, now));
    }

    [Fact]
    public void ShouldInvite_ReviewRequest_AtThresholdAndNotAsked_True()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 5);

        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.ReviewRequest, state, now));
    }

    [Fact]
    public void ShouldInvite_ReviewRequest_AlreadyAsked_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 10, reviewAsked: true);

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.ReviewRequest, state, now));
    }
}
