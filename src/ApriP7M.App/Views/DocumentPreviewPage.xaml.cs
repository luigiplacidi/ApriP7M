using ApriP7M.App.Services;
using ApriP7M.App.ViewModels;
using ApriP7M.Core.Detection;
using ApriP7M.Core.Diagnostics;
using ApriP7M.Core.Invoice;
using ApriP7M.Core.Privacy;
using ApriP7M.Core.Support;
using ApriP7M.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Web.WebView2.Core;
using Windows.System;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace ApriP7M.App.Views;

public sealed partial class DocumentPreviewPage : Page
{
    // Host virtuale usato per servire il PDF a WebView2: nella versione Store
    // (pacchettizzata) i file:/// dalla cartella temporanea non vengono caricati.
    private const string PreviewHost = "anteprima.aprip7m.local";

    private ResultItem? _item;
    private string? _previewPath;

    // Gli altri documenti dello stesso file (archivio) e la posizione di quello
    // mostrato. Vuoto/null quando il file ha dato un solo documento.
    private IReadOnlyList<ResultItem> _siblings = [];
    private string? _sourceName;
    private int _index;

    // Ripetono il calcolo "riga o colonna" quando cambia ciò che serve (es. il
    // promemoria delle fatture compare o sparisce).
    private readonly Action _refreshFooterLayout;

    public DocumentPreviewPage()
    {
        InitializeComponent();

        // Piede: si misura la larghezza vera dei pulsanti (cambia col testo
        // grande e con le etichette) e la si confronta con lo spazio del
        // contenitore, non con costanti. Altre righe: larghezza reale e testo di Windows.
        _refreshFooterLayout = AdaptiveButtonRow.Watch(FooterGrid, _ => UpdateFooterLayout());
        // I pulsanti del piede compaiono o spariscono anche dopo l'apertura (Stampa
        // a PDF caricato, Salva allegati dopo la lettura): quando cambia la loro
        // dimensione si ripete la scelta riga/colonna, altrimenti resterebbe vecchia.
        PreviewActions.SizeChanged += (_, _) => UpdateFooterLayout();
        SaveInfo.Closed += (_, _) => UpdateInfoRow();
        AdaptiveButtonRow.Attach(SupportStripGrid, () => 620, ApplySupportStripLayout);
        AdaptiveButtonRow.Attach(DocumentNav, () => 560, ApplyDocumentNavLayout);
    }

    // La riga con conferma di salvataggio e invito sparisce del tutto quando è vuota,
    // così non lascia uno spazio vuoto tra anteprima e piede.
    private void UpdateInfoRow()
        => InfoScroller.Visibility = SaveInfo.IsOpen || SupportStrip.Visibility == Visibility.Visible
            ? Visibility.Visible
            : Visibility.Collapsed;

    // Larghezza minima sotto cui il promemoria diventa illeggibile (va sopra).
    private const double FooterHintMinWidth = 240;
    private const double FooterSpacing = 12;

    private void UpdateFooterLayout()
    {
        // Larghezza naturale dei pulsanti in riga: si misura con orientamento orizzontale.
        PreviewActions.Orientation = Orientation.Horizontal;
        PreviewActions.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var buttonsWidth = PreviewActions.DesiredSize.Width;

        var hasHint = InvoiceSaveHint.Visibility == Visibility.Visible;
        var layout = FooterLayoutRules.Decide(
            FooterGrid.ActualWidth, buttonsWidth, FooterHintMinWidth, hasHint, FooterSpacing);

        var beside = layout == FooterLayout.Beside;
        Grid.SetRow(InvoiceSaveHint, 0);
        Grid.SetColumn(InvoiceSaveHint, 0);
        Grid.SetColumnSpan(InvoiceSaveHint, beside ? 1 : 2);
        InvoiceSaveHint.Margin = beside || !hasHint ? new Thickness(0) : new Thickness(0, 0, 0, 10);

        Grid.SetRow(PreviewActions, beside ? 0 : 1);
        Grid.SetColumn(PreviewActions, beside ? 1 : 0);
        Grid.SetColumnSpan(PreviewActions, beside ? 1 : 2);
        var column = layout == FooterLayout.Column;
        PreviewActions.Orientation = column ? Orientation.Vertical : Orientation.Horizontal;
        PreviewActions.HorizontalAlignment = column ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
    }

    private void ApplySupportStripLayout(bool stack)
    {
        Grid.SetRow(SupportStripButtons, stack ? 1 : 0);
        Grid.SetColumn(SupportStripButtons, stack ? 0 : 2);
        Grid.SetColumnSpan(SupportStripButtons, stack ? 3 : 1);
        SupportStripButtons.Orientation = stack ? Orientation.Vertical : Orientation.Horizontal;
        SupportStripButtons.HorizontalAlignment = stack ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
    }

    private void ApplyDocumentNavLayout(bool stack)
    {
        // I due pulsanti restano affiancati (sono corti): sotto il testo, non accanto.
        Grid.SetRow(DocumentNavButtons, stack ? 1 : 0);
        Grid.SetColumn(DocumentNavButtons, stack ? 0 : 1);
        Grid.SetColumnSpan(DocumentNavButtons, stack ? 2 : 1);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        ResultItem item;
        switch (e.Parameter)
        {
            case PreviewRequest request:
                item = request.Item;
                _siblings = request.Siblings;
                _sourceName = request.SourceName;
                _index = Math.Max(0, _siblings.ToList().IndexOf(item));
                break;
            case ResultItem single:
                item = single;
                break;
            default:
                ClosePreview();
                return;
        }

        LoadItem(item);
        // L'invito al sostegno NON si mostra all'apertura: solo dopo un
        // salvataggio o una stampa (il documento è servito), così non sembra
        // il prezzo per vederlo.
    }

    /// <summary>Mostra un documento: usato all'apertura e passando agli altri dello stesso archivio.</summary>
    private void LoadItem(ResultItem item)
    {
        _item = item;
        ResetPreviewArea();
        ConfigureHeader(item);
        SignatureInfoBanner.Show(item.Document.Signatures, item.Document.Timestamps);
        SavePdfButton.Visibility = CanSavePdf(item) ? Visibility.Visible : Visibility.Collapsed;
        ConfigureAttachmentsButton(item);
        ConfigureDocumentNav();
        _refreshFooterLayout();
        ShowPreview(item);
    }

    /// <summary>
    /// Riporta l'anteprima allo stato iniziale prima di mostrare un altro
    /// documento: niente resti del precedente (testo, pulsante Stampa, conferma di salvataggio).
    /// </summary>
    private void ResetPreviewArea()
    {
        PdfPreview.Visibility = Visibility.Collapsed;
        TextPreview.Visibility = Visibility.Collapsed;
        TextPreview.Text = string.Empty;
        NoPreview.Visibility = Visibility.Collapsed;
        NoPreviewMessage.Text = DefaultNoPreviewMessage;
        PrintButton.Visibility = Visibility.Collapsed;
        SaveInfo.IsOpen = false;
        // L'invito al sostegno riguardava il salvataggio del documento precedente.
        SupportStrip.Visibility = Visibility.Collapsed;
        UpdateInfoRow();
        HidePreviewLoading();
    }

    private const string DefaultNoPreviewMessage =
        "Il documento è aperto, ma non è di un tipo che si vede in anteprima. Puoi salvarlo sul PC con i pulsanti qui sotto e aprirlo con il programma adatto.";

    /// <summary>"Documento i di N" con Precedente/Successivo: solo se i documenti sono più di uno.</summary>
    private void ConfigureDocumentNav()
    {
        var position = new DocumentSetPosition(_index, _siblings.Count);
        DocumentNav.Visibility = position.IsMultiple ? Visibility.Visible : Visibility.Collapsed;
        if (!position.IsMultiple)
        {
            return;
        }

        DocumentPositionText.Text = position.Label(_sourceName);
        PreviousDocumentButton.IsEnabled = position.HasPrevious;
        NextDocumentButton.IsEnabled = position.HasNext;
    }

    private void PreviousDocument_Click(object sender, RoutedEventArgs e) => MoveTo(_index - 1, NextDocumentButton);

    private void NextDocument_Click(object sender, RoutedEventArgs e) => MoveTo(_index + 1, PreviousDocumentButton);

    private void MoveTo(int index, Button otherButton)
    {
        if (index < 0 || index >= _siblings.Count)
        {
            return;
        }

        var forward = index > _index;
        _index = index;
        LoadItem(_siblings[index]);

        // Il pulsante premuto si disattiva arrivando al primo/ultimo documento:
        // il fuoco passa all'altro, altrimenti chi usa la tastiera lo perde.
        var position = new DocumentSetPosition(_index, _siblings.Count);
        var pressedIsNowDisabled = forward ? !position.HasNext : !position.HasPrevious;
        if (pressedIsNowDisabled && otherButton.IsEnabled)
        {
            otherButton.Focus(FocusState.Keyboard);
        }
    }

    /// <summary>
    /// Decide se proporre l'invito al sostegno dopo un salvataggio o una stampa,
    /// secondo le regole di <see cref="SupportPrompts"/> (mai se l'utente ha
    /// scelto di non vederlo più, mai due volte nella stessa sessione, dal 3°
    /// documento aperto in poi, poi con 10 documenti in più e una settimana).
    /// </summary>
    private static bool ShouldOfferSupport()
        => SupportPrompts.ShouldInvite(
            SupportMoment.AfterUse, SupportSessionState.Build(App.Settings), DateTime.UtcNow);

    // true se l'invito è già stato mostrato (o chiuso/rifiutato) in questa
    // apertura della pagina: senza, ogni salvataggio successivo (es. "Salva
    // allegati" poi "Salva in PDF" sullo stesso documento) lo farebbe
    // ricomparire anche dopo che l'utente lo ha chiuso con la X. Al massimo
    // una volta per documento aperto, non una volta per salvataggio.
    private bool _supportStripHandledThisOpen;

    /// <summary>
    /// Mostra l'invito al sostegno sotto il documento. Chiamato da
    /// <see cref="ShowSaved"/> dopo un salvataggio riuscito e da
    /// <see cref="Print_Click"/> dopo la stampa: mai all'apertura del
    /// documento. Sempre chiudibile.
    /// </summary>
    private void MaybeShowSupportStrip()
    {
        if (_supportStripHandledThisOpen || !ShouldOfferSupport())
        {
            return;
        }

        _supportStripHandledThisOpen = true;

        // L'invito è stato davvero mostrato: non deve ricomparire in questa
        // sessione, e la data conta per i 7 giorni della prossima volta.
        SupportSessionState.MarkInvited(App.Settings);
        App.SaveSettings();

        SupportSatispayButton.Visibility =
            DonationLinks.HasSatispay ? Visibility.Visible : Visibility.Collapsed;
        SupportStrip.Visibility = Visibility.Visible;
        UpdateInfoRow();
    }

    private async void SupportPayPal_Click(object sender, RoutedEventArgs e)
        => await OpenLinkAsync(DonationLinks.PayPal);

    private async void SupportSatispay_Click(object sender, RoutedEventArgs e)
        => await OpenLinkAsync(DonationLinks.Satispay);

    private void SupportClose_Click(object sender, RoutedEventArgs e)
    {
        _supportStripHandledThisOpen = true;
        SupportStrip.Visibility = Visibility.Collapsed;
        UpdateInfoRow();
    }

    private void SupportOptOut_Click(object sender, RoutedEventArgs e)
    {
        App.Settings.SupportPromptOptOut = true;
        App.SaveSettings();
        _supportStripHandledThisOpen = true;
        SupportStrip.Visibility = Visibility.Collapsed;
        UpdateInfoRow();
    }

    private static async Task OpenLinkAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            await Launcher.LaunchUriAsync(new Uri(url));
        }
        catch
        {
            // Un link che non si apre non deve far cadere l'app.
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);

        try
        {
            // Chiude il motore del visualizzatore così il file PDF temporaneo
            // non resta bloccato (in uso) quando proviamo a eliminarlo sotto.
            PdfPreview.Close();
        }
        catch
        {
            // Il visualizzatore potrebbe non essersi mai inizializzato (es.
            // runtime WebView2 assente): niente da chiudere, si va avanti.
        }

        DeletePreviewFile();
        if (ReferenceEquals(s_current, this))
        {
            s_current = null;
        }
    }

    private void ConfigureHeader(ResultItem item)
    {
        // Titolo: per le fatture "{Fornitore} · n. {Numero} · {data}" quando
        // c'è il riepilogo; per tutti gli altri documenti (e per una fattura
        // senza alcun dato leggibile) il nome del file.
        var summary = item.Document.InvoiceSummary;
        var invoiceTitle = summary is null ? "" : InvoicePreviewTitle.Build(summary);
        if (invoiceTitle.Length > 0)
        {
            ResultTitle.Text = invoiceTitle;
            ResultSubtitle.Text = item.DisplayName;
        }
        else
        {
            ResultTitle.Text = item.DisplayName;
            ResultSubtitle.Text = item.Kind switch
            {
                // Una fattura senza dati di testata leggibili (XML anomalo) resta
                // una fattura: il consiglio su PDF/originale vale comunque, non il
                // generico "Tipo rilevato" pensato per i documenti non-fattura.
                FileKind.InvoiceXml => "Per tenerla o stamparla premi «Salva in PDF». «Salva la fattura originale» serve solo se te la chiede il commercialista.",
                FileKind.Pdf => "È un documento PDF. Il file che hai ricevuto resta com'è: per tenerne una copia premi «Salva il documento».",
                _ => $"Tipo rilevato: {item.KindLabel}. Puoi leggerlo qui o salvarlo sul PC."
            };
        }

        // Promemoria sotto i pulsanti, solo per le fatture: il PDF basta per
        // leggere/stampare, ma per il fisco vale il file originale dalla PEC.
        InvoiceSaveHint.Visibility = item.Kind == FileKind.InvoiceXml
            ? Visibility.Visible
            : Visibility.Collapsed;

        // "Salva originale" faceva credere di salvare il file firmato: invece
        // si salva il contenuto, senza la firma digitale. Lo diciamo chiaro.
        var ext = NormalizeExtension(item.Document.OriginalExtension);
        SaveOriginalButton.Content = item.Kind == FileKind.InvoiceXml
            ? "Salva la fattura originale (XML)"
            : $"Salva il file {ext}";
        var tip = "Salva il contenuto del documento così com'è. Se hai aperto un file .p7m, " +
                  "questo è il documento estratto, senza la firma digitale: il file firmato resta dov'era.";
        ToolTipService.SetToolTip(SaveOriginalButton, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(SaveOriginalButton, tip);

        // Un PDF (anche estratto da un .pdf.p7m) non ha una versione "di
        // cortesia" diversa dall'originale: i due pulsanti salverebbero lo
        // stesso file due volte. Ne resta uno solo, con l'etichetta giusta.
        if (item.Kind == FileKind.Pdf && SavesSameBytesAsPdfButton(item))
        {
            SaveOriginalButton.Visibility = Visibility.Collapsed;
            SavePdfButton.Content = "Salva il documento (PDF)";
        }
        else
        {
            SaveOriginalButton.Visibility = Visibility.Visible;
            SavePdfButton.Content = "Salva in PDF";
        }
    }

    /// <summary>
    /// true se, per questo documento, "Salva in PDF" scriverebbe esattamente
    /// gli stessi byte di "Salva il file originale": in quel caso un solo
    /// pulsante basta e non confonde con due scelte identiche.
    /// </summary>
    private static bool SavesSameBytesAsPdfButton(ResultItem item)
    {
        var pdfBytes = item.Document.ReadablePdf ?? item.Document.OriginalContent;
        var originalBytes = item.Document.OriginalContent;
        return ReferenceEquals(pdfBytes, originalBytes) || pdfBytes.AsSpan().SequenceEqual(originalBytes);
    }

    private async void ShowPreview(ResultItem item)
    {
        var version = ++_showVersion;
        PreviewLoading.Visibility = Visibility.Visible;
        PreviewLoading.IsActive = true;

        var pdfBytes = item.Document.ReadablePdf;
        if (pdfBytes is null && item.Kind == FileKind.Pdf)
        {
            pdfBytes = item.Document.OriginalContent;
        }

        if (pdfBytes is { Length: > 0 } && await TryShowPdfAsync(pdfBytes, version))
        {
            // Il cerchio di caricamento si nasconde quando il PDF ha finito di
            // caricare (NavigationCompleted) o se il viewer si pianta prima.
            return;
        }

        if (item.Kind is FileKind.Xml or FileKind.InvoiceXml)
        {
            // Un XML da decine di MB intero in UI blocca la finestra: lo
            // decodifichiamo fuori dal thread della UI e, se è troppo grande,
            // ne mostriamo solo l'inizio.
            var content = item.Document.OriginalContent;
            var (text, cut) = await Task.Run(() => TextPreviewText.Truncate(content, TextPreviewText.MaxBytes));
            if (version != _showVersion)
            {
                return;
            }

            if (cut)
            {
                text += "\n\n[…] Anteprima accorciata: il file è molto grande. " +
                        "Il file completo si salva con i pulsanti qui sotto.";
            }

            TextPreview.Text = text;
            TextPreview.Visibility = Visibility.Visible;
            HidePreviewLoading();
            return;
        }

        // Nessuna anteprima possibile (formato non visualizzabile o viewer non
        // disponibile): il documento resta estratto e salvabile sul PC.
        NoPreview.Visibility = Visibility.Visible;
        HidePreviewLoading();
    }

    private void HidePreviewLoading()
    {
        PreviewLoading.IsActive = false;
        PreviewLoading.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Tenta l'anteprima PDF nel viewer integrato (WebView2). Se il runtime non
    /// è disponibile o l'inizializzazione fallisce, ritorna false e lascia
    /// mostrare il fallback "Anteprima non disponibile" (con salvataggio).
    /// </summary>
    private async Task<bool> TryShowPdfAsync(byte[] pdfBytes, int version)
    {
        try
        {
            // Una cartella solo per questa pagina: il visualizzatore vede i PDF
            // di questa anteprima e nient'altro della cartella temporanea.
            // Il PID nel nome: un'altra copia dell'app, avviandosi, non la cancella.
            // Passando a un altro documento dello stesso archivio la cartella
            // resta e cambia il file; tutto sparisce lasciando la pagina.
            var newFolder = _previewFolder is null;
            var folder = _previewFolder ?? Path.Combine(
                GetPreviewRoot(),
                PreviewFolderNaming.NewName(Environment.ProcessId, Guid.NewGuid()));
            Directory.CreateDirectory(folder);
            _previewFolder = folder;
            s_current = this;

            // Il PDF del documento precedente non serve più: via subito (se il
            // visualizzatore lo tiene ancora aperto resta fino all'uscita).
            if (_previewPath is not null)
            {
                try { File.Delete(_previewPath); } catch { /* si ripulisce all'uscita */ }
            }

            var fileName = $"documento-{++_previewCounter}.pdf";
            _previewPath = Path.Combine(folder, fileName);
            await File.WriteAllBytesAsync(_previewPath, pdfBytes);

            // Inizializza esplicitamente il motore: senza, un runtime WebView2
            // assente lascerebbe l'anteprima bianca senza spiegazione.
            await PdfPreview.EnsureCoreWebView2Async();
            if (version != _showVersion)
            {
                // Nel frattempo si è passati a un altro documento: non si
                // tocca l'anteprima, ci pensa la richiesta più recente.
                return true;
            }

            ConfigureViewerOnce(PdfPreview.CoreWebView2);

            // Serviamo la cartella tramite un host virtuale invece di un file:///.
            // Nella versione Store (pacchettizzata) WebView2 non carica i file
            // locali per percorso; con l'host virtuale funziona in entrambe.
            if (newFolder)
            {
                PdfPreview.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    PreviewHost, folder, CoreWebView2HostResourceAccessKind.Allow);
            }

            // "#view=FitH": il PDF si apre adattato alla larghezza dell'area,
            // senza barra di scorrimento orizzontale alla prima apertura.
            PdfPreview.Source = new Uri($"https://{PreviewHost}/{fileName}#view=FitH");
            PdfPreview.Visibility = Visibility.Visible;
            // Lo "Stampa" ha senso solo quando c'è davvero un PDF mostrato: il
            // visualizzatore integrato ha già i suoi pulsanti di navigazione
            // tra le pagine, qui non ne serve un secondo set (e non sapremmo
            // comunque dire con certezza quante pagine ha il documento).
            PrintButton.Visibility = Visibility.Visible;
            return true;
        }
        catch
        {
            if (version != _showVersion)
            {
                // Una richiesta superata dalla successiva: non cancella la cartella
                // condivisa (con il file del documento nuovo) né tocca l'anteprima.
                return true;
            }

            PdfPreview.Visibility = Visibility.Collapsed;
            PrintButton.Visibility = Visibility.Collapsed;
            DeletePreviewFile();
            _previewPath = null;
            HidePreviewLoading();
            return false;
        }
    }

    /// <summary>Apre la finestra di stampa di sistema sul PDF mostrato nell'anteprima.</summary>
    private void Print_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // Dialogo di stampa di sistema (non quello "da browser" del motore):
            // è quello che l'utente di Windows già conosce dagli altri programmi.
            PdfPreview.CoreWebView2?.ShowPrintUI(CoreWebView2PrintDialogKind.System);
        }
        catch
        {
            // Il visualizzatore potrebbe non essere più disponibile (es.
            // processo del motore terminato): niente da stampare, si va avanti.
            return;
        }

        // Stampare è il modo più comune di usare il documento: come dopo un
        // salvataggio, è il momento giusto per l'invito (se le regole lo permettono).
        MaybeShowSupportStrip();
    }

    private bool _viewerConfigured;
    private int _previewCounter;
    private int _showVersion;

    /// <summary>
    /// Il visualizzatore mostra solo il PDF dell'anteprima. Un link dentro al
    /// documento non apre un sito dentro l'app (dove potrebbe fingersi una
    /// pagina dell'app stessa): si chiede se aprirlo nel browser.
    /// </summary>
    private void ConfigureViewerOnce(CoreWebView2 core)
    {
        if (_viewerConfigured)
        {
            return;
        }

        _viewerConfigured = true;

        // Il cerchio di caricamento resta visibile finché il PDF non ha
        // davvero finito di caricare: altrimenti sui file grandi la
        // finestra sembra ferma senza che nulla lo segnali.
        PdfPreview.NavigationCompleted += (_, _) => HidePreviewLoading();

        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;

        // Se il processo del visualizzatore si pianta (es. msedgewebview2.exe
        // terminato da Gestione attività), l'app non deve restare bloccata su
        // un'anteprima morta: si passa al fallback. Il messaggio è diverso da
        // quello per i formati non visualizzabili: qui il file è un PDF
        // regolare, si è solo rotto il visualizzatore, non ha senso dire che
        // "non è di un tipo che si vede in anteprima".
        core.ProcessFailed += (_, args) =>
        {
            // Solo i guasti da cui WebView2 non si riprende da solo: il processo
            // del browser o del visualizzatore (render) è terminato. GPU, utility,
            // frame o "non risponde" (può durare solo un po' su un PDF grande o
            // su un PC lento) si risolvono da sé: l'anteprima resta com'è.
            if (args.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessExited))
            {
                return;
            }

            // Un'eccezione uscita da un callback della DispatcherQueue può
            // terminare il processo: il corpo è protetto.
            DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    PdfPreview.Visibility = Visibility.Collapsed;
                    PrintButton.Visibility = Visibility.Collapsed;
                    NoPreviewMessage.Text =
                        "Il visualizzatore si è interrotto. Il documento è aperto: puoi salvarlo con i pulsanti qui sotto.";
                    NoPreview.Visibility = Visibility.Visible;
                    HidePreviewLoading();
                }
                catch (Exception ex)
                {
                    CrashLogService.Record("UI", ex);
                }
            });
        };

        core.NavigationStarting += (_, args) =>
        {
            if (IsPreviewAddress(args.Uri))
            {
                return;
            }

            args.Cancel = true;
            OfferExternalLinkFireAndForget(args.Uri);
        };

        // Il pulsante "Salva" del visualizzatore passa dal nostro salvataggio:
        // stessa conferma "Salvato in…", stesso avviso di provenienza per i PDF
        // arrivati dal mittente, invece di un download silenzioso in Download.
        core.DownloadStarting += (_, args) =>
        {
            args.Cancel = true;
            args.Handled = true;
            SavePdf_Click(this, new RoutedEventArgs());
        };

        core.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            if (!IsPreviewAddress(args.Uri))
            {
                OfferExternalLinkFireAndForget(args.Uri);
            }
        };
    }

    private static bool IsPreviewAddress(string? uri)
        => uri is not null
           && (uri.StartsWith($"https://{PreviewHost}/", StringComparison.OrdinalIgnoreCase)
               || uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Link nel documento: solo indirizzi web, e solo dopo aver chiesto. Il
    /// documento non viene mai inviato: si apre soltanto il link nel browser.
    /// </summary>
    private async void OfferExternalLinkFireAndForget(string? uri) => await OfferExternalLinkAsync(uri);

    private async Task OfferExternalLinkAsync(string? uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var target)
            || (target.Scheme != Uri.UriSchemeHttps && target.Scheme != Uri.UriSchemeHttp))
        {
            return; // file:, javascript:, programmi esterni: mai.
        }

        try
        {
            var choice = await new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Aprire questo link?",
                // IdnHost mostra i domini con lettere "strane" nella forma xn--...:
                // un sito che imita un nome noto con caratteri simili si riconosce.
                Content = $"Il documento contiene un collegamento a:\n{target.IdnHost}\n\n" +
                          "Si aprirà nel tuo browser. Aprilo solo se ti fidi di chi ti ha mandato il documento.",
                PrimaryButtonText = "Apri nel browser",
                CloseButtonText = "Annulla",
                DefaultButton = ContentDialogButton.Close
            }.FollowAppTheme().ShowAsync();

            if (choice == ContentDialogResult.Primary)
            {
                await Launcher.LaunchUriAsync(target);
            }
        }
        catch
        {
            // Un dialogo già aperto o un link che non si apre: non succede nulla.
        }
    }

    private string? _previewFolder;

    // L'anteprima PDF attualmente mostrata (una sola alla volta): serve a ripulire
    // la copia temporanea anche quando si chiude la finestra senza tornare indietro.
    private static DocumentPreviewPage? s_current;

    /// <summary>
    /// Chiusura della finestra con un documento aperto: chiude il visualizzatore
    /// e cancella la copia temporanea del PDF (nessuna copia in chiaro sul disco).
    /// </summary>
    public static void CleanUpOnWindowClose()
    {
        var page = s_current;
        s_current = null;
        if (page is null)
        {
            return;
        }

        try
        {
            page.PdfPreview.Close();
        }
        catch
        {
            // Visualizzatore non inizializzato o già chiuso.
        }

        page.DeletePreviewFile();
    }

    /// <summary>
    /// Toglie le cartelle di anteprima rimaste da sessioni chiuse male (crash,
    /// spegnimento). Chiamato all'avvio, in sottofondo. Non tocca quelle di un'altra
    /// copia dell'app ancora in esecuzione (vedi <see cref="PreviewFolderNaming"/>).
    /// </summary>
    public static void DeleteLeftoverPreviews()
    {
        try
        {
            var root = GetPreviewRoot();
            var now = DateTime.UtcNow;
            foreach (var dir in Directory.EnumerateDirectories(root, PreviewFolderNaming.Prefix + "*"))
            {
                try
                {
                    if (!PreviewFolderNaming.ShouldDelete(
                            Path.GetFileName(dir), Environment.ProcessId, IsProcessAlive,
                            Directory.GetLastWriteTimeUtc(dir), now, ProcessStartUtc))
                    {
                        continue;
                    }

                    Directory.Delete(dir, recursive: true);
                }
                catch
                {
                    // In uso da un'altra finestra: la prossima volta.
                }
            }

            // Formato delle versioni precedenti: "<32 cifre esadecimali>.pdf".
            foreach (var file in Directory.EnumerateFiles(root, "*.pdf"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (name.Length == 32 && name.All(Uri.IsHexDigit))
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch
                    {
                        // best effort
                    }
                }
            }
        }
        catch
        {
            // Pulizia best effort.
        }
    }

    /// <summary>Quando è partito il processo, se Windows lo dice (altrimenti null).</summary>
    private static DateTime? ProcessStartUtc(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return process.StartTime.ToUniversalTime();
        }
        catch
        {
            return null; // non si riesce a saperlo: la cartella resta
        }
    }

    /// <summary>Vero se il processo esiste ancora (nel dubbio, vero).</summary>
    private static bool IsProcessAlive(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false; // nessun processo con questo identificativo
        }
        catch
        {
            return true; // nel dubbio non si cancella
        }
    }

    /// <summary>
    /// Cartella scrivibile per l'anteprima, valida sia nella versione Store
    /// (pacchettizzata) sia in quella con installer (non pacchettizzata).
    /// </summary>
    private static string GetPreviewRoot()
    {
        string folder;
        try
        {
            // App pacchettizzata: cartella temporanea dedicata dell'app.
            folder = ApplicationData.Current.TemporaryFolder.Path;
        }
        catch
        {
            // App non pacchettizzata: cartella temporanea di sistema.
            folder = Path.Combine(Path.GetTempPath(), "ApriP7M");
        }

        Directory.CreateDirectory(folder);
        return folder;
    }

    private async void SavePdf_Click(object sender, RoutedEventArgs e)
    {
        if (_item is null)
        {
            return;
        }

        var bytes = _item.Document.ReadablePdf;
        if (bytes is null && _item.Kind == FileKind.Pdf)
        {
            bytes = _item.Document.OriginalContent;
        }

        if (bytes is { Length: > 0 })
        {
            // Il PDF di cortesia lo genera l'app: non serve il segno di
            // provenienza. Un PDF estratto da un .p7m invece arriva da fuori.
            var fromOutside = _item.Document.ReadablePdf is null;
            await SaveBytesAsync(bytes, _item.DisplayName, "pdf", "PDF", fromOutside);
        }
    }

    /// <summary>
    /// Mostra "Salva allegati" solo se il documento ne contiene (es. fatture con
    /// allegati incorporati). L'etichetta indica quanti sono, così è chiaro.
    /// </summary>
    private void ConfigureAttachmentsButton(ResultItem item)
    {
        var count = item.Document.Attachments.Count;
        if (count == 0)
        {
            SaveAttachmentsButton.Visibility = Visibility.Collapsed;
            return;
        }

        SaveAttachmentsButton.Content = count == 1 ? "Salva allegato" : $"Salva allegati ({count})";
        SaveAttachmentsButton.Visibility = Visibility.Visible;
    }

    private async void SaveAttachments_Click(object sender, RoutedEventArgs e)
    {
        if (_item is null)
        {
            return;
        }

        var attachments = _item.Document.Attachments;
        if (attachments.Count == 0)
        {
            return;
        }

        try
        {
            if (attachments.Count == 1)
            {
                await SaveSingleAttachmentAsync(attachments[0]);
            }
            else
            {
                await SaveAllAttachmentsAsync(attachments);
            }
        }
        catch
        {
            // Un salvataggio non riuscito non deve far cadere l'app, ma
            // l'utente deve saperlo: altrimenti crede di avere il file.
            ShowSaveFailed();
        }
    }

    private async Task SaveSingleAttachmentAsync(EmbeddedAttachment attachment)
    {
        var suggested = AttachmentNaming.SafeFileName(attachment);
        var extension = Path.GetExtension(suggested);
        if (string.IsNullOrEmpty(extension))
        {
            extension = ".bin";
            suggested += extension;
        }

        if (!await SavedFileSafety.ConfirmIfDangerousAsync(XamlRoot, suggested))
        {
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            // Nome completo di estensione: così il picker la mostra già nel campo.
            SuggestedFileName = suggested
        };
        picker.FileTypeChoices.Add("Allegato", new List<string> { extension });

        var hwnd = WindowNative.GetWindowHandle(App.MainWindow);
        InitializeWithWindow.Initialize(picker, hwnd);

        StorageFile? file = await picker.PickSaveFileAsync();
        if (file is null)
        {
            return;
        }

        await FileIO.WriteBytesAsync(file, attachment.Content);

        // Rete di sicurezza: se il picker non ha aggiunto l'estensione dal tipo
        // scelto, la mettiamo noi. Senza estensione il file non si aprirebbe con
        // il programma giusto (era il caso segnalato dagli utenti).
        if (!file.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            await file.RenameAsync(file.Name + extension, NameCollisionOption.GenerateUniqueName);
        }

        SavedFileSafety.MarkAsFromInternet(file.Path);
        ShowSaved(file.Path);
    }

    private async Task SaveAllAttachmentsAsync(IReadOnlyList<EmbeddedAttachment> attachments)
    {
        // Un solo avviso per tutto il gruppo, con i nomi dei file sospetti.
        var dangerous = attachments
            .Select((a, i) => AttachmentNaming.SafeFileName(a, i + 1))
            .Where(AttachmentNaming.IsPotentiallyDangerous)
            .ToList();
        if (dangerous.Count > 0 &&
            !await SavedFileSafety.ConfirmIfDangerousAsync(XamlRoot, string.Join("\", \"", dangerous)))
        {
            return;
        }

        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");

        var hwnd = WindowNative.GetWindowHandle(App.MainWindow);
        InitializeWithWindow.Initialize(picker, hwnd);

        StorageFolder? folder = await picker.PickSingleFolderAsync();
        if (folder is null)
        {
            return;
        }

        var saved = 0;
        for (var i = 0; i < attachments.Count; i++)
        {
            var name = AttachmentNaming.SafeFileName(attachments[i], i + 1);
            // GenerateUniqueName evita di sovrascrivere file esistenti o allegati
            // con lo stesso nome (aggiunge " (2)", " (3)"...).
            var target = await folder.CreateFileAsync(name, CreationCollisionOption.GenerateUniqueName);
            await FileIO.WriteBytesAsync(target, attachments[i].Content);
            SavedFileSafety.MarkAsFromInternet(target.Path);
            saved++;
        }

        ShowSaved(folder.Path, saved == 1
            ? $"1 allegato salvato nella cartella \"{folder.Name}\"."
            : $"{saved} allegati salvati nella cartella \"{folder.Name}\".");
    }

    // Cartella da aprire con il pulsante della conferma di salvataggio e, per
    // un file solo, il file da selezionare in Esplora file.
    private string? _lastSavedFolder;
    private string? _lastSavedFile;

    /// <summary>
    /// Conferma visibile dopo ogni salvataggio: dice dove è finito il file e
    /// permette di aprire la cartella. Senza, chi non è pratico non lo ritrova.
    /// </summary>
    /// <param name="mentionInternetZone">
    /// true quando il file salvato viene da fuori (documento del mittente, non
    /// generato dall'app): Windows lo marca come "da Internet" e lo segnala
    /// all'apertura, altrimenti incomprensibile per chi non è pratico.
    /// </param>
    private void ShowSaved(string path, string? message = null, bool mentionInternetZone = true)
    {
        var isFolder = Directory.Exists(path);
        _lastSavedFolder = isFolder ? path : Path.GetDirectoryName(path);
        _lastSavedFile = isFolder ? null : path;
        SaveInfo.Severity = InfoBarSeverity.Success;
        SaveInfo.Title = "Salvato";
        var text = message ?? $"\"{Path.GetFileName(path)}\" è nella cartella {_lastSavedFolder}.";
        if (mentionInternetZone)
        {
            text += "\n\nSe aprendolo Windows avvisa che il file viene da Internet, è normale: ti è arrivato per email.";
        }

        SaveInfo.Message = text;
        SaveInfoOpenFolder.Visibility = _lastSavedFolder is null ? Visibility.Collapsed : Visibility.Visible;
        // Con più allegati si apre la cartella, senza un file selezionato: il nome lo dice.
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(SaveInfoOpenFolder, _lastSavedFile is null
            ? "Apri la cartella dove sono stati salvati i file"
            : "Apri la cartella dove è stato salvato il file, con il file selezionato");
        SaveInfo.IsOpen = true;
        UpdateInfoRow();

        // L'invito al sostegno si mostra dopo un salvataggio riuscito
        // (qualsiasi pulsante "Salva"), sotto questa conferma: mai all'apertura.
        MaybeShowSupportStrip();
    }

    private void ShowSaveFailed()
    {
        SaveInfo.Severity = InfoBarSeverity.Error;
        SaveInfo.Title = "Non salvato";
        SaveInfo.Message = "Non è stato possibile salvare il file. Se esiste già ed è aperto in un altro " +
                           "programma, chiudilo e riprova, oppure scegli un'altra cartella.";
        SaveInfoOpenFolder.Visibility = Visibility.Collapsed;
        _lastSavedFile = null;
        SaveInfo.IsOpen = true;
        UpdateInfoRow();
    }

    private async void SaveInfoOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_lastSavedFolder is null)
        {
            return;
        }

        // Un file solo (PDF, documento, originale, un allegato): Esplora file si
        // apre con il file già selezionato. Più allegati: la loro cartella.
        await FileLocation.ShowAsync(_lastSavedFile ?? _lastSavedFolder);
    }

    private async void SaveOriginal_Click(object sender, RoutedEventArgs e)
    {
        if (_item is null)
        {
            return;
        }

        await SaveBytesAsync(
            _item.Document.OriginalContent,
            _item.DisplayName,
            _item.Document.OriginalExtension,
            "Documento",
            fromOutside: true);
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        ClosePreview();
    }

    private void ClosePreview()
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
            return;
        }

        if (App.MainWindow is MainWindow window)
        {
            window.NavigateTo("open");
        }
    }

    private async Task SaveBytesAsync(
        byte[] bytes, string displayName, string extension, string label, bool fromOutside)
    {
        if (bytes.Length == 0)
        {
            return;
        }

        try
        {
            var normalized = NormalizeExtension(extension);
            var baseName = AttachmentNaming.SanitizeFileName(Path.GetFileNameWithoutExtension(displayName));

            if (fromOutside &&
                !await SavedFileSafety.ConfirmIfDangerousAsync(XamlRoot, baseName + normalized))
            {
                return;
            }

            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = string.IsNullOrEmpty(baseName) ? "documento" : baseName
            };
            picker.FileTypeChoices.Add(label, new List<string> { normalized });

            var hwnd = WindowNative.GetWindowHandle(App.MainWindow);
            InitializeWithWindow.Initialize(picker, hwnd);

            StorageFile? file = await picker.PickSaveFileAsync();
            if (file is null)
            {
                return;
            }

            await FileIO.WriteBytesAsync(file, bytes);
            if (fromOutside)
            {
                SavedFileSafety.MarkAsFromInternet(file.Path);
            }

            ShowSaved(file.Path, mentionInternetZone: fromOutside);
        }
        catch
        {
            ShowSaveFailed();
        }
    }

    private void DeletePreviewFile()
    {
        var folder = _previewFolder;
        _previewFolder = null;

        try
        {
            if (_previewPath is not null)
            {
                File.Delete(_previewPath);
            }

            if (folder is not null && Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch
        {
            // Best effort: il viewer PDF potrebbe tenere ancora il file aperto.
            // Resta la pulizia all'avvio successivo.
        }
    }

    private static bool CanSavePdf(ResultItem item)
        => item.HasReadablePdf || item.Kind == FileKind.Pdf;

    private static string NormalizeExtension(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return ".bin";
        }

        return extension.StartsWith('.') ? extension : $".{extension}";
    }
}
