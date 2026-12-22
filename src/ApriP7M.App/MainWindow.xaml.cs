using ApriP7M.App.Services;
using ApriP7M.App.Views;
using ApriP7M.Core.Support;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ApriP7M.App;

public sealed partial class MainWindow : Window
{
    private bool _updatingSelection;
    private string? _pendingUpdateVersion;

    /// <param name="activationFilePath">File aperto con doppio clic: si mostra subito.</param>
    /// <param name="convertPaths">
    /// Voce del tasto destro "Converti in PDF con Apri P7M": si apre la pagina
    /// Converti con questi file e cartelle già scelti.
    /// </param>
    public MainWindow(string? activationFilePath = null, IReadOnlyList<string>? convertPaths = null)
    {
        InitializeComponent();

        // Riconosce spegnimento/riavvio/disconnessione di Windows come
        // chiusura normale (anche con l'Avvio rapido attivo), non come crash.
        SessionEndWatcher.Attach(this);

        // Barra del titolo estesa nell'area client per il look Windows 11.
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        SystemBackdrop = new MicaBackdrop();

        // Chiusura durante una conversione: prima si chiede (vedi OnAppWindowClosing).
        AppWindow.Closing += OnAppWindowClosing;

        // Chiusura normale: al prossimo avvio nessun avviso di crash.
        Closed += (_, _) =>
        {
            // Prima di tutto: i tasti destri da adesso aprono una finestra nuova.
            // Prima si lascia la chiave, poi i file ancora in arrivo vanno a un
            // avvio nuovo (che così diventa la nuova finestra di conversione).
            Program.ReleaseConvertKey();
            ConvertActivation.MarkClosed();
            SessionEndWatcher.Detach(this);
            // Nessuna copia in chiaro del documento sul disco dopo la chiusura.
            DocumentPreviewPage.CleanUpOnWindowClose();
            CrashLogService.MarkSessionEnd();
        };

        if (convertPaths is not null)
        {
            NavigateToBatch(convertPaths);
        }
        else if (string.IsNullOrWhiteSpace(activationFilePath))
        {
            NavigateTo("home");
        }
        else
        {
            NavigateToFile(activationFilePath);
        }

        _ = CheckForUpdatesOnStartupAsync();

        // Dopo un crash: l'avviso arriva quando la finestra è a schermo, una volta.
        if (Content is FrameworkElement root)
        {
            root.Loaded += async (_, _) =>
            {
                if (_crashPromptShown)
                {
                    return;
                }

                _crashPromptShown = true;
                await CrashReportPrompt.ShowIfPendingAsync(root.XamlRoot);
            };
        }
    }

    private bool _crashPromptShown;

    // Vero quando la chiusura è già stata decisa: il secondo Closing passa.
    private bool _closeConfirmed;
    private bool _askingToClose;

    /// <summary>
    /// Chiudere la finestra a metà di una conversione fermava il lavoro di
    /// colpo: poteva restare un file ".tmp" accanto ai documenti. Ora si
    /// chiede; con "Interrompi e chiudi" la conversione si ferma come con il
    /// pulsante Interrompi (i file già fatti restano), si tolgono i .tmp di
    /// questo giro e poi la finestra si chiude. "Continua" lascia lavorare.
    /// </summary>
    private async void OnAppWindowClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (_closeConfirmed || BatchPage.Running is not { } page)
        {
            return;
        }

        // Il no va dato subito, prima di qualunque attesa.
        args.Cancel = true;
        if (_askingToClose)
        {
            return;
        }

        _askingToClose = true;
        try
        {
            var choice = ContentDialogResult.Primary;
            try
            {
                choice = await new ContentDialog
                {
                    XamlRoot = Content.XamlRoot,
                    Title = "Conversione in corso",
                    Content = "La conversione è in corso. Vuoi interromperla e chiudere?",
                    PrimaryButtonText = "Interrompi e chiudi",
                    CloseButtonText = "Continua",
                    DefaultButton = ContentDialogButton.Close
                }.FollowAppTheme().ShowAsync();
            }
            catch
            {
                // C'è già un'altra finestra di dialogo aperta: la chiusura
                // l'ha chiesta l'utente, si ferma il lavoro con ordine e si chiude.
            }

            if (choice != ContentDialogResult.Primary)
            {
                return;
            }

            // Se la conversione è finita mentre la domanda era a schermo, non
            // c'è niente da fermare: StopForCloseAsync torna subito. Altrimenti
            // l'attesa può durare qualche secondo: lo si dice, a vista e a voce.
            ClosingOverlay.Visibility = Visibility.Visible;
            Narrator.Notify(ClosingText, BatchPage.InterruptingText, important: true, activityId: "ApriP7M.Chiusura");
            await page.StopForCloseAsync();

            _closeConfirmed = true;
            Close();
        }
        finally
        {
            _askingToClose = false;
        }
    }

    /// <summary>
    /// All'avvio, se esiste un aggiornamento sullo Store, lo comunica con le
    /// novità e un pulsante per aggiornare, più un pallino sull'icona Aiuto.
    /// </summary>
    private async Task CheckForUpdatesOnStartupAsync()
    {
        if (!App.Settings.CheckUpdatesOnStartup || !App.Settings.ShowUpdateNotifications)
        {
            return;
        }

        var info = await UpdateService.CheckAsync();
        if (!info.Available)
        {
            return;
        }

        // Non ripetere l'avviso per una versione che l'utente ha già chiuso.
        if (info.Version is not null && info.Version == App.Settings.DismissedUpdateVersion)
        {
            return;
        }

        _pendingUpdateVersion = info.Version;
        var message = info.Notes.Count > 0
            ? "Novità di questa versione:\n• " + string.Join("\n• ", info.Notes)
            : "Sono disponibili miglioramenti e correzioni. Conviene aggiornare.";

        // Semplice frase informativa, non un invito: SupportPrompts la mostra
        // sempre, anche per chi ha disattivato gli inviti al sostegno.
        if (SupportPrompts.ShouldInvite(SupportMoment.UpdateNotes, SupportSessionState.Build(App.Settings), DateTime.UtcNow))
        {
            message += "\n\nApri P7M resta gratuito grazie a chi lo sostiene.";
        }

        UpdateBar.Message = message;
        UpdateBar.IsOpen = true;
        UpdateBadge.Visibility = Visibility.Visible;
        // Il pallino da solo non si sente con l'assistente vocale: la voce del menu dice che c'è un aggiornamento.
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(AboutNavItem, "Informazioni e aiuto, aggiornamento disponibile");
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await UpdateService.OpenStoreAsync();
        }
        catch
        {
            // L'apertura dello Store non deve mai far cadere l'app.
        }
    }

    private void UpdateBar_CloseButtonClick(InfoBar sender, object args)
    {
        // Ricorda la versione chiusa: niente insistenza a ogni avvio.
        App.Settings.DismissedUpdateVersion = _pendingUpdateVersion;
        App.SaveSettings();
        UpdateBadge.Visibility = Visibility.Collapsed;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(AboutNavItem, "Informazioni e aiuto");
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_updatingSelection)
        {
            return;
        }

        if (args.SelectedItem is NavigationViewItem item)
        {
            NavigateTo(item.Tag as string ?? "home", updateSelection: false);
        }
    }

    public void NavigateTo(string tag, bool updateSelection = true)
    {
        if (updateSelection)
        {
            SelectNavigationItem(tag);
        }

        switch (tag)
        {
            case "home":
            case "open":
            case "history":
            case "convert":
                ContentFrame.Navigate(typeof(HomePage), new HomeNavigationRequest(tag));
                break;
            case "batch":
                ContentFrame.Navigate(typeof(BatchPage));
                break;
            case "privacy":
                ContentFrame.Navigate(typeof(PrivacyPage));
                break;
            case "settings":
                ContentFrame.Navigate(typeof(SettingsPage));
                break;
            case "support":
                ContentFrame.Navigate(typeof(SupportPage));
                break;
            case "about":
                ContentFrame.Navigate(typeof(AboutPage));
                break;
            default:
                ContentFrame.Navigate(typeof(HomePage), "home");
                break;
        }

        // Si arriva qui solo dal menu: si tiene solo il "Torna indietro"
        // dall'anteprima (che naviga con Frame.Navigate da HomePage), non la
        // cronologia tra le sezioni del menu.
        ContentFrame.BackStack.Clear();
    }

    /// <summary>
    /// Apre la conversione in blocco con file o cartelle già scelti (per
    /// esempio trascinati in Home tutti insieme): prendono il posto della
    /// scelta precedente. Con <paramref name="addToCurrent"/> si aggiungono
    /// invece a quelli già in elenco (avvii successivi del tasto destro): se
    /// c'è una conversione in corso la pagina li tiene da parte e li aggiunge
    /// quando finisce.
    /// </summary>
    public void NavigateToBatch(IReadOnlyList<string> paths, bool addToCurrent = false)
    {
        SelectNavigationItem("batch");

        if (!addToCurrent)
        {
            ContentFrame.Navigate(typeof(BatchPage), paths);
        }
        else
        {
            if (ContentFrame.Content is not BatchPage)
            {
                // La pagina resta in memoria (NavigationCacheMode): tornarci
                // ritrova la scelta di prima, a cui si aggiungono i nuovi.
                ContentFrame.Navigate(typeof(BatchPage));
            }

            (ContentFrame.Content as BatchPage)?.AddPaths(paths);
        }

        ContentFrame.BackStack.Clear();
    }

    /// <summary>
    /// Altri file dal tasto destro mentre questa finestra è aperta: si
    /// aggiungono alla pagina Converti e la finestra torna in vista (anche se
    /// era ridotta a icona), così l'utente vede dove sono finiti.
    /// </summary>
    public void AddConvertPaths(IReadOnlyList<string> paths)
    {
        NavigateToBatch(paths, addToCurrent: true);

        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
    }

    public void NavigateToFile(string filePath)
    {
        SelectNavigationItem("open");
        ContentFrame.Navigate(typeof(HomePage), new HomeNavigationRequest("open", filePath));
        ContentFrame.BackStack.Clear();
    }

    private void SelectNavigationItem(string tag)
    {
        NavigationViewItem? fallback = null;
        foreach (var item in Nav.MenuItems.Concat(Nav.FooterMenuItems).OfType<NavigationViewItem>())
        {
            if (item.Tag as string == tag)
            {
                _updatingSelection = true;
                Nav.SelectedItem = item;
                _updatingSelection = false;
                return;
            }

            if (item.Tag as string == "home")
            {
                fallback = item;
            }
        }

        // Voci senza riscontro nel menu (per esempio "open", che resta solo come
        // rotta interna per il doppio clic da Esplora file): si seleziona Home
        // invece di lasciare il menu senza nulla selezionato.
        if (fallback is not null)
        {
            _updatingSelection = true;
            Nav.SelectedItem = fallback;
            _updatingSelection = false;
        }
    }
}
