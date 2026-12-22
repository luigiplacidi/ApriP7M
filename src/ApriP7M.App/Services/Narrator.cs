using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;

namespace ApriP7M.App.Services;

/// <summary>
/// Fa dire all'Assistente vocale un testo appena comparso, anche se il focus
/// è altrove (per esempio sul documento appena aperto). Diverso da
/// LiveRegionChanged: dice proprio il testo dato, e si sceglie se può essere
/// scavalcato da un annuncio successivo.
/// </summary>
internal static class Narrator
{
    /// <param name="important">
    /// true: l'annuncio non viene scavalcato da altri (ImportantAll);
    /// false: vale l'ultimo arrivato (MostRecent).
    /// </param>
    public static void Notify(UIElement element, string text, bool important, string activityId)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        try
        {
            var peer = FrameworkElementAutomationPeer.FromElement(element)
                       ?? FrameworkElementAutomationPeer.CreatePeerForElement(element);
            peer?.RaiseNotificationEvent(
                AutomationNotificationKind.Other,
                important ? AutomationNotificationProcessing.ImportantAll : AutomationNotificationProcessing.MostRecent,
                text,
                activityId);
        }
        catch
        {
            // L'annuncio è un aiuto in più: se non riesce, il testo resta a schermo.
        }
    }
}
