using System.Diagnostics;
using ApriP7M.Core.Launch;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppLifecycle;
using Windows.ApplicationModel.Activation;

namespace ApriP7M.App.Services;

/// <summary>
/// Raccoglie i percorsi degli avvii "Converti in PDF con Apri P7M" rediretti
/// alla finestra già aperta. Esplora file avvia l'app una volta per file: gli
/// avvii arrivano a raffica, su un thread di sistema, anche prima che la
/// finestra esista. Qui si uniscono senza doppioni e si consegnano alla pagina
/// Converti in un colpo solo, dopo circa un secondo di quiete (al massimo
/// qualche secondo dal primo), così l'elenco non si ricarica trenta volte.
/// </summary>
internal static class ConvertActivation
{
    // Quiete dopo l'ultimo avvio arrivato prima di consegnare l'elenco.
    private static readonly TimeSpan CollectWindow = TimeSpan.FromSeconds(1);

    // Con avvii che continuano ad arrivare si consegna comunque entro questo tempo.
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(3);

    private static readonly object Gate = new();
    private static IReadOnlyList<string> _pending = [];
    private static long _firstPendingAt;
    private static DispatcherQueue? _queue;
    private static DispatcherQueueTimer? _timer;
    private static Action<IReadOnlyList<string>>? _deliver;

    // Vero dopo la chiusura della finestra di conversione (vedi MarkClosed).
    private static bool _closed;

    /// <summary>
    /// Percorsi di un'attivazione: in entrambe le versioni arrivano come testo
    /// della riga di comando ("--converti" e i percorsi), da dividere con le
    /// regole di Windows. Il caso "file" resta per sicurezza: oggi nessuna
    /// voce del tasto destro attiva l'app come file per convertire.
    /// </summary>
    public static IReadOnlyList<string> PathsFrom(AppActivationArguments activation)
        => activation.Kind switch
        {
            ExtendedActivationKind.File when activation.Data is IFileActivatedEventArgs file
                => file.Files.Select(f => f.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList(),
            ExtendedActivationKind.Launch when activation.Data is ILaunchActivatedEventArgs launch
                => FromCommandLine(launch.Arguments),
            ExtendedActivationKind.CommandLineLaunch when activation.Data is ICommandLineActivatedEventArgs command
                => FromCommandLine(command.Operation.Arguments),
            _ => []
        };

    /// <summary>Un avvio rediretto (thread di sistema).</summary>
    public static void Receive(AppActivationArguments activation)
    {
        IReadOnlyList<string> paths;
        try
        {
            paths = PathsFrom(activation);
        }
        catch (Exception ex)
        {
            CrashLogService.Record("ConvertActivation", ex);
            return;
        }

        lock (Gate)
        {
            if (!_closed)
            {
                if (_pending.Count == 0)
                {
                    _firstPendingAt = Stopwatch.GetTimestamp();
                }

                _pending = ConvertRequestCollector.Merge(_pending, paths);

                // Senza finestra ancora pronta i percorsi aspettano: li prende Attach.
                _queue?.TryEnqueue(Schedule);
                return;
            }
        }

        // La finestra si è già chiusa (avvio rediretto proprio in quel momento):
        // i file vanno a un avvio nuovo, mai persi.
        LaunchNewWindow(paths);
    }

    /// <summary>
    /// All'inizio della chiusura della finestra di conversione (thread UI): da
    /// qui in poi nessun percorso resta in un processo che sta per uscire. Quelli
    /// ancora in attesa del secondo di quiete, e quelli che arrivano dopo,
    /// aprono una finestra nuova.
    /// </summary>
    public static void MarkClosed()
    {
        IReadOnlyList<string> leftover;
        lock (Gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            leftover = _pending;
            _pending = [];
        }

        _timer?.Stop();
        LaunchNewWindow(leftover);
    }

    /// <summary>Avvia "&lt;programma&gt; --converti &lt;percorsi…&gt;": il nuovo processo apre la sua finestra.</summary>
    private static void LaunchNewWindow(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
            {
                return;
            }

            Process.Start(new ProcessStartInfo(exe)
            {
                Arguments = CommandLineBuilder.Build([ConvertRequestCollector.ConvertSwitch, .. paths]),
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? ""
            })?.Dispose();
        }
        catch (Exception ex)
        {
            CrashLogService.Record("ConvertRelaunch", ex);
        }
    }

    /// <summary>
    /// Sul thread UI, all'avvio della finestra di conversione. Restituisce i
    /// percorsi arrivati nel frattempo (da unire a quelli dell'avvio); quelli
    /// successivi arrivano a <paramref name="deliver"/>, sempre sul thread UI.
    /// </summary>
    public static IReadOnlyList<string> Attach(DispatcherQueue queue, Action<IReadOnlyList<string>> deliver)
    {
        var timer = queue.CreateTimer();
        timer.Interval = CollectWindow;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => Flush();

        lock (Gate)
        {
            _timer = timer;
            _deliver = deliver;
            _queue = queue;

            var early = _pending;
            _pending = [];
            return early;
        }
    }

    // Thread UI: riparte il secondo di attesa, o consegna subito se si aspetta da troppo.
    private static void Schedule()
    {
        // _timer senza lock: lo scrive Attach e lo legge solo questo metodo, entrambi sul thread UI.
        if (_timer is null)
        {
            return;
        }

        bool waitedTooLong;
        lock (Gate)
        {
            waitedTooLong = _pending.Count > 0 && Stopwatch.GetElapsedTime(_firstPendingAt) >= MaxWait;
        }

        _timer.Stop();
        if (waitedTooLong)
        {
            Flush();
        }
        else
        {
            _timer.Start();
        }
    }

    // Thread UI.
    private static void Flush()
    {
        IReadOnlyList<string> paths;
        lock (Gate)
        {
            paths = _pending;
            _pending = [];
        }

        if (paths.Count == 0)
        {
            return;
        }

        try
        {
            _deliver?.Invoke(paths);
        }
        catch (Exception ex)
        {
            CrashLogService.Record("ConvertActivation", ex);
        }
    }

    private static IReadOnlyList<string> FromCommandLine(string? commandLine)
        => ConvertRequestCollector.Parse(CommandLineSplitter.Split(commandLine)).Paths;
}
