using ApriP7M.Core.Invoice;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ApriP7M.App.Services;

/// <summary>
/// Protezioni per i file che l'utente salva dal contenuto di un documento
/// (allegati, contenuto estratto da un .p7m): arrivano da chi ha mandato la
/// fattura, quindi vanno trattati come file scaricati da Internet.
/// </summary>
internal static class SavedFileSafety
{
    /// <summary>
    /// Mette sul file il "segno di provenienza" di Windows (Mark of the Web,
    /// zona Internet): così Windows e Office mostrano i loro avvisi di
    /// sicurezza all'apertura, come per un allegato di posta. Best effort: su
    /// dischi che non lo supportano (FAT32, alcune chiavette) si va avanti.
    /// </summary>
    public static void MarkAsFromInternet(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        }
        catch
        {
            // Il file resta salvato: manca solo l'avviso aggiuntivo di Windows.
        }
    }

    /// <summary>
    /// Se il file è un programma o uno script, chiede conferma prima di
    /// salvarlo. true = si può procedere (file innocuo o utente d'accordo).
    /// </summary>
    public static async Task<bool> ConfirmIfDangerousAsync(XamlRoot root, string fileName)
    {
        if (!AttachmentNaming.IsPotentiallyDangerous(fileName))
        {
            return true;
        }

        try
        {
            var result = await new ContentDialog
            {
                XamlRoot = root,
                Title = "Attenzione: questo file è un programma",
                Content = $"\"{fileName}\" non è un documento ma un file che Windows può eseguire " +
                          "(un programma, uno script o un file con macro).\n\n" +
                          "Una fattura normale non contiene file così. Salvalo solo se sai esattamente " +
                          "cos'è e chi te l'ha mandato. Nel dubbio, non aprirlo.",
                PrimaryButtonText = "Salva comunque",
                CloseButtonText = "Non salvare",
                DefaultButton = ContentDialogButton.Close
            }.FollowAppTheme().ShowAsync();

            return result == ContentDialogResult.Primary;
        }
        catch
        {
            // Nel dubbio non si salva.
            return false;
        }
    }
}
