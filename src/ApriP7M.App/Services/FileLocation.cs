using System.Diagnostics;
using ApriP7M.Core.Launch;
using Windows.System;

namespace ApriP7M.App.Services;

/// <summary>
/// Mostra in Esplora file dove si trova un file appena salvato, già
/// selezionato: chi non è pratico lo trova subito, anche in una cartella
/// piena come Download.
/// </summary>
internal static class FileLocation
{
    /// <summary>
    /// Apre la cartella di <paramref name="path"/> con il file selezionato.
    /// Gli argomenti li prepara <see cref="ExplorerSelect"/> (percorso completo,
    /// tra virgolette, senza virgolette dentro); si avvia explorer.exe della
    /// cartella di Windows, senza passare dalla shell. Se non si può (file
    /// sparito, percorso strano) si apre almeno la cartella. Non lancia mai eccezioni.
    /// </summary>
    public static async Task ShowAsync(string path)
    {
        try
        {
            if (File.Exists(path) && ExplorerSelect.Arguments(path) is { } arguments)
            {
                var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                using var process = Process.Start(new ProcessStartInfo(explorer, arguments) { UseShellExecute = false });
                if (process is not null)
                {
                    return;
                }
            }
        }
        catch
        {
            // Si ripiega sulla cartella qui sotto.
        }

        try
        {
            var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
            {
                await Launcher.LaunchFolderPathAsync(folder);
            }
        }
        catch
        {
            // Se la cartella non si apre, il file è comunque al suo posto.
        }
    }
}
