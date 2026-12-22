namespace ApriP7M.Core.Diagnostics;

/// <summary>
/// Tiene traccia, in una cartella locale, di due cose: se la sessione
/// precedente si è chiusa bene, e se c'è un rapporto di crash ancora da
/// mostrare all'utente. Una sessione rimasta "aperta" senza rapporto vuol dire
/// che l'app è caduta fuori dal codice .NET (nessuna eccezione registrata).
/// Ogni processo ha il suo segno di sessione: con due copie dell'app aperte
/// insieme, quella ancora viva non viene scambiata per un crash.
/// Nessun errore di disco fa mai cadere l'app.
/// </summary>
public sealed class CrashSession
{
    public const string PendingFileName = "crash-da-mandare.txt";
    public const string SessionFilePrefix = "sessione-aperta";

    private readonly string _pendingPath;
    private readonly string _sessionPath;
    private readonly string _folder;
    private readonly int _processId;
    private readonly Func<int, bool> _isRunning;
    private readonly Func<DateTime> _bootTimeUtc;

    /// <param name="processId">Processo di questa sessione (di serie: quello attuale).</param>
    /// <param name="isRunning">Dice se un'altra copia dell'app è ancora aperta (di serie: chiede a Windows).</param>
    /// <param name="bootTimeUtc">Quando è partito Windows (di serie: chiede a Windows).</param>
    public CrashSession(string folder, int? processId = null, Func<int, bool>? isRunning = null, Func<DateTime>? bootTimeUtc = null)
    {
        _bootTimeUtc = bootTimeUtc ?? (() => DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64));
        _folder = folder;
        _processId = processId ?? Environment.ProcessId;
        _isRunning = isRunning ?? IsSameAppRunning;
        _pendingPath = Path.Combine(folder, PendingFileName);
        _sessionPath = Path.Combine(folder, $"{SessionFilePrefix}-{_processId}");
    }

    /// <summary>
    /// All'avvio: se la sessione precedente è rimasta aperta e non ha lasciato
    /// un rapporto, ne scrive uno di "chiusura improvvisa". Poi segna aperta questa.
    /// </summary>
    /// <param name="recentLog">
    /// Ultime righe di crash.log della sessione precedente, da aggiungere al
    /// rapporto di chiusura improvvisa (di serie: nessuna, il chiamante decide).
    /// </param>
    public void Start(string appVersion, string windowsVersion, DateTime utcNow, string? recentLog = null)
    {
        var uncleanExit = false;
        try
        {
            Directory.CreateDirectory(_folder);
            var bootTime = _bootTimeUtc();

            foreach (var file in Directory.GetFiles(_folder, SessionFilePrefix + "*"))
            {
                // Ogni segno per conto suo: uno che non si riesce a leggere o
                // cancellare non deve fermare il controllo degli altri.
                try
                {
                    var pid = int.TryParse(Path.GetFileName(file)[SessionFilePrefix.Length..].TrimStart('-'), out var n) ? n : -1;
                    var stale = pid == _processId || pid < 0 || !_isRunning(pid);
                    if (!stale)
                    {
                        continue; // un'altra copia dell'app, ancora aperta
                    }

                    // Segno di prima dell'ultimo avvio di Windows: l'app era aperta
                    // quando il PC è stato spento o riavviato. Non è un errore.
                    if (File.GetLastWriteTimeUtc(file) >= bootTime)
                    {
                        uncleanExit = true;
                    }

                    File.Delete(file);
                }
                catch
                {
                    // best effort
                }
            }

            if (uncleanExit && !File.Exists(_pendingPath))
            {
                File.WriteAllText(_pendingPath, CrashReport.FormatUncleanExit(appVersion, windowsVersion, utcNow, recentLog));
            }
        }
        catch
        {
            // best effort
        }

        try
        {
            File.WriteAllText(_sessionPath, "");
        }
        catch
        {
            // best effort
        }
    }

    /// <summary>Chiusura normale: al prossimo avvio nessun avviso.</summary>
    public void End()
    {
        try
        {
            File.Delete(_sessionPath);
        }
        catch
        {
            // best effort
        }
    }

    /// <summary>Salva il rapporto da mostrare al prossimo avvio (l'ultimo vince).</summary>
    public void SaveReport(string report)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(_pendingPath, report);
        }
        catch
        {
            // best effort
        }
    }

    public bool TryReadPending(out string report)
    {
        try
        {
            if (File.Exists(_pendingPath))
            {
                report = File.ReadAllText(_pendingPath);
                return report.Length > 0;
            }
        }
        catch
        {
            // best effort
        }

        report = "";
        return false;
    }

    /// <summary>
    /// Legge il rapporto da proporre e lo toglie subito: da quel momento quel
    /// crash è "già proposto", qualunque cosa faccia l'utente (anche chiudere la
    /// finestra senza rispondere). Un crash nuovo scrive un rapporto nuovo.
    /// </summary>
    public bool TakePending(out string report)
    {
        if (!TryReadPending(out report))
        {
            return false;
        }

        DiscardPending();
        return true;
    }

    private static bool IsSameAppRunning(int processId)
    {
        try
        {
            using var other = System.Diagnostics.Process.GetProcessById(processId);
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            return !other.HasExited && other.ProcessName == self.ProcessName;
        }
        catch
        {
            return false; // processo finito
        }
    }

    public void DiscardPending()
    {
        try
        {
            File.Delete(_pendingPath);
        }
        catch
        {
            // best effort
        }
    }
}
