using System.Threading.Tasks;
using ApriP7M.App.Services;
using ApriP7M.Core.Launch;
using ApriP7M.Core.Settings;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace ApriP7M.App;

/// <summary>
/// Punto d'ingresso dell'applicazione WinUI 3.
/// </summary>
public partial class App : Application
{
    public static Window? MainWindow { get; private set; }
    public static SettingsService SettingsService { get; } = new();
    public static AppSettings Settings { get; private set; } = new();

    public App()
    {
        InitializeComponent();
        CrashLogService.MarkSessionStart();
        Settings = SettingsService.Load();

        // Rete di sicurezza: i crash "unknown" dello Store non ci dicono nulla,
        // quindi registriamo noi (in locale, minimizzato) e, dove possibile,
        // evitiamo che un'eccezione sfuggita chiuda l'app.
        UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            CrashLogService.Record("AppDomain", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            CrashLogService.Record("Task", e.Exception);
            e.SetObserved();
        };
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        CrashLogService.Record("UI", e.Exception);
        // Meglio un errore registrato e gestito che un crash silenzioso.
        e.Handled = true;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Niente File.Exists sul thread UI: su un percorso di rete irraggiungibile
        // bloccherebbe l'avvio per secondi. Si passa il primo argomento non vuoto
        // così com'è; HomeViewModel.OpenFileAsync controlla e mostra l'avviso se
        // il file non esiste (o l'argomento non è affatto un percorso).
        // La richiesta l'ha già letta Program.Main (ConvertRequestCollector.Parse).
        var request = Program.StartupRequest;

        if (request.IsConvert)
        {
            // Tasto destro "Converti in PDF con Apri P7M": si apre la pagina
            // Converti con i file scelti, anche quelli degli avvii arrivati
            // mentre la finestra nasceva. Niente parte da solo: l'utente vede
            // l'elenco e preme "Converti".
            var early = ConvertActivation.Attach(
                Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread(),
                paths => (MainWindow as MainWindow)?.AddConvertPaths(paths));
            MainWindow = new MainWindow(convertPaths: ConvertRequestCollector.Merge(request.Paths, early));
        }
        else
        {
            MainWindow = new MainWindow(request.Paths.FirstOrDefault());
        }

        // I dialoghi dello Store (recensione) vanno agganciati alla
        // finestra: in WinUI 3 senza handle non compaiono.
        ApriP7M.Store.MicrosoftStoreService.OwnerWindow =
            WinRT.Interop.WindowNative.GetWindowHandle(MainWindow);

        ApplyTheme(Settings.Theme);
        MainWindow.Activate();

        // Anteprime rimaste da sessioni precedenti (fatture di esempio e copie
        // per il visualizzatore): nessun file temporaneo deve restare in giro.
        _ = Task.Run(() =>
        {
            InvoiceThemePicker.DeleteOldPreviews();
            Views.DocumentPreviewPage.DeleteLeftoverPreviews();
            DeleteLegacyProFile();
        });

        CompleteSignedFileAssociationsInBackground();
    }

    /// <summary>
    /// Una volta sola dopo l'aggiornamento alla 2.0, solo nella versione con
    /// installer: chi apriva già i .p7m con Apri P7M apre così anche i file con
    /// marca temporale (.tsd, .m7m). Il registro si tocca fuori dal thread UI;
    /// le impostazioni si salvano sul thread UI, come sempre.
    /// </summary>
    private static void CompleteSignedFileAssociationsInBackground()
    {
        try
        {
            if (Settings.SignedFileAssociationsCompleted || Services.FileAssociationService.IsPackaged())
            {
                return;
            }

            var ui = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            _ = Task.Run(() =>
            {
                try
                {
                    if (Services.FileAssociationService.CompleteSignedFileAssociationsOnce(Settings))
                    {
                        ui?.TryEnqueue(() =>
                        {
                            try
                            {
                                SaveSettings();
                            }
                            catch
                            {
                                // Non salvato: il controllo si rifà al prossimo avvio, senza danni.
                            }
                        });
                    }
                }
                catch
                {
                    // Registro non scrivibile: resta l'interruttore nelle Impostazioni.
                }
            });
        }
        catch
        {
            // Mai un errore all'avvio per questo.
        }
    }

    /// <summary>
    /// Le vecchie installazioni con Pro lasciavano <c>pro.dat</c> nella cartella
    /// dei dati: ora l'app non lo usa né lo descrive più, quindi lo si toglie
    /// (best effort, mai un errore).
    /// </summary>
    private static void DeleteLegacyProFile()
    {
        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Apri P7M",
                "pro.dat");
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Pulizia best effort.
        }
    }

    public static void SaveSettings()
    {
        SettingsService.Save(Settings);
    }

    public static void ApplyTheme(string theme)
    {
        Settings.Theme = theme;

        if (MainWindow?.Content is FrameworkElement root)
        {
            root.RequestedTheme = ToElementTheme(theme);
        }

        SyncTitleBar(theme);
    }

    private static ElementTheme ToElementTheme(string theme)
        => theme switch
        {
            "light" => ElementTheme.Light,
            "dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };

    private static void SyncTitleBar(string theme)
    {
        if (MainWindow is null || !AppWindowTitleBar.IsCustomizationSupported())
        {
            return;
        }

        var isLight = theme == "light" ||
            theme == "system" && Application.Current.RequestedTheme == ApplicationTheme.Light;
        var titleBar = MainWindow.AppWindow.TitleBar;

        titleBar.ButtonForegroundColor = isLight ? Colors.Black : Colors.White;
        titleBar.ButtonHoverForegroundColor = isLight ? Colors.Black : Colors.White;
        titleBar.ButtonPressedForegroundColor = isLight ? Colors.Black : Colors.White;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonHoverBackgroundColor = isLight ? Color.FromArgb(24, 0, 0, 0) : Color.FromArgb(32, 255, 255, 255);
        titleBar.ButtonPressedBackgroundColor = isLight ? Color.FromArgb(36, 0, 0, 0) : Color.FromArgb(48, 255, 255, 255);
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
    }
}
