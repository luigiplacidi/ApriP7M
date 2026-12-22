using ApriP7M.Core.Diagnostics;

namespace ApriP7M.App.Services;

/// <summary>
/// Registra gli errori non gestiti in locale, minimizzati e rispettosi della
/// privacy: niente contenuti dei documenti, nomi di file o percorsi. Tiene una
/// riga per errore in crash.log e, per gli errori che fanno cadere l'app,
/// prepara il rapporto completo che al prossimo avvio l'utente può vedere e
/// decidere se mandare. Niente parte da solo.
/// </summary>
public static class CrashLogService
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Apri P7M");

    private static readonly string LogPath = Path.Combine(Folder, "crash.log");

    private static readonly CrashSession Session = new(Folder);

    public static void Record(string source, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Folder);

            File.AppendAllText(LogPath, CrashReport.FormatLogLine(source, ex, DateTime.UtcNow) + Environment.NewLine);
            TrimLog();
        }
        catch
        {
            // Il logging non deve mai far cadere l'app.
        }

        // Il rapporto completo, da mostrare al prossimo avvio, solo per gli
        // errori che fanno cadere l'app: quelli gestiti restano nel registro.
        // Anche la preparazione sta nel try: registrare un crash non deve mai
        // lanciare a sua volta (per esempio con la memoria esaurita).
        if (CrashReport.ShouldAskToSend(source))
        {
            try
            {
                var (app, windows) = Versions();
                Session.SaveReport(CrashReport.Format(ex, source, app, windows, DateTime.UtcNow));
            }
            catch
            {
                // Se il rapporto dettagliato non si riesce a preparare, resta
                // quello generico di chiusura improvvisa.
            }
        }
    }

    /// <summary>All'avvio: riconosce una chiusura improvvisa della volta prima.</summary>
    public static void MarkSessionStart()
    {
        var (app, windows) = Versions();
        Session.Start(app, windows, DateTime.UtcNow, RecentLogLines());
    }

    /// <summary>
    /// Ultime righe di crash.log, già scritte dalla sessione precedente prima
    /// di questo avvio (già minimizzate da SafeLogger.Redact quando sono state
    /// registrate): bastano a dare un indizio in più nel rapporto di chiusura
    /// improvvisa, senza leggere nessun'altra fonte di dati.
    /// </summary>
    private static string? RecentLogLines()
    {
        try
        {
            if (!File.Exists(LogPath))
            {
                return null;
            }

            var lines = File.ReadAllLines(LogPath);
            if (lines.Length == 0)
            {
                return null;
            }

            // Ripulite di nuovo (CrashReport.FormatUncleanExit lo fa comunque):
            // il file può contenere righe scritte da una versione con un filtro più largo.
            var last = lines[^Math.Min(5, lines.Length)..].Select(CrashReport.SanitizeLogLine);
            return string.Join('\n', last);
        }
        catch
        {
            return null; // best effort
        }
    }

    /// <summary>Chiusura normale della finestra.</summary>
    public static void MarkSessionEnd() => Session.End();

    public static bool TryReadPending(out string report) => Session.TryReadPending(out report);

    /// <summary>Legge il rapporto e lo toglie: l'avviso si propone una volta sola per crash.</summary>
    public static bool TakePending(out string report) => Session.TakePending(out report);

    /// <summary>Rimette un rapporto non mostrato (avviso impedito da un altro dialogo).</summary>
    public static void RestorePending(string report) => Session.SaveReport(report);

    public static void DiscardPending() => Session.DiscardPending();

    /// <summary>Versione dell'app e di Windows, per il rapporto.</summary>
    private static (string App, string Windows) Versions()
    {
        string app;
        try
        {
            var v = Windows.ApplicationModel.Package.Current.Id.Version;
            app = $"{v.Major}.{v.Minor}.{v.Build}";
        }
        catch
        {
            app = typeof(CrashLogService).Assembly.GetName().Version?.ToString(3) ?? "?";
        }

        return (app, Environment.OSVersion.Version.ToString());
    }

    private static void TrimLog()
    {
        try
        {
            var lines = File.ReadAllLines(LogPath);
            if (lines.Length > 200)
            {
                File.WriteAllLines(LogPath, lines[^200..]);
            }
        }
        catch
        {
            // best effort
        }
    }
}
