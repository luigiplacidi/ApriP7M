using ApriP7M.Core.Settings;
using ApriP7M.Core.Support;

namespace ApriP7M.App.Services;

/// <summary>
/// Collega le regole di <see cref="SupportPrompts"/> (in Core, testabili senza
/// la UI) con lo stato vero dell'app: le preferenze salvate in
/// <c>AppSettings</c> più il flag "già invitato in questa sessione", che vive
/// solo in memoria e si azzera a ogni avvio. Un solo punto, così i chiamanti
/// (anteprima, conversione in blocco, barra di aggiornamento, apertura) non
/// devono ricostruire lo stato ciascuno a modo suo.
/// </summary>
public static class SupportSessionState
{
    // Non persistito: un secondo invito non deve comparire nella stessa
    // sessione anche se, per qualche motivo, le regole in AppSettings lo
    // permetterebbero di nuovo.
    public static bool InvitedThisSession { get; private set; }

    public static SupportState Build(AppSettings settings) => new(
        settings.SuccessfulOpenCount,
        settings.LargeConversionCount,
        settings.LastSupportInviteUtc,
        settings.SupportPromptOptOut,
        settings.ReviewRequested,
        InvitedThisSession,
        settings.SupportOpensAtLastInvite);

    /// <summary>
    /// Da chiamare quando un invito (caffè o recensione, non la semplice frase
    /// nelle novità) è stato davvero mostrato all'utente: aggiorna la data
    /// dell'ultimo invito e segna la sessione. Il chiamante salva le impostazioni.
    /// </summary>
    public static void MarkInvited(AppSettings settings)
    {
        InvitedThisSession = true;
        settings.LastSupportInviteUtc = DateTime.UtcNow;
        settings.SupportOpensAtLastInvite = settings.SuccessfulOpenCount;
    }
}
