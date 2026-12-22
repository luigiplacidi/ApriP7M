using System.Collections.Concurrent;
using ApriP7M.App.Services;
using ApriP7M.Core;
using ApriP7M.Core.Batch;
using ApriP7M.Core.Invoice;
using ApriP7M.Core.Launch;
using ApriP7M.Core.Pdf;
using ApriP7M.Core.Support;
using ApriP7M.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using WinRT.Interop;

namespace ApriP7M.App.Views;

/// <summary>
/// Conversione in blocco: da una cartella di file firmati (fatture, contratti, atti...) a una cartella
/// di PDF leggibili. Tutto in locale, come il resto dell'app.
/// </summary>
public sealed partial class BatchPage : Page
{
    // Estensioni che ha senso dare in pasto al convertitore.
    private static readonly string[] SupportedExtensions = [".p7m", ".xml", ".pdf", ".zip", ".tsd", ".m7m"];

    private string? _sourceFolder;

    // File e cartelle trascinati tutti insieme (in alternativa a _sourceFolder).
    private List<string>? _droppedItems;
    private int _scanVersion;

    private string? _destinationFolder;

    // Dove vanno i risultati: nella cartella qui sopra (come sempre) oppure
    // accanto ai file originali. Si ricorda l'ultima scelta.
    private OutputLocation _location = OutputLocation.Folder;

    // Vero mentre si ripristinano le scelte salvate: non sono clic dell'utente
    // e non vanno salvate di nuovo né far ripartire la ricerca dei file.
    private bool _restoringChoices;

    private List<string> _files = [];

    // Cosa si è convertito, per il rapporto: la cartella scelta, il file o "N file scelti".
    private string _reportSourceLabel = "";
    private CancellationTokenSource? _cts;
    private BatchConversionResult? _lastResult;

    // Percorso dell'elenco per Excel creato nell'ultima conversione: se c'è,
    // "Apri l'Elenco fatture per Excel" apre direttamente questo file invece di
    // chiedere dove salvarne una copia.
    private string? _lastCsvPath;

    // Vero mentre una conversione è in corso: niente secondo avvio né cambi di
    // cartella a metà, altrimenti due lavori si pesterebbero i piedi.
    private bool _running;

    // File arrivati dal tasto destro durante una conversione: si aggiungono
    // quando finisce, mai persi in silenzio.
    private IReadOnlyList<string> _waitingPaths = [];

    // Vero se l'elenco a schermo è quello appena convertito (esito visibile):
    // altri file dal tasto destro fanno ricominciare con i nuovi.
    private bool _selectionIsLastConverted;

    // Vero se l'elenco a schermo è fatto dei file arrivati durante la
    // conversione appena finita: il suggerimento sotto "Converti" lo dice.
    private bool _waitingPathsArrived;

    // Cartella in cui ha scritto l'ultima conversione: se nel frattempo
    // l'utente sceglie un'altra destinazione, l'esito punta comunque a quella giusta.
    private string? _lastDestination;

    // Vero mentre la tendina degli stili si riempie: la selezione che cambia da
    // sola in quel momento non è una scelta dell'utente e non va salvata.
    private bool _fillingThemes;

    // Documenti contati nella selezione (uno ZIP vale quelli che contiene);
    // null mentre il conteggio è in corso.
    private int? _documentCount;
    private int _countVersion;

    // Vero durante il riconteggio che segue una conversione: i suggerimenti
    // intermedi ("Conteggio dei documenti…") non si leggono ad alta voce,
    // altrimenti coprono l'esito appena annunciato.
    private bool _quietRescan;

    private bool _initialized;

    // Dopo una conversione il suggerimento sotto "Converti" (già letto come
    // parte dell'esito) resta nascosto finché la selezione o la destinazione
    // non cambiano di nuovo: altrimenti ripeterebbe un consiglio superato
    // subito sotto il titolo appena annunciato.
    private bool _hideHintAfterConversion;

    // Con l'esito a schermo il pulsante in basso dice "Converti di nuovo": premerlo
    // rifà lo stesso giro. Appena l'utente cambia file, cartella o opzioni torna
    // "Converti", perché il prossimo giro è diverso (vedi UpdateConvertLabel).
    private bool _choicesChangedSinceResult;

    public BatchPage()
    {
        InitializeComponent();

        // La pagina resta in memoria: se l'utente va altrove durante una
        // conversione e poi torna, ritrova il lavoro in corso con il suo
        // avanzamento e il pulsante "Interrompi", invece di una pagina nuova
        // da cui potrebbe avviarne un secondo.
        NavigationCacheMode = NavigationCacheMode.Required;

        // Righe di pulsanti in colonna quando lo spazio non basta o il testo di
        // Windows è grande (≥150%): la pagina misura la sua larghezza reale.
        // Larghezze a testo normale: quattro pulsanti dell'esito ~900 più i margini
        // della pagina e dell'InfoBar; l'invito ~520.
        AdaptiveButtonRow.Attach(
            this,
            () => 1100,
            stack => ResultButtonsPanel.Orientation = stack ? Orientation.Vertical : Orientation.Horizontal);
        AdaptiveButtonRow.Attach(
            this,
            () => 560,
            stack => BatchSupportLinks.Orientation = stack ? Orientation.Vertical : Orientation.Horizontal);

        // Un solo pulsante colorato alla volta: con l'esito a schermo l'azione
        // principale è "Apri la cartella dei PDF", e "Converti" diventa normale.
        // Si segue la visibilità dell'esito, così vale per ogni via che lo mostra o lo nasconde.
        ResultPanel.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => UpdateConvertEmphasis());
    }

    private void UpdateConvertEmphasis()
    {
        var resultShown = ResultPanel.Visibility == Visibility.Visible;
        var key = resultShown ? "SecondaryActionButtonStyle" : "PrimaryActionButtonStyle";
        if (Application.Current.Resources.TryGetValue(key, out var style) && style is Style s)
        {
            ConvertButton.Style = s;
        }

        // Esito nuovo: le scelte sono ancora quelle appena convertite.
        if (resultShown)
        {
            _choicesChangedSinceResult = false;
        }

        UpdateConvertLabel();
    }

    /// <summary>
    /// "Converti di nuovo" mentre l'esito è a schermo e nulla è cambiato: chi
    /// lo vede capisce che rifarebbe lo stesso lavoro e non lo ripreme per
    /// sbaglio. "Converti" appena cambia qualcosa o con "Converti altri
    /// documenti". Il nome per l'Assistente vocale comincia con il testo visibile.
    /// </summary>
    private void UpdateConvertLabel()
    {
        var again = ResultPanel.Visibility == Visibility.Visible && !_choicesChangedSinceResult;
        ConvertButton.Content = again ? "Converti di nuovo" : "Converti";
        AutomationProperties.SetName(ConvertButton,
            again ? "Converti di nuovo i documenti in PDF" : "Converti i documenti in PDF");
    }

    /// <summary>L'utente ha cambiato file, cartella o un'opzione: il prossimo giro è diverso.</summary>
    private void MarkChoicesChanged()
    {
        if (_choicesChangedSinceResult || ConvertButton is null || ResultPanel is null)
        {
            return;
        }

        _choicesChangedSinceResult = true;
        UpdateConvertLabel();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (!_initialized)
        {
            _initialized = true;
            FillThemes();
            InitNaming();
            InitDestination();
        }
        else if (!_running)
        {
            // Si torna sulla pagina: il tema può essere cambiato altrove
            // (Impostazioni), e i file nella cartella pure.
            FillThemes();
            ScanFiles();
        }

        // File trascinati in Home tutti insieme: arrivano già scelti.
        if (e.Parameter is IReadOnlyList<string> paths && paths.Count > 0)
        {
            if (_running)
            {
                await ShowMessageAsync("Conversione in corso",
                    "Una conversione è ancora in corso. Quando finisce, trascina di nuovo qui i nuovi file.");
            }
            else
            {
                UsePaths(paths);
            }
        }

        UpdateNamingPreview();
        UpdateConvertButton();
    }

    private async void PickSource_Click(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            return; // a lavoro in corso le cartelle non si cambiano
        }

        var folder = await PickFolderAsync();
        if (folder is null)
        {
            return;
        }

        _sourceFolder = folder.Path;
        _droppedItems = null;
        _hideHintAfterConversion = false;
        _selectionIsLastConverted = false;
        _waitingPathsArrived = false;
        MarkChoicesChanged();
        ScanFiles();
    }

    /// <summary>
    /// File scelti uno per uno, anche uno ZIP scaricato dall'Agenzia delle
    /// Entrate: il selettore di cartelle non li mostra.
    /// </summary>
    private async void PickFiles_Click(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            return;
        }

        try
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.Downloads };
            foreach (var extension in new[] { ".zip", ".p7m", ".xml", ".pdf", ".tsd", ".m7m" })
            {
                picker.FileTypeFilter.Add(extension);
            }
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindow));

            var files = await picker.PickMultipleFilesAsync();
            if (files is { Count: > 0 })
            {
                UsePaths(files.Select(f => f.Path).ToList());
            }
        }
        catch
        {
            // Il selettore di file può fallire: niente crash, si può riprovare.
        }
    }

    private async void PickDestination_Click(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            return; // a lavoro in corso le cartelle non si cambiano
        }

        var folder = await PickFolderAsync();
        if (folder is null)
        {
            return;
        }

        SetDestination(folder.Path);
        App.Settings.BatchDestinationFolder = folder.Path;
        App.SaveSettings();
    }

    /// <summary>
    /// Cartella predefinita per i PDF: chi non sa cos'è una cartella non deve
    /// sceglierne una per forza. È "Apri P7M - PDF" dentro Documenti, creata
    /// quando serve; si ricorda l'ultima scelta.
    /// </summary>
    private void InitDestination()
    {
        if (_destinationFolder is not null)
        {
            return;
        }

        // Prima le scelte "accanto ai file" e "anche il documento originale",
        // poi la cartella: la ricerca dei file tiene conto di dove vanno i PDF.
        _restoringChoices = true;
        try
        {
            _location = App.Settings.BatchOutputLocation == (int)OutputLocation.NextToOriginals
                ? OutputLocation.NextToOriginals
                : OutputLocation.Folder;
            (_location == OutputLocation.NextToOriginals ? NextToChoice : FolderChoice).IsChecked = true;
            AlsoSaveOriginalOption.IsChecked = App.Settings.BatchAlsoSaveOriginal;
        }
        finally
        {
            _restoringChoices = false;
        }
        ApplyLocation();

        var saved = App.Settings.BatchDestinationFolder;
        SetDestination(!string.IsNullOrWhiteSpace(saved)
            ? saved
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Apri P7M - PDF"));
    }

    private void SetDestination(string folder)
    {
        _destinationFolder = folder;
        _hideHintAfterConversion = false;
        MarkChoicesChanged();
        FolderChoiceText.Text = $"In una cartella: {FriendlyFolder(folder)}";
        AutomationProperties.SetName(FolderChoice, FolderChoiceText.Text);

        // I PDF già in questa cartella non vanno ripresi come file da convertire.
        ScanFiles();
        UpdateConvertButton();
    }

    /// <summary>
    /// "In una cartella" o "Accanto ai file originali": si ricorda la scelta e
    /// si rifà la ricerca dei file (con "accanto" i PDF normali non servono:
    /// sono già PDF al loro posto).
    /// </summary>
    private void Location_Changed(object sender, RoutedEventArgs e)
    {
        // Durante InitializeComponent (IsChecked="True" nel XAML) la pagina non
        // è ancora pronta, e la scelta salvata non va sovrascritta: la
        // ripristina InitDestination.
        if (!_initialized || PickDestinationButton is null || IncludePlainPdfs is null || NextToChoice is null)
        {
            return;
        }

        _location = NextToChoice.IsChecked == true ? OutputLocation.NextToOriginals : OutputLocation.Folder;
        ApplyLocation();

        if (_restoringChoices)
        {
            return;
        }

        App.Settings.BatchOutputLocation = (int)_location;
        App.SaveSettings();

        if (!_running)
        {
            _hideHintAfterConversion = false;
            MarkChoicesChanged();
            ScanFiles();
            UpdateConvertButton();
        }
    }

    /// <summary>
    /// "Scegli un'altra cartella" vale solo per "In una cartella"; i PDF normali
    /// si possono includere solo lì (accanto a sé stessi non c'è niente da copiare).
    /// Con "Accanto ai file originali" spariscono invece di restare grigi: un
    /// pulsante spento, per chi non è pratico, sembra rotto.
    /// </summary>
    private void ApplyLocation()
    {
        var inFolder = _location == OutputLocation.Folder;
        PickDestinationButton.Visibility = inFolder ? Visibility.Visible : Visibility.Collapsed;
        IncludePlainPdfs.Visibility = inFolder ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AlsoSaveOriginal_Changed(object sender, RoutedEventArgs e)
    {
        if (_restoringChoices || !_initialized)
        {
            return;
        }

        App.Settings.BatchAlsoSaveOriginal = AlsoSaveOriginalOption.IsChecked == true;
        App.SaveSettings();
        MarkChoicesChanged();
    }

    /// <summary>
    /// Percorso "leggibile" di una cartella: come al punto 2 ("Documenti ›
    /// Apri P7M - PDF") invece del percorso completo con le barre, usato anche
    /// nell'esito per dire dove sono finiti i PDF.
    /// </summary>
    private static string FriendlyFolder(string folder)
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return folder.StartsWith(documents, StringComparison.OrdinalIgnoreCase)
            ? "Documenti" + folder[documents.Length..].Replace("\\", " › ")
            : folder;
    }

    private void Rescan_Changed(object sender, RoutedEventArgs e)
    {
        if (!_running)
        {
            _hideHintAfterConversion = false;
            MarkChoicesChanged();
            ScanFiles();
        }
    }

    // Con "converti di nuovo" acceso si rifanno anche i documenti già convertiti:
    // la riga sotto "Converti" lo dice.
    private void Reconvert_Changed(object sender, RoutedEventArgs e)
    {
        if (ConvertButton is not null)
        {
            MarkChoicesChanged();
            UpdateConvertButton();
        }
    }

    // Schema che equivale a "tieni il nome originale": è lo schema predefinito.
    private const string OriginalNamePattern = "{nome}";

    // Le parti che si possono mettere nel nome, con parole normali: l'utente
    // sceglie da un elenco e non vede mai la sintassi con le graffe.
    private static readonly (string Label, string Token)[] NameParts =
    [
        ("(niente)", ""),
        ("Nome del file originale", "{nome}"),
        ("Data della fattura: 2026-01-15 (solo fatture)", "{data}"),
        ("Data della fattura: 15-01-2026 (solo fatture)", "{data-it}"),
        ("Anno della fattura (solo fatture)", "{anno}"),
        ("Mese della fattura (solo fatture)", "{mese}"),
        ("Data di oggi: 2026-01-15", "{oggi}"),
        ("Data di oggi: 15-01-2026", "{oggi-it}"),
        ("Fornitore (solo fatture)", "{fornitore}"),
        ("Numero della fattura (solo fatture)", "{numero}"),
        ("Partita IVA del fornitore (solo fatture)", "{piva}"),
        ("Tipo di documento (solo fatture)", "{tipo}"),
        ("Numero progressivo: 001, 002, 003…", "{n}"),
        ("Nome della cartella di partenza", "{cartella}"),
        ("Chi ha firmato", "{firmatario}"),
        ("Data della firma: 2026-01-15", "{data-firma}")
    ];

    private string _currentPattern = OriginalNamePattern;
    private bool _updatingNaming;

    private ComboBox[] PartBoxes => [Part1Box, Part2Box, Part3Box, Part4Box];

    /// <summary>Prepara le tendine e ripristina lo schema usato l'ultima volta.</summary>
    private void InitNaming()
    {
        _updatingNaming = true;

        NamingBox.Items.Clear();
        NamingBox.Items.Add(new ComboBoxItem { Content = "Mantieni il nome originale", Tag = OriginalNamePattern });
        foreach (var (name, pattern) in FileNamePattern.Presets)
        {
            NamingBox.Items.Add(new ComboBoxItem { Content = name, Tag = pattern });
        }
        NamingBox.Items.Add(new ComboBoxItem { Content = "Personalizzato: lo scelgo io", Tag = null });

        foreach (var box in PartBoxes)
        {
            box.Items.Clear();
            foreach (var (label, token) in NameParts)
            {
                box.Items.Add(new ComboBoxItem { Content = label, Tag = token });
            }
        }

        _updatingNaming = false;

        // Senza scelta salvata si parte dallo schema più utile: data, fornitore, numero.
        var saved = App.Settings.BatchNamingPattern;
        var initial = !string.IsNullOrWhiteSpace(saved)
            ? saved
            : FileNamePattern.Presets[0].Pattern;
        SetPattern(initial);
    }

    /// <summary>Applica uno schema: aggiorna tendina, parti personalizzate ed esempio.</summary>
    private void SetPattern(string pattern)
    {
        _currentPattern = pattern;

        _updatingNaming = true;
        var isPreset = SelectMatchingPreset(pattern);
        LoadParts(pattern);
        PatternPanel.Visibility = isPreset ? Visibility.Collapsed : Visibility.Visible;
        _updatingNaming = false;

        UpdateNamingPreview();
    }

    /// <summary>Seleziona lo schema pronto corrispondente; false se è personalizzato.</summary>
    private bool SelectMatchingPreset(string pattern)
    {
        for (var i = 0; i < NamingBox.Items.Count; i++)
        {
            if (NamingBox.Items[i] is ComboBoxItem { Tag: string tag } &&
                string.Equals(tag, pattern.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                NamingBox.SelectedIndex = i;
                return true;
            }
        }

        NamingBox.SelectedIndex = NamingBox.Items.Count - 1; // Personalizzato
        return false;
    }

    private void Naming_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingNaming || PatternPanel is null)
        {
            return;
        }

        MarkChoicesChanged();
        if (NamingBox.SelectedItem is ComboBoxItem { Tag: string pattern })
        {
            SetPattern(pattern);
            SaveNamingChoice();
        }
        else
        {
            // "Personalizzato": si parte dallo schema attuale, già scomposto nelle tendine.
            _updatingNaming = true;
            LoadParts(_currentPattern);
            _updatingNaming = false;
            PatternPanel.Visibility = Visibility.Visible;
            UpdateNamingPreview();
        }
    }

    private void NamePart_Changed(object sender, object e)
    {
        // Le tendine contano solo quando il pannello "Personalizzato" è aperto.
        // Il TextChanged di WinUI arriva in ritardo: può scattare dopo un
        // caricamento, quando il flag è già tornato falso. Se la composizione non
        // cambia nulla, non c'è niente da salvare.
        if (_updatingNaming || PatternPanel is null || PatternPanel.Visibility != Visibility.Visible)
        {
            return;
        }

        var composed = ComposeFromParts();
        if (string.Equals(composed, _currentPattern, StringComparison.Ordinal))
        {
            return;
        }

        // Dal pannello personalizzato si resta su "Personalizzato", anche se per
        // caso la combinazione coincide con uno schema pronto.
        _currentPattern = composed;
        MarkChoicesChanged();
        SaveNamingChoice();
        UpdateNamingPreview();
    }

    private void SaveNamingChoice()
    {
        App.Settings.BatchNamingPattern = _currentPattern;
        App.SaveSettings();
    }

    /// <summary>Costruisce lo schema dalle tendine: testo iniziale + parti + separatore.</summary>
    private string ComposeFromParts()
    {
        var separator = SeparatorBox.SelectedItem is ComboBoxItem { Tag: string s } ? s : "_";

        var pieces = new List<string>();

        // Il testo libero non può contenere graffe: niente sorprese per chi lo scrive.
        // Via anche i separatori in coda ("Studio_" darebbe "Studio__...").
        var prefix = (PrefixBox.Text ?? string.Empty).Replace("{", "").Replace("}", "")
            .Trim().TrimEnd('_', '-', ' ', '.');
        if (prefix.Length > 0)
        {
            pieces.Add(prefix);
        }

        foreach (var box in PartBoxes)
        {
            if (box.SelectedItem is ComboBoxItem { Tag: string token } && token.Length > 0)
            {
                pieces.Add(token);
            }
        }

        return pieces.Count == 0 ? OriginalNamePattern : string.Join(separator, pieces);
    }

    /// <summary>Scompone uno schema nelle tendine (testo iniziale, parti, separatore).</summary>
    private void LoadParts(string pattern)
    {
        var tokens = new List<string>();
        var firstTokenAt = -1;
        var separator = "_";

        var i = 0;
        while (i < pattern.Length)
        {
            var open = pattern.IndexOf('{', i);
            if (open < 0)
            {
                break;
            }

            var close = pattern.IndexOf('}', open + 1);
            if (close < 0)
            {
                break;
            }

            if (firstTokenAt < 0)
            {
                firstTokenAt = open;
            }
            else if (tokens.Count == 1 && open > i)
            {
                // Il segno tra la prima e la seconda parte decide il separatore.
                var between = pattern[i..open];
                separator = between.Contains(" - ") ? " - " : between.Contains(' ') ? " " : between.Contains('-') ? "-" : "_";
            }

            tokens.Add(pattern[open..(close + 1)].ToLowerInvariant());
            i = close + 1;
        }

        if (firstTokenAt < 0)
        {
            // Schema senza parti (solo testo, es. "Studio Bianchi"): tutto nel testo iniziale.
            PrefixBox.Text = pattern.Trim();
        }
        else if (firstTokenAt > 0)
        {
            var before = pattern[..firstTokenAt];

            // Il segno tra il testo iniziale e la prima parte vale come separatore
            // (con una sola parte non ce n'è un altro da cui ricavarlo).
            var last = before[^1];
            if (tokens.Count < 2 && last is '_' or '-' or ' ')
            {
                separator = last.ToString();
            }

            PrefixBox.Text = before.Trim().TrimEnd('_', '-', ' ', '.');
        }
        else
        {
            PrefixBox.Text = string.Empty;
        }

        for (var p = 0; p < PartBoxes.Length; p++)
        {
            var token = p < tokens.Count ? tokens[p] : "";
            var index = Array.FindIndex(NameParts, part => part.Token == token);
            PartBoxes[p].SelectedIndex = index < 0 ? 0 : index;
        }

        for (var s = 0; s < SeparatorBox.Items.Count; s++)
        {
            if (SeparatorBox.Items[s] is ComboBoxItem { Tag: string tag } && tag == separator)
            {
                SeparatorBox.SelectedIndex = s;
                break;
            }
        }
    }

    /// <summary>
    /// Mostra subito come verranno chiamati i file, su una fattura e su un
    /// documento qualsiasi.
    /// </summary>
    private void UpdateNamingPreview()
    {
        if (PreviewInvoice is null)
        {
            return;
        }

        var sample = new ApriP7M.Core.Invoice.InvoiceSummary
        {
            Date = "2026-01-15",
            SupplierName = "Acme S.r.l.",
            SupplierVatNumber = "IT01234567890",
            Number = "2026/001",
            DocumentType = "TD01"
        };
        const string sampleFolder = @"C:\Documenti\Gennaio";

        var sampleSignature = new ApriP7M.Core.Signatures.SignatureInfo(
            1, "Mario Rossi", null, null, null, null, new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc),
            ApriP7M.Core.Signatures.SignatureIntegrity.Intact, true, null, "Mario", "Rossi");
        PreviewInvoice.Text = "Una fattura:  " +
            FileNamePattern.Build(_currentPattern, sample, "IT01234567890_00001.xml.p7m", 1, DateTime.Today, sampleFolder,
                [sampleSignature]);
        PreviewOther.Text = "Un altro documento (es. un contratto firmato):  " +
            FileNamePattern.Build(_currentPattern, null, "contratto-rossi.pdf.p7m", 2, DateTime.Today, sampleFolder,
                [sampleSignature]);
    }

    /// <summary>
    /// Riempie la tendina degli stili. Durante il riempimento la selezione
    /// cambia da sola: non è una scelta dell'utente e non deve sovrascrivere
    /// quella salvata.
    /// </summary>
    private void FillThemes()
    {
        _fillingThemes = true;
        try
        {
            InvoiceThemePicker.Fill(BatchThemeCombo);
        }
        finally
        {
            _fillingThemes = false;
        }
    }

    private void BatchTheme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingThemes || BatchThemeCombo.SelectedItem is null || BatchThemeNote is null)
        {
            return;
        }

        InvoiceThemePicker.Apply(InvoiceThemePicker.SelectedId(BatchThemeCombo));
        MarkChoicesChanged();
    }

    private async void PreviewTheme_Click(object sender, RoutedEventArgs e)
    {
        if (!await InvoiceThemePicker.PreviewAsync(InvoiceThemePicker.SelectedId(BatchThemeCombo)))
        {
            await SettingsPage.ShowPreviewFailedAsync(XamlRoot);
        }
    }

    /// <summary>Stile scelto per il PDF delle fatture.</summary>
    private InvoiceTheme ResolveTheme()
        => InvoiceTheme.FromId(InvoiceThemePicker.SelectedId(BatchThemeCombo));

    /// <summary>Schema del nome scelto in "Altre opzioni".</summary>
    private BatchNamingScheme ResolveNaming()
    {
        var pattern = _currentPattern.Trim();
        var isOriginal = pattern.Length == 0
            || string.Equals(pattern, OriginalNamePattern, StringComparison.OrdinalIgnoreCase);

        return isOriginal ? BatchNamingScheme.OriginalName : BatchNamingScheme.Custom;
    }

    /// <summary>
    /// Cerca i file convertibili nella cartella scelta o fra quelli trascinati.
    /// Lavora in sottofondo: su Documenti o su un disco di rete la ricerca può
    /// durare, e la finestra non deve bloccarsi.
    /// </summary>
    private async void ScanFiles(bool afterConversion = false)
    {
        _quietRescan = afterConversion;

        IReadOnlyList<string> roots = _sourceFolder is not null
            ? [_sourceFolder]
            : _droppedItems is { Count: > 0 } dropped ? dropped : [];

        if (roots.Count == 0)
        {
            _quietRescan = false;
            return;
        }

        SourceOptions.Visibility = Visibility.Visible;

        var version = ++_scanVersion;
        var recurse = IncludeSubfolders.IsChecked == true;
        var includePlainPdfs = IncludePlainPdfs.IsChecked == true;
        var destination = _destinationFolder;
        var location = _location;

        SourceText.Text = "Ricerca dei file in corso…";
        _files = [];
        FilesChanged();

        List<string> found;
        var failed = false;
        try
        {
            found = await Task.Run(() => CollectFiles(roots, recurse, includePlainPdfs, destination, location));
        }
        catch
        {
            found = [];
            failed = true;
        }

        // Nel frattempo l'utente ha scelto altro: questo risultato è vecchio.
        if (version != _scanVersion)
        {
            return;
        }

        _files = found;
        var where = _sourceFolder ?? (roots.Count == 1 ? roots[0] : $"{roots.Count} elementi scelti");
        SourceText.Text = failed
            ? "Non è stato possibile leggere questa cartella. Provane un'altra."
            : _files.Count switch
            {
                0 => $"{where}\nNessun file da convertire qui (si cercano fatture elettroniche, file .p7m e archivi .zip" +
                     (includePlainPdfs ? " e PDF" : "") + ").",
                1 => $"{where}\n1 file trovato.",
                _ => $"{where}\n{_files.Count} file trovati."
            };

        FilesChanged();
    }

    /// <summary>
    /// Elenco dei file da convertire. Regole:
    /// <list type="bullet">
    /// <item>le cartelle collegate (junction, collegamenti simbolici) non si
    /// seguono: potrebbero portare fuori dalla cartella scelta o in un giro
    /// senza fine;</item>
    /// <item>i PDF che stanno già nella cartella dei risultati non si
    /// riprendono (sarebbero i PDF prodotti prima); gli altri file sì, così
    /// partenza e destinazione possono coincidere. Con "accanto ai file
    /// originali" la cartella dei risultati è quella di ogni file: i PDF
    /// normali sono già al loro posto;</item>
    /// <item>i metadati del Sistema di Interscambio e gli XML che non sono
    /// fatture non sono documenti;</item>
    /// <item>i PDF normali (non firmati) solo se richiesti: in una cartella come
    /// Download sono bollette e manuali, non documenti da convertire.</item>
    /// </list>
    /// </summary>
    private static List<string> CollectFiles(
        IReadOnlyList<string> roots, bool recurse, bool includePlainPdfs, string? destination, OutputLocation location)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = recurse,
            MaxRecursionDepth = 16,
            IgnoreInaccessible = true,
            AttributesToSkip = System.IO.FileAttributes.System | System.IO.FileAttributes.ReparsePoint
        };

        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            IEnumerable<string> candidates = Directory.Exists(root)
                ? Directory.EnumerateFiles(root, "*", options)
                : File.Exists(root) ? [root] : [];

            foreach (var file in candidates)
            {
                var extension = Path.GetExtension(file);
                if (!SupportedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!includePlainPdfs && extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var resultsFolder = OutputPlacement.FolderFor(location, destination ?? string.Empty, file, fromArchive: false);
                if (!string.IsNullOrWhiteSpace(resultsFolder) && BatchConverter.IsInDestination(file, resultsFolder))
                {
                    continue;
                }

                if (SdiFiles.IsIgnorableFile(file))
                {
                    continue;
                }

                // Trovato cercando in una cartella, un file scritto da Apri P7M
                // (per esempio l'XML originale salvato accanto al PDF) è un
                // risultato, non un documento nuovo: non gonfia il conteggio.
                // Scelto o trascinato da solo invece si prende com'è.
                if (!string.Equals(file, root, StringComparison.OrdinalIgnoreCase) && BatchHistory.WasWrittenByApp(file))
                {
                    continue;
                }

                result.Add(file);
            }
        }

        return result.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Dopo ogni cambio di file: riconta i documenti (in sottofondo, uno ZIP
    /// può contenerne molti) e aggiorna avviso e pulsante.
    /// </summary>
    private async void FilesChanged()
    {
        var version = ++_countVersion;
        var files = _files.ToList();

        _documentCount = files.Count == 0 ? 0 : null;
        UpdateConvertButton();

        if (files.Count == 0)
        {
            _quietRescan = false;
            return;
        }

        int count;
        try
        {
            count = await Task.Run(() => BatchDocumentCounter.Count(files));
        }
        catch
        {
            count = files.Count;
        }

        // Nel frattempo l'utente ha scelto altri file: questo conteggio è vecchio.
        if (version != _countVersion)
        {
            return;
        }

        _documentCount = count;
        UpdateConvertButton();
        _quietRescan = false;
    }

    /// <summary>
    /// Si può convertire: file scelti e contati, destinazione pronta, nessun
    /// lavoro in corso.
    /// </summary>
    private bool CanConvert
        => !_running
           && _files.Count > 0
           && _documentCount is not null
           && HasDestination;

    // Con "accanto ai file originali" non c'è una cartella da scegliere.
    private bool HasDestination
        => _location == OutputLocation.NextToOriginals || !string.IsNullOrWhiteSpace(_destinationFolder);

    // Ultimo testo letto dall'Assistente vocale: si ripete solo se cambia.
    private string? _lastAnnouncedHint;

    /// <summary>
    /// Abilita "Converti" e spiega SEMPRE cosa manca quando non è premibile:
    /// un pulsante spento e muto fa credere che l'app sia rotta.
    /// </summary>
    private void UpdateConvertButton()
    {
        var hasFiles = _files.Count > 0;
        var hasDestination = HasDestination;
        var counting = hasFiles && _documentCount is null;

        ConvertButton.IsEnabled = CanConvert;

        // Appena finita una conversione il suggerimento resta nascosto (lo dice
        // già l'esito appena sopra); riappare alla prima selezione o cambio di
        // destinazione successivo.
        ConvertHint.Visibility = _hideHintAfterConversion ? Visibility.Collapsed : Visibility.Visible;

        ConvertHint.Text = (hasFiles, hasDestination) switch
        {
            (false, false) => "Per iniziare: scegli dove sono i file (punto 1) e dove salvare i PDF (punto 2).",
            (false, true) => "Manca il punto 1: scegli la cartella con i file, o trascinali qui.",
            (true, false) => "Manca il punto 2: scegli dove salvare i PDF.",
            _ when counting => "Conteggio dei documenti in corso…",
            // File arrivati dal tasto destro durante la conversione appena finita.
            _ when _waitingPathsArrived => "Sono arrivati altri file: premi «Converti» per convertirli.",
            _ => _documentCount == 1
                ? "Tutto pronto: premi Converti."
                : $"Tutto pronto: premi Converti per {ItalianCountText.Plural(_documentCount!.Value, "documenti")}."
        };

        // Dove andranno i PDF, senza dover scorrere fino al punto 2 (con lo
        // schermo piccolo o il testo grande il punto 2 resta fuori vista).
        var where = hasDestination
            ? BatchDestinationText.Describe(
                _location,
                _destinationFolder is null ? null : BatchDestinationText.ShortFolderName(
                    _destinationFolder, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
                CsvOption.IsChecked == true)
            : null;
        if (where is not null)
        {
            ConvertHint.Text += " " + where;
        }

        // Il motivo è anche nella descrizione del pulsante: chi usa l'Assistente
        // vocale lo sente arrivando su "Converti", anche quando è spento.
        AutomationProperties.SetHelpText(ConvertButton, ConvertHint.Text);

        if (!string.Equals(_lastAnnouncedHint, ConvertHint.Text, StringComparison.Ordinal))
        {
            _lastAnnouncedHint = ConvertHint.Text;
            if (!_quietRescan && !_hideHintAfterConversion)
            {
                Announce(ConvertHint);
            }
        }
    }

    /// <summary>
    /// La riga sotto "Converti" dice anche se ci sarà l'elenco per Excel: si
    /// aggiorna senza annunciarla, l'Assistente vocale ha appena detto la casella.
    /// </summary>
    private void CsvOption_Changed(object sender, RoutedEventArgs e)
    {
        if (ConvertHint is null || ConvertButton is null)
        {
            return;
        }

        MarkChoicesChanged();
        var wasQuiet = _quietRescan;
        _quietRescan = true;
        try
        {
            UpdateConvertButton();
        }
        finally
        {
            _quietRescan = wasQuiet;
        }
    }

    private void Page_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Rilascia qui i file o la cartella da convertire";
        e.DragUIOverride.IsCaptionVisible = true;
        e.DragUIOverride.IsGlyphVisible = true;
    }

    // Bordo tratteggiato color accento e "Rilascia qui": stessa evidenziazione
    // della Home, così si capisce dove lasciare i file anche qui.
    private void Page_DragEnter(object sender, DragEventArgs e) => SetPageDropHighlight(true);

    private void Page_DragLeave(object sender, DragEventArgs e) => SetPageDropHighlight(false);

    private void SetPageDropHighlight(bool visible)
    {
        var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        PageDropHighlight.Visibility = visibility;
        PageDropLabel.Visibility = visibility;
    }

    private async void Page_Drop(object sender, DragEventArgs e)
    {
        SetPageDropHighlight(false);

        if (_running)
        {
            return; // a lavoro in corso le cartelle non si cambiano
        }

        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            UsePaths(items.Select(i => i.Path).ToList());
        }
        catch
        {
            SourceText.Text = "Non è stato possibile leggere gli elementi trascinati.";
        }
        finally
        {
            deferral.Complete();
        }
    }

    /// <summary>
    /// File o cartelle arrivati da un trascinamento (qui o in Home). Una
    /// cartella vale come "Scegli la cartella dei file"; i file sciolti si
    /// usano così come sono.
    /// </summary>
    private void UsePaths(IReadOnlyList<string> paths)
    {
        _hideHintAfterConversion = false;
        MarkChoicesChanged();
        _selectionIsLastConverted = false;
        _waitingPathsArrived = false;
        var existing = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();

        // Una sola cartella: come "Scegli la cartella dei file". Altrimenti si
        // tengono TUTTI gli elementi trascinati, file e cartelle insieme: prima
        // bastava una cartella nel mucchio e gli altri sparivano senza avviso.
        if (existing.Count == 1 && Directory.Exists(existing[0]))
        {
            _sourceFolder = existing[0];
            _droppedItems = null;
        }
        else
        {
            _sourceFolder = null;
            _droppedItems = existing;
        }

        ScanFiles();
    }

    /// <summary>
    /// Altri file o cartelle dal tasto destro di Esplora file ("Converti in PDF
    /// con Apri P7M") mentre la pagina è già aperta: si aggiungono a quelli in
    /// elenco, senza doppioni. Se l'elenco mostrato è quello appena convertito
    /// si ricomincia con i nuovi, come dopo "Converti altri documenti". La
    /// conversione non parte da sola: l'utente vede l'elenco e preme "Converti".
    /// </summary>
    public async void AddPaths(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        if (_running)
        {
            // Una conversione a metà non si tocca: i nuovi file aspettano e
            // si aggiungono quando finisce (SetRunning(false)). Si mettono da
            // parte prima del messaggio: anche se il messaggio non si può
            // mostrare, non si perdono.
            _waitingPaths = ConvertRequestCollector.Merge(_waitingPaths, paths);
            await ShowMessageAsync("Conversione in corso",
                "Questi file si aggiungono all'elenco quando finisce la conversione in corso.");
            return;
        }

        IReadOnlyList<string> current = _selectionIsLastConverted
            ? []
            : _sourceFolder is not null ? [_sourceFolder] : _droppedItems ?? [];

        if (current.Count == 0)
        {
            HidePreviousResult();
        }

        UsePaths(ConvertRequestCollector.Merge(current, paths));
    }

    /// <summary>
    /// A conversione finita, i file arrivati dal tasto destro nel frattempo
    /// diventano il prossimo elenco: l'esito di prima sparisce (altrimenti
    /// sembrerebbe riferito ai file nuovi) e una riga dice di premere
    /// "Converti". Se la conversione non è arrivata a un esito (errore),
    /// l'elenco di prima resta e i nuovi si aggiungono.
    /// </summary>
    private void TakeWaitingPaths()
    {
        if (_waitingPaths.Count == 0)
        {
            return;
        }

        var waiting = _waitingPaths;
        _waitingPaths = [];

        var startOver = _selectionIsLastConverted;
        IReadOnlyList<string> current = startOver
            ? []
            : _sourceFolder is not null ? [_sourceFolder] : _droppedItems ?? [];

        if (startOver)
        {
            HidePreviousResult();
        }

        UsePaths(ConvertRequestCollector.Merge(current, waiting));

        // Dopo UsePaths, che azzera il segnale: il suggerimento sotto
        // "Converti" dice che sono arrivati altri file.
        _waitingPathsArrived = startOver;
        UpdateConvertButton();

        if (startOver)
        {
            // Il pulsante che aveva il focus (nell'esito) è sparito: si riparte
            // dall'inizio della pagina, come con "Converti altri documenti".
            PickSourceButton.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>Via l'esito della conversione precedente: si ricomincia con un elenco nuovo.</summary>
    private void HidePreviousResult()
    {
        ResultPanel.Visibility = Visibility.Collapsed;
        BatchSupportStrip.Visibility = Visibility.Collapsed;
        _lastCsvPath = null;
    }

    private async void Convert_Click(object sender, RoutedEventArgs e)
    {
        if (!CanConvert || _destinationFolder is null)
        {
            return;
        }

        // Con il mouse il pulsante ha il focus "da puntatore": lo si ricorda per
        // portare il focus sull'esito senza il rettangolo (vedi BringResultIntoView).
        _convertPressedWithPointer = ConvertButton.FocusState == FocusState.Pointer;

        // Fotografia delle scelte: se durante il lavoro cambiasse qualcosa nella
        // pagina, questa conversione resta coerente con ciò che si è premuto.
        var destination = _destinationFolder;
        var location = _location;
        var alsoSaveOriginal = AlsoSaveOriginalOption.IsChecked == true;
        var files = _files.ToList();
        var reconvert = ReconvertOption.IsChecked == true;
        _reportSourceLabel = _sourceFolder ?? (files.Count == 1 ? files[0] : $"{files.Count} file scelti");

        var sourceFolder = _sourceFolder;

        // "Sostituisci" non si può annullare: si chiede conferma, in chiaro.
        if (ConflictBox.SelectedIndex == 1 && !await ConfirmOverwriteAsync())
        {
            return;
        }

        // Da qui in poi la pagina è "occupata": niente secondo clic su Converti.
        SetRunning(true);

        // File presenti ora in ogni cartella dei risultati, letti una volta per
        // cartella la prima volta che serve: un documento "già fatto" il cui
        // PDF è stato cancellato va rifatto, non saltato per sempre. Con "In
        // una cartella" la si legge subito, come sempre.
        var existingNames = new ConcurrentDictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        if (location == OutputLocation.Folder)
        {
            existingNames[destination] = await Task.Run(() => BatchHistory.ExistingNames(destination));
        }

        var options = new BatchConversionOptions
        {
            DestinationFolder = destination,
            Location = location,
            AlsoSaveOriginal = alsoSaveOriginal,
            NamingScheme = ResolveNaming(),
            NamingPattern = _currentPattern,
            OnFileExists = ConflictBox.SelectedIndex switch
            {
                1 => FileConflictPolicy.Overwrite,
                2 => FileConflictPolicy.Skip,
                _ => FileConflictPolicy.RenameUnique
            },
            // I documenti già convertiti nella loro cartella dei PDF si
            // saltano, così ripetendo non si creano doppioni, a meno di
            // chiedere di rifarli. Vale sia per la chiave del file sia per
            // l'identità della fattura: uno ZIP riscaricato o una cartella
            // copiata non rifanno i PDF.
            IsAlreadyConverted = reconvert
                ? null
                : (folder, key) => BatchHistory.IsConverted(folder, key,
                    existingNames.GetOrAdd(folder, BatchHistory.ExistingNames)),

            // Ogni PDF scritto si ricorda subito, nella cartella in cui è
            // stato scritto, non solo a fine lavoro: se l'utente interrompe a
            // metà, i documenti già fatti non vengono riconvertiti la volta
            // dopo (Remember è protetto da lock, sicuro da questo thread di sottofondo).
            // Prima ancora, i file arrivati dal mittente (PDF estratti da un
            // .p7m o da uno ZIP, documenti salvati com'è, originali estratti)
            // prendono subito l'avviso di provenienza di Windows, come un
            // allegato di posta: anche se la finestra si chiude a metà.
            OnConverted = item =>
            {
                foreach (var path in item.FilesFromSender)
                {
                    SavedFileSafety.MarkAsFromInternet(path);
                }

                BatchHistory.RememberInItsFolder(item);
            },

            // "Sostituisci" scrive sopra solo al PDF di prima dello stesso
            // documento: mai a quello di un'altra fattura con lo stesso nome.
            WasWrittenFor = BatchHistory.WasWrittenFor
        };

        _cts = new CancellationTokenSource();

        var lastAnnouncedQuarter = -1;
        var lastPhase = BatchPhase.Converting;
        var progress = new Progress<BatchProgress>(p =>
        {
            // Con "accanto" prima c'è il controllo dei documenti già fatti, con
            // la sua barra: su tanti file non deve sembrare tutto fermo.
            if (p.Phase != lastPhase)
            {
                lastPhase = p.Phase;
                lastAnnouncedQuarter = -1;
            }

            Progress.Value = p.Total == 0 ? 0 : (double)p.Processed / p.Total * 100;
            ProgressText.Text = p.Phase == BatchPhase.Checking
                ? $"Controllo dei documenti già fatti… {p.Processed} di {p.Total}"
                : $"Conversione in corso… {p.Processed} di {p.Total} file";

            // Per lo screen reader: un annuncio ogni quarto del lavoro, non a ogni file.
            var quarter = p.Total == 0 ? 0 : p.Processed * 4 / p.Total;
            if (quarter != lastAnnouncedQuarter)
            {
                lastAnnouncedQuarter = quarter;
                Announce(ProgressText);
            }
        });

        try
        {
            var converter = new BatchConverter(new DocumentService(ResolveTheme()));
            _runningConverter = converter;
            var run = converter.ConvertAsync(files, options, progress, _cts.Token);
            _runningTask = run;
            _lastResult = await run;

            // La finestra si sta chiudendo ("Interrompi e chiudi"): niente
            // elenco per Excel né esito, i documenti fatti sono già ricordati.
            if (_closing)
            {
                return;
            }

            // Dove si apre "Apri la cartella dei PDF" e dove va l'elenco per
            // Excel: la cartella dei PDF; con "accanto" la cartella di partenza
            // scelta o quella del primo file, e per un solo ZIP la cartella
            // "… - documenti" accanto, dove sono i suoi PDF.
            var resultsFolder = OutputPlacement.ResultsFolder(
                location, destination, sourceFolder, files, _lastResult, Directory.Exists);
            _lastDestination = resultsFolder;

            var (csvPath, csvFailed) = await TrySaveCsvAlongsideAsync(_lastResult, resultsFolder);
            ShowResult(_lastResult, resultsFolder, location, csvPath, csvFailed);

            // L'elenco a schermo è quello appena convertito: altri file dal
            // tasto destro faranno ricominciare con i nuovi (vedi AddPaths).
            _selectionIsLastConverted = true;

            // Il consiglio sotto "Converti" lo dice già l'esito appena mostrato:
            // resta nascosto finché la selezione o la destinazione non cambiano.
            _hideHintAfterConversion = true;

            // Riconta i file: il pulsante "Converti" resta aggiornato per un
            //'altro giro, anche se il suggerimento in testo resta nascosto.
            ScanFiles(afterConversion: true);
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Conversione non riuscita", ex.Message);
        }
        finally
        {
            SetRunning(false);
            _cts?.Dispose();
            _cts = null;
            _runningTask = null;
            _runningConverter = null;
        }
    }

    // true se l'ultimo "Converti" è stato premuto con il mouse, il dito o la penna.
    private bool _convertPressedWithPointer;

    /// <summary>La pagina Converti con una conversione in corso, se c'è: la finestra la chiede prima di chiudersi.</summary>
    internal static BatchPage? Running { get; private set; }

    // Il lavoro in corso, per fermarlo bene se la finestra si chiude a metà.
    private BatchConverter? _runningConverter;
    private Task<BatchConversionResult>? _runningTask;
    private bool _closing;

    /// <summary>
    /// La finestra si sta chiudendo durante una conversione e l'utente ha
    /// scelto di interromperla: interruzione gentile (il documento in corso
    /// finisce o si ferma, i file già scritti restano), attesa breve, poi via
    /// gli eventuali file temporanei ".tmp" scritti da questo giro accanto ai
    /// documenti. Non lancia mai eccezioni: la finestra si chiude comunque.
    /// </summary>
    internal async Task StopForCloseAsync()
    {
        _closing = true;
        var converter = _runningConverter;
        var task = _runningTask;
        try
        {
            _cts?.Cancel();
            ProgressText.Text = InterruptingText;
            if (task is not null)
            {
                // Un documento enorme può richiedere qualche secondo: non si
                // aspetta all'infinito, la finestra deve chiudersi.
                await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(8)));
            }
        }
        catch
        {
            // Si chiude comunque.
        }

        try
        {
            converter?.RemoveLeftoverTempFiles();
        }
        catch
        {
            // Best effort: un .tmp rimasto non fa danni ai documenti.
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        // L'interruzione è gentile: i PDF già scritti restano dove sono.
        _cts?.Cancel();
        ProgressText.Text = InterruptingText;
    }

    /// <summary>Durante l'attesa dopo "Interrompi" (o la chiusura della finestra).</summary>
    internal const string InterruptingText = "Interruzione in corso… i file già convertiti restano salvati.";

    private void SetRunning(bool running)
    {
        _running = running;
        Running = running ? this : (Running == this ? null : Running);
        ConvertButton.IsEnabled = CanConvert;
        CancelButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;

        // A lavoro in corso non si cambia dove vanno i risultati.
        FolderChoice.IsEnabled = !running;
        NextToChoice.IsEnabled = !running;
        PickDestinationButton.IsEnabled = !running;
        ProgressPanel.Visibility = running ? Visibility.Visible : Visibility.Collapsed;

        if (running)
        {
            ResultPanel.Visibility = Visibility.Collapsed;
            BatchSupportStrip.Visibility = Visibility.Collapsed;
            Progress.Value = 0;
            ProgressText.Text = "Preparazione…";

            // Giro nuovo: finché non arriva il suo esito l'elenco non è "già
            // convertito" (se fallisce, i file in attesa si aggiungono a questo).
            _selectionIsLastConverted = false;
            _waitingPathsArrived = false;
        }
        else
        {
            TakeWaitingPaths();
        }
    }

    /// <summary>
    /// Scrive l'elenco per Excel nella cartella dei risultati. Failed è true se
    /// andava scritto ma non si è potuto (cartella di sola lettura, chiavetta
    /// piena…): l'esito lo dice, così non si crede che l'elenco ci sia.
    /// </summary>
    private async Task<(string? Path, bool Failed)> TrySaveCsvAlongsideAsync(BatchConversionResult result, string destination)
    {
        // Niente elenco con la sola intestazione: senza fatture convertite in
        // questo giro (tutte già fatte prima, o solo PDF) non c'è niente da sommare.
        if (CsvOption.IsChecked != true || !BatchCsvPolicy.ShouldWrite(result))
        {
            return (null, false);
        }

        try
        {
            // Nome con la data e mai sovrascritto: un riepilogo precedente resta
            // com'è. Dopo un'interruzione il nome dice "parziale".
            var name = InvoiceFileNaming.MakeUnique(
                BatchCsvPolicy.XlsxFileName(result, DateTime.Today),
                candidate => File.Exists(Path.Combine(destination, candidate)));
            var path = Path.Combine(destination, name);
            var bytes = await Task.Run(() => InvoiceListXlsx.ToBytes(result));
            await File.WriteAllBytesAsync(path, bytes);
            return (path, false);
        }
        catch
        {
            // Il riepilogo è un extra: se non si scrive, i PDF restano validi
            // e se ne può salvare una copia altrove (vedi ShowResult).
            return (null, true);
        }
    }

    /// <summary>
    /// true se, tra le fatture convertite in questo giro (quelle che finiscono
    /// nell'elenco per Excel), almeno una ha una divisa diversa dall'euro: in
    /// quel caso sommare la colonna Totale darebbe un numero senza senso.
    /// </summary>
    private static bool HasForeignCurrency(BatchConversionResult result)
    {
        foreach (var item in result.Items)
        {
            if (item.Status != BatchItemStatus.Converted || item.Invoice is null)
            {
                continue;
            }

            // Un lotto ha una riga per fattura nel CSV: ognuna va controllata.
            IReadOnlyList<InvoiceSummary> invoices = item.Invoice.Bodies.Count > 1
                ? item.Invoice.Bodies
                : [item.Invoice];

            foreach (var invoice in invoices)
            {
                var currency = invoice.Currency.Trim();
                if (currency.Length > 0 && !string.Equals(currency, "EUR", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <param name="destination">
    /// La cartella dei PDF; con "accanto ai file originali" la cartella di
    /// partenza (o del primo file), dove va anche l'elenco per Excel.
    /// </param>
    private void ShowResult(
        BatchConversionResult result, string destination, OutputLocation location, string? csvPath = null, bool csvFailed = false)
    {
        // Titolo, colore, conteggi e cosa è un problema li decide la Core
        // (BatchOutcome, con i test): i doppioni e i già convertiti non fanno
        // diventare giallo l'esito.
        var outcome = BatchOutcome.For(result);
        ResultPanel.Title = outcome.Title;
        ResultPanel.Severity = outcome.Severity switch
        {
            BatchOutcomeSeverity.Error => InfoBarSeverity.Error,
            BatchOutcomeSeverity.Warning => InfoBarSeverity.Warning,
            _ => InfoBarSeverity.Success
        };

        var nextToOriginals = location == OutputLocation.NextToOriginals;
        var summary = string.Join(" · ", outcome.CountParts) + (nextToOriginals
            ? "\nI PDF sono accanto ai file originali." + (HasArchiveFolders(result)
                ? " Quelli degli archivi .zip sono in una cartella accanto all'archivio."
                : "")
            : $"\nI PDF sono in: {FriendlyFolder(destination)}");

        // Con "accanto" l'elenco per Excel non sta "insieme ai PDF": si dice dove.
        var csvWhere = nextToOriginals ? $"nella cartella {FriendlyFolder(destination)}" : "nella stessa cartella";

        // L'elenco per Excel ha righe solo se in questo giro è stata convertita
        // almeno una fattura: altrimenti non si scrive e non si dice "salvato".
        var hasCsvRows = BatchCsvPolicy.ShouldWrite(result);
        if (csvPath is not null)
        {
            summary += result.Canceled
                ? $"\nElenco fatture per Excel salvato come {Path.GetFileName(csvPath)} {csvWhere}: " +
                  "contiene solo i documenti convertiti prima dell'interruzione."
                : $"\nElenco fatture per Excel salvato come {Path.GetFileName(csvPath)} {csvWhere}.";

            // Dopo una ripresa (o con fatture riconosciute come già fatte)
            // l'elenco non le comprende: va detto, altrimenti sembra completo.
            if (outcome.CsvOmissionNote is not null)
            {
                summary += "\n" + outcome.CsvOmissionNote;
            }
        }
        else if (csvFailed)
        {
            // Per esempio la cartella dei file originali è di sola lettura:
            // il pulsante qui sotto ne salva una copia dove si vuole.
            summary += "\nL'Elenco fatture per Excel non si è potuto salvare in quella cartella: usa «Salva l'elenco per Excel…».";
        }
        else if (CsvOption.IsChecked == true && !hasCsvRows)
        {
            summary += "\nNessuna fattura nuova da mettere nell'Elenco fatture per Excel.";
        }

        if (result.ExcludedInDestinationCount > 0)
        {
            summary += (nextToOriginals, result.ExcludedInDestinationCount) switch
            {
                (true, 1) => "\n1 file era già un PDF: è rimasto dov'era.",
                (true, var n) => $"\n{n} file erano già PDF: sono rimasti dove erano.",
                (false, 1) => "\n1 PDF era già nella cartella dei risultati e non è stato convertito di nuovo.",
                (false, var n) => $"\n{n} PDF erano già nella cartella dei risultati e non sono stati convertiti di nuovo."
            };
        }

        ResultSummary.Text = summary;

        // PDF rinominati per non sovrascrivere un file già presente (schema
        // "Nome (2).pdf"): vale la pena dirlo, altrimenti sembra un doppione per
        // sbaglio. WasRenamed lo dice il convertitore stesso (lo sa solo lui se
        // c'è stata una vera collisione, non un nome originale che finiva già
        // per "(1)"): niente indovinelli sul nome del file qui in UI.
        var renamed = result.Items
            .Where(i => i.Status == BatchItemStatus.Converted && i.WasRenamed && i.OutputPath is not null)
            .Select(i => Path.GetFileName(i.OutputPath))
            .ToList();
        if (renamed.Count > 0)
        {
            RenamedNote.Text = renamed.Count == 1
                ? $"Un PDF con lo stesso nome esisteva già: questo è stato salvato come \"{renamed[0]}\"."
                : "Alcuni PDF con lo stesso nome esistevano già, e sono stati salvati con un numero in più: " +
                  string.Join(", ", renamed.Select(n => $"\"{n}\""));
            RenamedNote.Visibility = Visibility.Visible;
        }
        else
        {
            RenamedNote.Visibility = Visibility.Collapsed;
        }

        // Elenchiamo solo i problemi veri: i già convertiti non sono errori, e
        // nemmeno un archivio senza fatture, un doppione o un documento
        // salvato com'è (contati sopra). Una firma che non corrisponde sì:
        // il PDF c'è, ma il documento va controllato.
        // Il nome del file in grassetto su una riga, il motivo sotto. L'etichetta
        // ("Non convertito", "Da controllare"…) ripeteva il titolo dell'elenco: compare
        // solo se nell'elenco ci sono righe di tipo diverso.
        var problemItems = result.Items.Where(BatchOutcome.IsProblem).ToList();
        var mixedLabels = problemItems.Select(BatchOutcome.ProblemLabel).Distinct(StringComparer.Ordinal).Count() > 1;
        var problems = problemItems
            .Select(i => new BatchProblemRow(
                Path.GetFileName(i.SourcePath),
                BatchOutcome.ProblemMessage(i),
                mixedLabels ? BatchOutcome.ProblemLabel(i) : null,
                BatchOutcome.IsSevereProblem(i)))
            .ToList();

        // Titolo, consiglio e presenza dell'elenco li decide la Core: le righe
        // stanno in un blocco neutro dentro l'esito, che resta verde se almeno
        // un documento è pronto.
        var problemTitle = outcome.ProblemListTitle;
        ProblemTitle.Text = problemTitle;
        AutomationProperties.SetName(ProblemList, "Elenco dei " + problemTitle.ToLowerInvariant());

        ProblemList.ItemsSource = problems;
        ProblemBlock.Visibility = outcome.HasRowsToReview && problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ProblemAdviceText.Text = outcome.ProblemAdvice ?? string.Empty;
        ProblemAdviceText.Visibility = outcome.ProblemAdvice is null ? Visibility.Collapsed : Visibility.Visible;

        // Con l'elenco appena creato il pulsante lo apre direttamente; senza,
        // offre di salvarne una copia altrove (comportamento di prima). Se non
        // c'è nessuna fattura da elencare il pulsante non serve: aprirebbe o
        // salverebbe un foglio vuoto.
        _lastCsvPath = csvPath;
        SaveReportButton.Visibility = result.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReportNote.Visibility = Visibility.Collapsed;
        ExportCsvButton.Visibility = hasCsvRows ? Visibility.Visible : Visibility.Collapsed;
        if (csvPath is not null)
        {
            ExportCsvText.Text = "Apri l'Elenco fatture per Excel";
            AutomationProperties.SetName(ExportCsvButton, "Apri l'Elenco fatture per Excel");
        }
        else
        {
            ExportCsvText.Text = "Salva l'elenco per Excel…";
            AutomationProperties.SetName(ExportCsvButton, "Salva l'elenco per Excel in un'altra cartella");
        }

        // L'avviso sulla valuta ha senso solo se un elenco è stato davvero
        // creato in questo giro: altrimenti non c'è una colonna Valuta da guardare.
        if (csvPath is not null && HasForeignCurrency(result))
        {
            CsvNote.Text = "Attenzione: alcune fatture sono in valuta diversa dall'euro " +
                "(vedi colonna Valuta): non sommarle insieme alle altre.";
            CsvNote.Visibility = Visibility.Visible;
        }
        else
        {
            CsvNote.Visibility = Visibility.Collapsed;
        }

        // Invito discreto al sostegno, solo dopo un lavoro che ha davvero fatto
        // risparmiare tempo (10+ documenti convertiti), e secondo le stesse
        // regole di rarità di SupportPrompts (non durante la conversione, mai
        // due volte nella stessa sessione, non più spesso di una volta al mese).
        var isLargeConversion = result.SucceededCount >= SupportPrompts.LargeConversionThreshold;
        if (isLargeConversion)
        {
            // Contatore informativo (quante conversioni "grandi" in tutto):
            // sale sempre, anche nei mesi in cui l'invito non compare per non
            // insistere troppo spesso.
            App.Settings.LargeConversionCount++;
        }

        if (isLargeConversion &&
            SupportPrompts.ShouldInvite(
                SupportMoment.AfterLargeConversion,
                SupportSessionState.Build(App.Settings),
                DateTime.UtcNow,
                documentsInRun: result.SucceededCount))
        {
            SupportSessionState.MarkInvited(App.Settings);
            BatchSupportStrip.Visibility = Visibility.Visible;
        }
        else
        {
            BatchSupportStrip.Visibility = Visibility.Collapsed;
        }

        App.SaveSettings();

        // Prima si mostra l'esito, poi lo si fa leggere e ci si sposta il focus:
        // annunciato mentre era ancora nascosto, l'Assistente vocale lo ignorava.
        ResultPanel.Visibility = Visibility.Visible;
        _lastAnnouncedHint = ConvertHint.Text;

        // L'InfoBar da solo è muto per l'Assistente vocale: il suo Title è una
        // proprietà di presentazione, non il "nome" automation dell'elemento.
        // Mettendo titolo + prima riga del riepilogo come AutomationProperties.Name
        // sul pannello, l'evento LiveRegionChanged qui sotto ha davvero qualcosa
        // da leggere (altrimenti Narrator annuncia il cambiamento ma resta zitto).
        var firstSummaryLine = summary.Split('\n')[0];
        AutomationProperties.SetName(ResultPanel, $"{ResultPanel.Title}. {firstSummaryLine}");
        Announce(ResultPanel);
        BringResultIntoView();
    }

    /// <summary>
    /// A fine lavoro l'esito è sotto i passi, spesso fuori dalla finestra: la
    /// pagina scorre fino al suo titolo e ci porta il focus (prima il focus
    /// andava su un pulsante fuori vista e "non succedeva niente"). Il layout
    /// si aggiorna prima: appena reso visibile l'esito non ha ancora una posizione.
    /// </summary>
    private void BringResultIntoView()
    {
        try
        {
            PageScroller.UpdateLayout();

            // Chi ha premuto "Converti" con il mouse (o con il dito) non vede il
            // rettangolo spesso del focus attorno all'esito, che sembrava un
            // allarme: per lui il focus arriva come da puntatore. Da tastiera, o
            // dall'Assistente vocale, è programmatico e il bordo si vede come deve.
            var focusState = _convertPressedWithPointer ? FocusState.Pointer : FocusState.Programmatic;
            if (!ResultPanel.Focus(focusState))
            {
                OpenDestinationButton.Focus(focusState);
            }

            ResultPanel.StartBringIntoView(new BringIntoViewOptions
            {
                VerticalAlignmentRatio = 0.0,
                AnimationDesired = true
            });
        }
        catch
        {
            // Lo scorrimento è un aiuto in più: l'esito resta comunque a schermo.
        }
    }

    /// <summary>
    /// true se qualche documento è finito in una cartella diversa da quella
    /// del suo file: i documenti degli ZIP, nella cartella accanto all'archivio.
    /// </summary>
    private static bool HasArchiveFolders(BatchConversionResult result)
        => result.Items.Any(i => i.Status == BatchItemStatus.Converted
                                 && i.OutputPath is not null
                                 && !string.Equals(Path.GetDirectoryName(i.OutputPath),
                                     Path.GetDirectoryName(i.SourcePath), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// "Converti altri documenti": azzera solo la selezione dei file (non la
    /// destinazione, che resta quella scelta), nasconde l'esito precedente e
    /// fa riapparire il consiglio sotto "Converti" per il prossimo giro.
    /// </summary>
    private void ConvertAnother_Click(object sender, RoutedEventArgs e)
    {
        // Invalida qualunque conteggio o ricerca ancora in corso da prima:
        // non deve riscrivere questi campi dopo che li abbiamo azzerati.
        _scanVersion++;
        _countVersion++;

        _sourceFolder = null;
        _droppedItems = null;
        _selectionIsLastConverted = false;
        _waitingPathsArrived = false;
        _files = [];
        _documentCount = null;
        _lastCsvPath = null;

        ResultPanel.Visibility = Visibility.Collapsed;
        BatchSupportStrip.Visibility = Visibility.Collapsed;
        SourceText.Text = "Nessuna cartella scelta. Puoi anche trascinare qui i file.";
        SourceOptions.Visibility = Visibility.Collapsed;
        _hideHintAfterConversion = false;

        UpdateConvertButton();
        PickSourceButton.Focus(FocusState.Programmatic);
    }

    private async void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        // L'elenco è già stato creato in questo giro: si apre direttamente,
        // invece di chiedere di nuovo dove salvarne una copia.
        if (_lastCsvPath is not null)
        {
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(_lastCsvPath);
                await Launcher.LaunchFileAsync(file);
            }
            catch
            {
                // Se non si apre da sé, il file resta comunque dov'è: lo dice l'esito.
            }
            return;
        }

        if (_lastResult is null)
        {
            return;
        }

        try
        {
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = Path.GetFileNameWithoutExtension(
                    BatchCsvPolicy.XlsxFileName(_lastResult, DateTime.Today))
            };
            // Il primo tipo è quello predefinito.
            picker.FileTypeChoices.Add("Excel (.xlsx)", new List<string> { ".xlsx" });
            picker.FileTypeChoices.Add("CSV", new List<string> { ".csv" });
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindow));

            var file = await picker.PickSaveFileAsync();
            if (file is null)
            {
                return;
            }

            var listResult = _lastResult;
            var asCsv = string.Equals(file.FileType, ".csv", StringComparison.OrdinalIgnoreCase);
            try
            {
                var bytes = await Task.Run(() => asCsv
                    ? BatchCsvExporter.ToCsvBytes(listResult, onlyInvoices: true)
                    : InvoiceListXlsx.ToBytes(listResult));
                await FileIO.WriteBytesAsync(file, bytes);
            }
            catch
            {
                // Il selettore ha già creato il file, vuoto: non va lasciato lì.
                await TryDeleteEmptyAsync(file);

                // Caso tipico: il file è aperto in Excel, che lo tiene bloccato.
                await ShowMessageAsync("Elenco fatture per Excel non salvato",
                    "Non è stato possibile scrivere il file. Se è aperto in Excel, chiudilo e riprova.");
            }
        }
        catch
        {
            // Il selettore di salvataggio può fallire: niente crash.
        }
    }

    /// <summary>
    /// Toglie il file che il selettore ha creato ma che non si è riusciti a
    /// scrivere, se è rimasto vuoto. Best effort: se non si può, pazienza.
    /// </summary>
    private static async Task TryDeleteEmptyAsync(StorageFile file)
    {
        try
        {
            var properties = await file.GetBasicPropertiesAsync();
            if (properties.Size == 0)
            {
                await file.DeleteAsync();
            }
        }
        catch
        {
            // Il file resta dov'è: l'errore è già mostrato.
        }
    }

    /// <summary>
    /// "Salva il rapporto": chiede dove e in che forma (PDF da stampare o CSV
    /// per Excel) e scrive il file lontano dal thread dell'interfaccia. Non si
    /// crea niente finché non si preme il pulsante.
    /// </summary>
    private async void SaveReport_Click(object sender, RoutedEventArgs e)
    {
        var result = _lastResult;
        if (result is null)
        {
            return;
        }

        try
        {
            var now = DateTime.Now;
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = "rapporto-conversione-" + now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
            };
            // Il primo tipo è quello predefinito.
            picker.FileTypeChoices.Add("PDF da stampare", new List<string> { ".pdf" });
            picker.FileTypeChoices.Add("CSV per Excel", new List<string> { ".csv" });
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindow));

            var file = await picker.PickSaveFileAsync();
            if (file is null)
            {
                return;
            }

            var asCsv = string.Equals(file.FileType, ".csv", StringComparison.OrdinalIgnoreCase);
            var report = BatchReportBuilder.From(result, _reportSourceLabel, now);
            var headerText = App.Settings.ReportHeaderText;
            var logoFile = App.Settings.ReportLogoFileName;

            try
            {
                // Generare il PDF può richiedere un momento con tanti documenti.
                var bytes = await Task.Run(() => asCsv
                    ? BatchReportCsv.ToBytes(report)
                    : BatchReportPdfRenderer.Render(report, headerText, ReportLogoStore.TryRead(logoFile)));
                await FileIO.WriteBytesAsync(file, bytes);

                ReportNote.Text = $"Rapporto salvato: {file.Name}";
                ReportNote.Visibility = Visibility.Visible;
            }
            catch
            {
                // Il selettore ha già creato il file, vuoto: non va lasciato lì.
                await TryDeleteEmptyAsync(file);

                // Caso tipico: il file è aperto in un altro programma.
                await ShowMessageAsync("Rapporto non salvato",
                    "Non è stato possibile scrivere il file. Se è aperto in un altro programma, chiudilo e riprova.");
            }
        }
        catch
        {
            // Il selettore di salvataggio può fallire: niente crash.
        }
    }

    private async void OpenDestination_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_destinationFolder))
        {
            return;
        }

        try
        {
            await Launcher.LaunchFolderPathAsync(_lastDestination ?? _destinationFolder);
        }
        catch
        {
            // Se la cartella non si apre, i file sono comunque al loro posto.
        }
    }

    private void BatchSupportLink_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is MainWindow window)
        {
            window.NavigateTo("support");
        }
    }

    // Chiusura semplice: nasconde l'invito per ora, senza spegnere gli inviti
    // (diverso da "Non mostrare più", che è un rifiuto per sempre).
    private void BatchSupportClose_Click(object sender, RoutedEventArgs e)
    {
        BatchSupportStrip.Visibility = Visibility.Collapsed;
    }

    private void BatchSupportOptOut_Click(object sender, RoutedEventArgs e)
    {
        App.Settings.SupportPromptOptOut = true;
        App.SaveSettings();
        BatchSupportStrip.Visibility = Visibility.Collapsed;
    }

    private static async Task<StorageFolder?> PickFolderAsync()
    {
        try
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindow));

            return await picker.PickSingleFolderAsync();
        }
        catch
        {
            return null;
        }
    }

    private async Task<bool> ConfirmOverwriteAsync()
    {
        try
        {
            var result = await new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Sostituire i PDF già presenti?",
                Content = "Viene sostituito solo il PDF che Apri P7M aveva già fatto per lo stesso " +
                          "documento: quello vecchio non si potrà recuperare. Un file con lo stesso " +
                          "nome che non è stato fatto da Apri P7M non viene mai sostituito: il nuovo " +
                          "PDF prende il nome con «(2)». I file originali non vengono mai toccati.",
                PrimaryButtonText = "Sì, sostituisci",
                CloseButtonText = "Annulla",
                DefaultButton = ContentDialogButton.Close
            }.FollowAppTheme().ShowAsync();

            return result == ContentDialogResult.Primary;
        }
        catch
        {
            // Nel dubbio non si sovrascrive nulla.
            return false;
        }
    }

    /// <summary>
    /// Fa leggere all'Assistente vocale un testo che è cambiato. In WinUI la sola
    /// proprietà LiveSetting non basta: serve sollevare l'evento esplicitamente.
    /// </summary>
    private static void Announce(FrameworkElement element)
    {
        try
        {
            var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(element)
                       ?? Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(element);
            peer?.RaiseAutomationEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationEvents.LiveRegionChanged);
        }
        catch
        {
            // L'annuncio è un aiuto in più: se non riesce, il testo resta a schermo.
        }
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        try
        {
            await new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = title,
                Content = message,
                CloseButtonText = "Ok"
            }.FollowAppTheme().ShowAsync();
        }
        catch
        {
            // Un dialogo che non si apre non deve interrompere il lavoro fatto.
        }
    }
}

/// <summary>
/// Una riga dell'elenco dei problemi dell'esito: il nome del file (in
/// grassetto), il motivo sotto e, solo se l'elenco mescola tipi diversi,
/// l'etichetta ("Non convertito", "Da controllare"…) accanto al nome.
/// </summary>
public sealed class BatchProblemRow(string fileName, string message, string? label, bool isSevere = false)
{
    /// <summary>Icona rossa: la firma non corrisponde. Le altre righe hanno l'icona ocra.</summary>
    public bool IsSevere { get; } = isSevere;

    public bool IsCaution => !IsSevere;

    public string FileName { get; } = fileName;

    public string Message { get; } = message;

    public string? Label { get; } = label;

    public string NoteSuffix => Label is null ? string.Empty : $" · {Label}";

    /// <summary>Quello che legge l'Assistente vocale per la riga.</summary>
    public string Spoken => Label is null ? $"{FileName}: {Message}" : $"{FileName}, {Label}: {Message}";

    public override string ToString() => Spoken;
}
