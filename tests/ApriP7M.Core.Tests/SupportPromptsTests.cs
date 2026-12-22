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
        bool invitedThisSession = false)
        => new(successfulOpens, largeConversions, lastInviteUtc, optedOut, reviewAsked, invitedThisSession);

    // --- OptedOut: mai, tranne UpdateNotes (che resta solo testo nelle novità) ---

    [Fact]
    public void ShouldInvite_OptedOut_AfterSave_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 3, optedOut: true);

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterSave, state, now));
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

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterSave, state, now));
    }

    [Fact]
    public void ShouldInvite_NotInvitedThisSession_True()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 3, invitedThisSession: false);

        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterSave, state, now));
    }

    // --- AfterSave: SuccessfulOpens >= 3 e (SuccessfulOpens - 3) % 10 == 0, e almeno 7 giorni dall'ultimo invito ---

    [Fact]
    public void ShouldInvite_AfterSave_BelowThreshold_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 2);

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterSave, state, now));
    }

    [Fact]
    public void ShouldInvite_AfterSave_AtThreshold_True()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 3);

        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterSave, state, now));
    }

    [Fact]
    public void ShouldInvite_AfterSave_NotOnStep_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 12); // (12-3) % 10 == 9

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterSave, state, now));
    }

    [Fact]
    public void ShouldInvite_AfterSave_NextStep_True()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 13); // (13-3) % 10 == 0

        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterSave, state, now));
    }

    [Fact]
    public void ShouldInvite_AfterSave_LastInviteLessThan7DaysAgo_False()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 3, lastInviteUtc: now.AddDays(-6));

        Assert.False(SupportPrompts.ShouldInvite(SupportMoment.AfterSave, state, now));
    }

    [Fact]
    public void ShouldInvite_AfterSave_LastInvite7DaysAgoOrMore_True()
    {
        var now = DateTime.UtcNow;
        var state = State(successfulOpens: 13, lastInviteUtc: now.AddDays(-7));

        Assert.True(SupportPrompts.ShouldInvite(SupportMoment.AfterSave, state, now));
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
