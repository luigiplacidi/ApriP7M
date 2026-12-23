using ApriP7M.App.Services;
using ApriP7M.App.ViewModels;
using ApriP7M.Core.Batch;
using ApriP7M.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace ApriP7M.App.Views;

public sealed partial class HomePage : Page
{
    // "Converti XML" non esiste più come sezione a sé: faceva esattamente ciò
    // che fa "Apri" e confondeva. Il vecchio tag "convert" porta ad "Apri".
    private enum PageMode
    {
        Home,
        Open,
        History
    }

    private static readonly HomeViewModel SharedViewModel = new();
    private PageMode _mode = PageMode.Home;

    public HomeViewModel ViewModel { get; } = SharedViewModel;

    /// <summary>Titolo dell'errore di apertura: sempre lo stesso, senza colpe.</summary>
    public string ErrorTitle => OpenErrorText.Title;

    public HomePage()
    {
        InitializeComponent();
        Loaded += HomePage_Loaded;
    }

    // Focus iniziale sull'azione principale: chi usa solo la tastiera o
    // l'Assistente vocale arriva subito dove conta, senza girare per la
    // pagina. Spostato da SetMode a Loaded: chiamare Focus prima che la
    // pagina sia davvero nell'albero visivo (durante la navigazione) non
    // sempre funziona, Loaded garantisce che il layout sia pronto.
    private void HomePage_Loaded(object sender, RoutedEventArgs e)
    {
        if (_mode is PageMode.Home or PageMode.Open)
        {
            ChooseFileButton.Focus(FocusState.Programmatic);
        }
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (e.Parameter is HomeNavigationRequest request)
        {
            SetMode(request.Mode);

            // Tornando indietro dall'anteprima il parametro è lo stesso di
            // allora: senza questo controllo "Chiudi" riapriva il file (e lo
            // rimetteva in cronologia) dopo un doppio clic da Esplora file.
            if (e.NavigationMode != NavigationMode.Back && !string.IsNullOrWhiteSpace(request.FilePath))
            {
                await OpenFileAndShowAsync(request.FilePath);
            }

            return;
        }

        SetMode(e.Parameter as string);
    }

    private async void ChooseFile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // Gli allegati di posta finiscono quasi sempre in Download.
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.Downloads
            };

            picker.FileTypeFilter.Add(".p7m");
            picker.FileTypeFilter.Add(".tsd");
            picker.FileTypeFilter.Add(".m7m");
            picker.FileTypeFilter.Add(".xml");
            picker.FileTypeFilter.Add(".pdf");
            picker.FileTypeFilter.Add(".zip");

            // WinUI 3: il picker va agganciato alla finestra corrente.
            var hwnd = WindowNative.GetWindowHandle(App.MainWindow);
            InitializeWithWindow.Initialize(picker, hwnd);

            StorageFile? file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                await OpenFileAndShowAsync(file.Path);
            }
        }
        catch
        {
            // Il selettore di file può fallire (per esempio Esplora risorse non
            // risponde): niente crash, si può semplicemente riprovare.
        }
    }

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Apri con Apri P7M";
        }
    }

    // Bordo tratteggiato color accento e "Rilascia qui": si vede subito dove
    // si può lasciare il file, anche per chi non è pratico di trascinamenti.
    private void DropZone_DragEnter(object sender, DragEventArgs e) => SetDropHighlight(true);

    private void DropZone_DragLeave(object sender, DragEventArgs e) => SetDropHighlight(false);

    private void SetDropHighlight(bool visible)
    {
        var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        DropHighlight.Visibility = visibility;
        DropHighlightLabel.Visibility = visibility;
    }

    private async void DropZone_Drop(object sender, DragEventArgs e)
    {
        SetDropHighlight(false);

        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var deferral = e.GetDeferral();
        IReadOnlyList<IStorageItem> items;
        try
        {
            items = await e.DataView.GetStorageItemsAsync();
        }
        catch
        {
            return;
        }
        finally
        {
            deferral.Complete();
        }

        var files = items.OfType<StorageFile>().Select(f => f.Path).ToList();
        var hasFolder = items.OfType<StorageFolder>().Any();

        // Un solo ZIP con tante fatture (quello dell'Agenzia delle Entrate): qui si
        // aprirebbe solo la prima, meglio proporre di convertirle tutte.
        if (files.Count == 1 && !hasFolder && !await ShouldOpenZipHereAsync(files[0]))
        {
            return;
        }

        // Più file (o una cartella): qui se ne apre uno alla volta. Prima si
        // apriva il primo in silenzio e gli altri sparivano; ora si propone la
        // conversione in blocco, che è fatta apposta.
        if (files.Count > 1 || hasFolder)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = hasFolder ? "Hai trascinato una cartella" : $"Hai trascinato {files.Count} file",
                Content = "Qui si apre un documento alla volta. Per trasformarli tutti in PDF in una volta sola " +
                          "c'è «Converti tanti documenti».",
                PrimaryButtonText = "Convertili tutti in PDF",
                SecondaryButtonText = files.Count > 0 ? "Apri solo il primo" : "",
                CloseButtonText = "Annulla",
                DefaultButton = ContentDialogButton.Primary
            };

            ContentDialogResult choice;
            try
            {
                choice = await dialog.FollowAppTheme().ShowAsync();
            }
            catch
            {
                return;
            }

            if (choice == ContentDialogResult.Primary && App.MainWindow is MainWindow window)
            {
                window.NavigateToBatch(items.Select(i => i.Path).ToList());
                return;
            }

            if (choice != ContentDialogResult.Secondary)
            {
                return;
            }
        }

        if (files.Count > 0)
        {
            // Lo ZIP singolo è già stato valutato sopra: non si richiede.
            await OpenFileAndShowAsync(files[0], askAboutZip: false);
        }
    }

    /// <summary>
    /// Per un solo file ZIP con più documenti propone "Converti tanti documenti".
    /// Conta leggendo solo l'indice dell'archivio (niente viene caricato in memoria
    /// prima della scelta). Vero se si deve aprire qui il file, falso se la
    /// scelta è stata un'altra (convertire, annullare).
    /// </summary>
    private async Task<bool> ShouldOpenZipHereAsync(string path)
    {
        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var zipDocuments = 0;
        try
        {
            zipDocuments = await Task.Run(() => ApriP7M.Core.Batch.BatchDocumentCounter.Count([path]));
        }
        catch
        {
            zipDocuments = 0;
        }

        if (!ZipOpenDecision.ShouldAsk(zipDocuments))
        {
            return true;
        }

        // All'avvio da doppio clic la pagina non è ancora nella finestra: senza
        // XamlRoot il dialogo non si può mostrare. Si aspetta che la pagina sia
        // pronta; se anche così non si può mostrare, si apre il file (mai "niente").
        await WaitUntilLoadedAsync();

        var outcome = ZipQuestionOutcome.NotShown;
        if (XamlRoot is not null)
        {
            try
            {
                var zipDialog = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = $"Questo archivio contiene {zipDocuments} documenti",
                    Content = "Qui si apre un documento alla volta. Per trasformarli tutti in PDF in una volta sola " +
                              "c'è «Converti tanti documenti».",
                    PrimaryButtonText = "Convertili tutti in PDF",
                    SecondaryButtonText = "Aprilo qui",
                    CloseButtonText = "Annulla",
                    DefaultButton = ContentDialogButton.Primary
                };

                outcome = await zipDialog.FollowAppTheme().ShowAsync() switch
                {
                    ContentDialogResult.Primary => ZipQuestionOutcome.ConvertAll,
                    ContentDialogResult.Secondary => ZipQuestionOutcome.OpenHere,
                    _ => ZipQuestionOutcome.Cancelled
                };
            }
            catch
            {
                outcome = ZipQuestionOutcome.NotShown;
            }
        }

        var action = ZipOpenDecision.Resolve(outcome);
        if (action == ZipOpenAction.ConvertAll && App.MainWindow is MainWindow zipWindow)
        {
            zipWindow.NavigateToBatch([path]);
            return false;
        }

        return action != ZipOpenAction.Nothing;
    }

    private Task WaitUntilLoadedAsync()
    {
        if (IsLoaded && XamlRoot is not null)
        {
            return Task.CompletedTask;
        }

        var tcs = new TaskCompletionSource();
        RoutedEventHandler? handler = null;
        handler = (_, _) =>
        {
            Loaded -= handler;
            tcs.TrySetResult();
        };
        Loaded += handler;
        // Rete di sicurezza: se non arriva Loaded si prosegue comunque.
        _ = Task.Delay(3000).ContinueWith(_ => tcs.TrySetResult());
        return tcs.Task;
    }
    private async Task OpenFileAndShowAsync(string filePath, bool askAboutZip = true)
    {
        if (askAboutZip && !await ShouldOpenZipHereAsync(filePath))
        {
            return;
        }

        await ViewModel.OpenFileAsync(filePath);
        UpdateSectionVisibility();
        ShowFirstResult();

        // La richiesta di recensione dello Store arriva solo dopo che il documento
        // è a schermo: mai prima, e mai con la finestra in attesa.
        await ViewModel.RequestReviewIfDueAsync();
    }

    private async void PreviewResult_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: ResultItem item })
        {
            ShowResult(item);
        }
    }

    private void RemoveHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: ResultItem item })
        {
            ViewModel.RemoveRecent(item);
            UpdateHistoryVisibility();
        }
    }

    private async void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Svuotare la cronologia?",
                Content = "Verrà svuotato solo questo elenco. I tuoi documenti sul PC non vengono toccati.",
                PrimaryButtonText = "Svuota l'elenco",
                CloseButtonText = "Annulla",
                DefaultButton = ContentDialogButton.Close
            };

            if (await dialog.FollowAppTheme().ShowAsync() == ContentDialogResult.Primary)
            {
                ViewModel.ClearRecent();
                UpdateHistoryVisibility();
            }
        }
        catch
        {
            // Il dialogo di conferma non deve mai far cadere l'app.
        }
    }

    private void ShowFirstResult()
    {
        if (ViewModel.Results.Count == 0)
        {
            return;
        }

        ShowResult(ViewModel.Results[0]);
    }

    private void ShowResult(ResultItem item)
    {
        // Più documenti dallo stesso file (un archivio): l'anteprima li mostra
        // uno alla volta con "Precedente/Successivo", da qualunque di essi si parta
        // (anche dal pulsante "Visualizza" dell'elenco). Con uno solo, o per un
        // documento della cronologia di un'apertura precedente, si passa il solo documento.
        if (ViewModel.Results.Count > 1 && ViewModel.Results.Contains(item))
        {
            Frame.Navigate(
                typeof(DocumentPreviewPage),
                new PreviewRequest(item, ViewModel.Results.ToList(), ViewModel.OpenedSourceName));
            return;
        }

        Frame.Navigate(typeof(DocumentPreviewPage), item);
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        NavigateShell("settings");
    }

    private void OpenPrivacy_Click(object sender, RoutedEventArgs e)
    {
        NavigateShell("privacy");
    }

    private void OpenSection_Click(object sender, RoutedEventArgs e)
    {
        NavigateShell("open");
    }

    private void BatchSection_Click(object sender, RoutedEventArgs e)
    {
        NavigateShell("batch");
    }

    private void HistorySection_Click(object sender, RoutedEventArgs e)
    {
        NavigateShell("history");
    }

    private async void ShowDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ViewModel.DiagnosticPreview))
            {
                return;
            }

            if (!App.Settings.DiagnosticsEnabled)
            {
                var disabledDialog = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = "Dettagli per l'assistenza disattivati",
                    Content = "I dettagli per l'assistenza sono facoltativi e restano disattivati finché non li attivi tu in Impostazioni. Non contengono mai documenti, contenuti, nomi di file o cartelle.",
                    PrimaryButtonText = "Apri Impostazioni",
                    CloseButtonText = "Chiudi"
                };

                var result = await disabledDialog.FollowAppTheme().ShowAsync();
                if (result == ContentDialogResult.Primary)
                {
                    NavigateShell("settings");
                }

                return;
            }

            var previewBox = new TextBox
            {
                Text = ViewModel.DiagnosticPreview,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Cascadia Mono, Consolas"),
                MinWidth = 560,
                MinHeight = 280
            };

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Dettagli per l'assistenza",
                Content = new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = "È un testo tecnico: copialo e incollalo in un'email, non serve capirlo.",
                            TextWrapping = TextWrapping.Wrap
                        },
                        previewBox
                    }
                },
                PrimaryButtonText = "Copia i dettagli",
                CloseButtonText = "Chiudi"
            };

            var dialogResult = await dialog.FollowAppTheme().ShowAsync();
            if (dialogResult == ContentDialogResult.Primary)
            {
                var package = new DataPackage();
                package.SetText(ViewModel.DiagnosticPreview);
                Clipboard.SetContent(package);
            }
        }
        catch
        {
            // Dialogo o copia negli appunti possono fallire (per esempio appunti
            // bloccati da un altro programma): niente crash.
        }
    }

    private static void NavigateShell(string tag)
    {
        if (App.MainWindow is MainWindow window)
        {
            window.NavigateTo(tag);
        }
    }

    private void SetMode(string? tag)
    {
        _mode = tag switch
        {
            "open" or "convert" => PageMode.Open,
            "history" => PageMode.History,
            _ => PageMode.Home
        };

        UpdateSectionVisibility();

        // "Apri" (doppio clic su un file, ritorno dall'anteprima) è la stessa
        // Home senza le scorciatoie: stesso titolo, così dopo un file che non si
        // apre non sembra di essere finiti in un'altra pagina.
        HeaderTitle.Text = _mode switch
        {
            PageMode.History => "Cronologia",
            _ => "Benvenuto in Apri P7M"
        };

        HeaderSubtitle.Text = _mode switch
        {
            PageMode.History => "Qui ritrovi i documenti aperti da quando hai avviato l'app. Quando la chiudi, l'elenco si svuota da solo e non resta salvato da nessuna parte.",
            _ => "Per leggere file firmati .p7m e fatture elettroniche sul tuo PC. Tutto gratis, senza pubblicità."
        };

        PageScrollViewer.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void SupportLine_Click(Microsoft.UI.Xaml.Documents.Hyperlink sender, Microsoft.UI.Xaml.Documents.HyperlinkClickEventArgs args)
    {
        if (App.MainWindow is MainWindow window)
        {
            window.NavigateTo("support");
        }
    }

    private void UpdateSectionVisibility()
    {
        ShortcutsSection.Visibility = _mode == PageMode.Home ? Visibility.Visible : Visibility.Collapsed;
        SupportLine.Visibility = _mode == PageMode.Home
            && App.Settings.SuccessfulOpenCount >= 1
            && !App.Settings.SupportPromptOptOut
                ? Visibility.Visible
                : Visibility.Collapsed;
        OpenSection.Visibility = _mode is PageMode.Home or PageMode.Open ? Visibility.Visible : Visibility.Collapsed;
        HistorySection.Visibility = _mode == PageMode.History ? Visibility.Visible : Visibility.Collapsed;
        ResultsSection.Visibility = _mode == PageMode.Open && ViewModel.HasResults
            ? Visibility.Visible
            : Visibility.Collapsed;

        // L'errore riguarda l'ultima apertura: in Cronologia non c'entra più
        // niente, anche se OpenSection (che lo contiene) è già nascosta.
        OpenErrorBar.Visibility = _mode == PageMode.History ? Visibility.Collapsed : Visibility.Visible;

        UpdateHistoryVisibility();
    }

    private void UpdateHistoryVisibility()
    {
        EmptyHistoryPanel.Visibility =ViewModel.HasRecentResults ? Visibility.Collapsed : Visibility.Visible;
        HistoryList.Visibility = ViewModel.HasRecentResults ? Visibility.Visible : Visibility.Collapsed;
    }
}
