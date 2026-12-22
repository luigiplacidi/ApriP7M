namespace ApriP7M.Core.Support;

/// <summary>
/// Fotografia dello stato del sostegno al progetto al momento della decisione:
/// le preferenze salvate (<c>AppSettings</c>) più il flag "già invitato in
/// questa sessione", che vive solo in memoria e non si salva mai su disco.
/// </summary>
public sealed record SupportState(
    int SuccessfulOpens,
    int LargeConversions,
    DateTime? LastInviteUtc,
    bool OptedOut,
    bool ReviewAsked,
    bool InvitedThisSession);

/// <summary>Momento in cui si valuta se proporre il sostegno al progetto.</summary>
public enum SupportMoment
{
    /// <summary>Dopo un salvataggio riuscito in anteprima.</summary>
    AfterSave,

    /// <summary>Dopo una conversione in blocco con molti documenti.</summary>
    AfterLargeConversion,

    /// <summary>Nelle novità della barra di aggiornamento: solo una frase, non un invito vero e proprio.</summary>
    UpdateNotes,

    /// <summary>Richiesta di recensione nativa del Microsoft Store.</summary>
    ReviewRequest
}

/// <summary>
/// Decide SE e QUANDO proporre il sostegno al progetto (caffè, recensione).
/// Nessuna regola invasiva: mai alla prima apertura, mai due volte nella
/// stessa sessione, sempre rispettata la scelta "Non mostrare più" — tranne
/// per <see cref="SupportMoment.UpdateNotes"/>, che non è un invito ma una
/// semplice frase nelle novità e resta anche per chi ha disattivato gli inviti.
/// </summary>
public static class SupportPrompts
{
    // Soglia di documenti in un'unica conversione per considerarla "grande".
    public const int LargeConversionThreshold = 10;

    private const int AfterSaveMinOpens = 3;
    private const int AfterSaveStep = 10;
    private static readonly TimeSpan AfterSaveMinInterval = TimeSpan.FromDays(7);
    private static readonly TimeSpan AfterLargeConversionMinInterval = TimeSpan.FromDays(30);
    private const int ReviewRequestMinOpens = 5;

    public static bool ShouldInvite(SupportMoment moment, SupportState s, DateTime utcNow, int documentsInRun = 0)
    {
        // Le novità dell'aggiornamento riportano sempre la stessa frase: non è
        // un invito da poter rifiutare, quindi ignora opt-out e sessione.
        if (moment == SupportMoment.UpdateNotes)
        {
            return true;
        }

        if (s.OptedOut || s.InvitedThisSession)
        {
            return false;
        }

        return moment switch
        {
            SupportMoment.AfterSave => ShouldInviteAfterSave(s, utcNow),
            SupportMoment.AfterLargeConversion => ShouldInviteAfterLargeConversion(s, utcNow, documentsInRun),
            SupportMoment.ReviewRequest => s.SuccessfulOpens >= ReviewRequestMinOpens && !s.ReviewAsked,
            _ => false
        };
    }

    /// <summary>Prima volta alla 3ª apertura riuscita, poi ogni 10, non più spesso di una volta a settimana.</summary>
    private static bool ShouldInviteAfterSave(SupportState s, DateTime utcNow)
    {
        if (s.SuccessfulOpens < AfterSaveMinOpens || (s.SuccessfulOpens - AfterSaveMinOpens) % AfterSaveStep != 0)
        {
            return false;
        }

        return s.LastInviteUtc is null || utcNow - s.LastInviteUtc.Value >= AfterSaveMinInterval;
    }

    /// <summary>Solo dopo almeno 10 documenti in un'unica conversione, non più spesso di una volta al mese.</summary>
    private static bool ShouldInviteAfterLargeConversion(SupportState s, DateTime utcNow, int documentsInRun)
    {
        if (documentsInRun < LargeConversionThreshold)
        {
            return false;
        }

        return s.LastInviteUtc is null || utcNow - s.LastInviteUtc.Value >= AfterLargeConversionMinInterval;
    }
}
