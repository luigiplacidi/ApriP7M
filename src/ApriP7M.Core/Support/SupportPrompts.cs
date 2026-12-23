namespace ApriP7M.Core.Support;

/// <summary>
/// Fotografia dello stato del sostegno al progetto al momento della decisione:
/// le preferenze salvate (<c>AppSettings</c>) più il flag "già invitato in
/// questa sessione", che vive solo in memoria e non si salva mai su disco.
/// <see cref="OpensAtLastInvite"/> è quanti documenti erano stati aperti
/// all'ultimo invito (0 se mai invitato o con impostazioni di versioni precedenti).
/// </summary>
public sealed record SupportState(
    int SuccessfulOpens,
    int LargeConversions,
    DateTime? LastInviteUtc,
    bool OptedOut,
    bool ReviewAsked,
    bool InvitedThisSession,
    int OpensAtLastInvite = 0);

/// <summary>Momento in cui si valuta se proporre il sostegno al progetto.</summary>
public enum SupportMoment
{
    /// <summary>
    /// Dopo un salvataggio o una stampa in anteprima: il documento è servito.
    /// Mai all'apertura, perché sembrerebbe il prezzo per vederlo.
    /// </summary>
    AfterUse,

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

    private const int AfterUseMinOpens = 3;
    private const int AfterUseMoreOpens = 10;
    private static readonly TimeSpan AfterUseMinInterval = TimeSpan.FromDays(7);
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
            SupportMoment.AfterUse => ShouldInviteAfterUse(s, utcNow),
            SupportMoment.AfterLargeConversion => ShouldInviteAfterLargeConversion(s, utcNow, documentsInRun),
            SupportMoment.ReviewRequest => s.SuccessfulOpens >= ReviewRequestMinOpens && !s.ReviewAsked,
            _ => false
        };
    }

    /// <summary>
    /// La prima volta dal 3° documento aperto in poi (mai al primo). Dopo un
    /// invito, di nuovo solo con almeno 10 documenti aperti in più e almeno una
    /// settimana di distanza: chi apre un file ogni tanto lo vede di rado.
    /// </summary>
    private static bool ShouldInviteAfterUse(SupportState s, DateTime utcNow)
    {
        if (s.SuccessfulOpens < AfterUseMinOpens)
        {
            return false;
        }

        if (s.LastInviteUtc is null)
        {
            return true;
        }

        return utcNow - s.LastInviteUtc.Value >= AfterUseMinInterval
            && s.SuccessfulOpens - s.OpensAtLastInvite >= AfterUseMoreOpens;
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
