using System.Diagnostics;
using System.Runtime.InteropServices;
using ApriP7M.App.Services;
using ApriP7M.Core.Launch;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace ApriP7M.App;

/// <summary>
/// Punto d'ingresso al posto di quello generato da XAML
/// (DISABLE_XAML_GENERATED_MAIN nel progetto). Serve per la voce del tasto
/// destro "Converti in PDF con Apri P7M": Esplora file avvia l'app una volta
/// per ogni file selezionato, e 30 file non devono diventare 30 finestre.
/// Il primo avvio di conversione tiene la chiave <see cref="ConvertInstanceKey"/>;
/// gli altri le passano i loro percorsi e si chiudono subito, prima di creare
/// qualunque finestra. Le aperture normali (doppio clic) non usano la chiave:
/// restano una finestra per file come prima.
/// </summary>
public static class Program
{
    private const string ConvertInstanceKey = "apri-p7m-converti";

    // Se l'istanza principale non risponde, l'avvio rediretto non resta
    // appeso per sempre in Gestione attività.
    private const uint RedirectTimeoutMs = 8_000;

    // Vero se questo processo tiene la chiave della conversione.
    private static bool _ownsConvertKey;

    /// <summary>Come è stata avviata questa istanza: lo legge App.OnLaunched.</summary>
    internal static LaunchRequest StartupRequest { get; private set; } = new(false, []);

    [STAThread]
    private static int Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        // Versione con installer: la voce del registro passa "--converti" per
        // ogni file. Versione Store: il gestore del menu (ApriP7M.ShellMenu.dll)
        // avvia l'app con "--converti" e tutti i percorsi, in uno o più avvii.
        var request = ConvertRequestCollector.Parse(Environment.GetCommandLineArgs().Skip(1).ToList());
        StartupRequest = request;

        if (request.IsConvert && RedirectedToOpenWindow())
        {
            return 0;
        }

        // Come il Main generato da XAML.
        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });

        return 0;
    }

    /// <summary>
    /// Vero se un'altra istanza tiene già la conversione aperta e ha ricevuto
    /// questo avvio (con i suoi percorsi): questa istanza deve chiudersi.
    /// Falso: questa istanza apre la sua finestra; di norma diventa quella
    /// della conversione e riceve gli avvii successivi.
    /// </summary>
    private static bool RedirectedToOpenWindow()
    {
        AppInstance key;
        try
        {
            key = AppInstance.FindOrRegisterForKey(ConvertInstanceKey);
        }
        catch (Exception ex)
        {
            // Senza istanza singola si apre comunque una finestra: meglio una
            // finestra in più che un file ignorato.
            CrashLogService.Record("ConvertInstanceKey", ex);
            return false;
        }

        if (key.IsCurrent)
        {
            // Arriva su un thread di sistema, anche prima che la finestra esista:
            // ConvertActivation raccoglie i percorsi e li consegna sul thread UI.
            key.Activated += (_, e) => ConvertActivation.Receive(e);
            _ownsConvertKey = true;
            return false;
        }

        try
        {
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();

            // L'istanza principale può portarsi in primo piano: questo avvio
            // viene da un clic dell'utente e ha il permesso di cederglielo.
            AllowSetForegroundWindow(key.ProcessId);
            if (RedirectAndWait(key, activation))
            {
                BringToFront(key.ProcessId);
                return true;
            }
        }
        catch (Exception ex)
        {
            CrashLogService.Record("ConvertRedirect", ex);
        }

        // Consegna non riuscita (finestra principale bloccata o in chiusura):
        // questo avvio apre la sua finestra, meglio che perdere i file.
        return false;
    }

    /// <summary>
    /// Alla chiusura della finestra di conversione: si lascia la chiave prima
    /// di chiudere, così un tasto destro arrivato in quel momento apre una
    /// finestra nuova invece di finire in un processo che sta per uscire.
    /// </summary>
    internal static void ReleaseConvertKey()
    {
        if (!_ownsConvertKey)
        {
            return;
        }

        _ownsConvertKey = false;
        try
        {
            AppInstance.GetCurrent().UnregisterKey();
        }
        catch (Exception ex)
        {
            CrashLogService.Record("ConvertInstanceKey", ex);
        }
    }

    /// <summary>
    /// La consegna avviene su un altro thread e qui si attende con
    /// CoWaitForMultipleObjects: il thread principale è STA e un'attesa che
    /// blocca i messaggi COM potrebbe non finire mai (schema dei campioni del
    /// Windows App SDK).
    /// </summary>
    /// <returns>Vero se la finestra aperta ha ricevuto i percorsi.</returns>
    private static bool RedirectAndWait(AppInstance key, AppActivationArguments activation)
    {
        // Niente Dispose: dopo il tempo massimo la consegna può ancora finire e
        // chiamare Set; il processo si chiude subito dopo comunque.
        var done = new ManualResetEvent(false);
        var delivered = 0;
        _ = Task.Run(() =>
        {
            try
            {
                key.RedirectActivationToAsync(activation).AsTask().Wait();
                Interlocked.Exchange(ref delivered, 1);
            }
            catch (Exception ex)
            {
                CrashLogService.Record("ConvertRedirect", ex);
            }
            finally
            {
                done.Set();
            }
        });

        _ = CoWaitForMultipleObjects(0, RedirectTimeoutMs, 1, [done.SafeWaitHandle.DangerousGetHandle()], out _);
        GC.KeepAlive(done);
        return Volatile.Read(ref delivered) == 1;
    }

    private static void BringToFront(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            var window = process.MainWindowHandle;
            if (window != IntPtr.Zero)
            {
                SetForegroundWindow(window);
            }
        }
        catch
        {
            // Primo piano best effort: i file arrivano comunque.
        }
    }

    [DllImport("ole32.dll")]
    private static extern int CoWaitForMultipleObjects(uint dwFlags, uint dwMilliseconds, uint nHandles, IntPtr[] pHandles, out uint dwIndex);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
