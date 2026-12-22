using ApriP7M.App.Views;
using ApriP7M.Core.Pdf;
using Microsoft.UI.Xaml.Controls;

namespace ApriP7M.App.Services;

/// <summary>
/// Logica condivisa per scegliere il tema del PDF, usata sia nelle Impostazioni
/// sia nella conversione in blocco: così i due punti non possono divergere.
///
/// </summary>
internal static class InvoiceThemePicker
{
    /// <summary>Riempie la tendina con i temi disponibili e seleziona quello attivo.</summary>
    public static void Fill(ComboBox combo)
    {
        combo.Items.Clear();
        foreach (var theme in InvoiceTheme.All)
        {
            combo.Items.Add(new ComboBoxItem { Content = theme.Name, Tag = theme.Id });
        }

        var currentId = InvoiceTheme.FromId(App.Settings.InvoiceThemeId).Id;
        for (var i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item &&
                string.Equals(item.Tag as string, currentId, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }

        combo.SelectedIndex = 0;
    }

    /// <summary>Id del tema selezionato nella tendina (Classico se non risolvibile).</summary>
    public static string SelectedId(ComboBox combo)
        => combo.SelectedItem is ComboBoxItem { Tag: string id } ? id : InvoiceTheme.Default.Id;

    /// <summary>Salva lo stile scelto per il PDF delle fatture.</summary>
    public static void Apply(string themeId)
    {
        App.Settings.InvoiceThemeId = themeId;
        App.SaveSettings();
    }

    // Cartella delle fatture di esempio: solo dati inventati, mai documenti
    // dell'utente. Si svuota a ogni nuova anteprima e all'avvio dell'app.
    private static string PreviewFolder => Path.Combine(Path.GetTempPath(), "ApriP7M", "anteprime-temi");

    /// <summary>
    /// Genera una fattura di esempio (inventata) con quel tema e la apre con il
    /// lettore PDF del computer. false se non è stato possibile aprirla: il
    /// chiamante lo dice all'utente invece di non fare nulla.
    /// </summary>
    public static async Task<bool> PreviewAsync(string themeId)
    {
        try
        {
            var theme = InvoiceTheme.FromId(themeId);
            var pdf = await Task.Run(() => InvoicePdfRenderer.Render(SampleInvoice.Build(), theme));

            DeleteOldPreviews();
            Directory.CreateDirectory(PreviewFolder);

            // Nome sempre nuovo: il lettore PDF può tenere aperto quello precedente.
            var path = Path.Combine(PreviewFolder, $"esempio-{theme.Id}-{Guid.NewGuid():N}.pdf");
            await File.WriteAllBytesAsync(path, pdf);

            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            return await Windows.System.Launcher.LaunchFileAsync(file);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Toglie le fatture di esempio rimaste da anteprime precedenti. Quelle
    /// ancora aperte nel lettore PDF restano e si tolgono la volta dopo.
    /// </summary>
    public static void DeleteOldPreviews()
    {
        try
        {
            if (!Directory.Exists(PreviewFolder))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(PreviewFolder, "esempio-*.pdf"))
            {
                try
                {
                    File.Delete(file);
                }
                catch
                {
                    // Ancora aperto nel lettore PDF: si riprova la prossima volta.
                }
            }
        }
        catch
        {
            // Pulizia best effort.
        }
    }
}
