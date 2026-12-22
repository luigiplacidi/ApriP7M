using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using ApriP7M.App.Services;
using ApriP7M.Core.Pdf;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace ApriP7M.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsPage()
    {
        InitializeComponent();

        DiagnosticsToggle.IsOn = App.Settings.DiagnosticsEnabled;
        StartupCheckToggle.IsOn = App.Settings.CheckUpdatesOnStartup;
        LoadInvoiceThemes();
        ReportHeaderBox.Text = App.Settings.ReportHeaderText ?? "";
        ShowLogo();
        Unloaded += (_, _) => SaveReportHeader();
        FileAssociationService.RemoveObsoleteAssociations();
        // Acceso solo se .p7m, .tsd e .m7m si aprono tutti con Apri P7M.
        P7mAssociationToggle.IsOn = FileAssociationService.AreAssociated(FileAssociationService.SignedFiles);
        XmlAssociationToggle.IsOn = FileAssociationService.IsAssociated(FileAssociationService.Xml);
        ThemeCombo.SelectedIndex = App.Settings.Theme switch
        {
            "light" => 1,
            "dark" => 2,
            _ => 0
        };

        DiagnosticsToggle.Toggled += (_, _) =>
        {
            App.Settings.DiagnosticsEnabled = DiagnosticsToggle.IsOn;
            App.SaveSettings();
        };

        StartupCheckToggle.Toggled += (_, _) =>
        {
            App.Settings.CheckUpdatesOnStartup = StartupCheckToggle.IsOn;
            App.SaveSettings();
        };

        P7mAssociationToggle.Toggled += (_, _) =>
            UpdateAssociation(FileAssociationService.SignedFiles, P7mAssociationToggle.IsOn);
        XmlAssociationToggle.Toggled += (_, _) =>
            UpdateAssociation([FileAssociationService.Xml], XmlAssociationToggle.IsOn);
    }

    // --- Rapporto delle conversioni: intestazione e logo ---

    private DispatcherQueueTimer? _headerTimer;

    // Si salva poco dopo l'ultima lettera, non solo all'uscita dal campo:
    // chiudere la finestra mentre si scrive non deve far perdere il testo.
    private void ReportHeader_TextChanged(object sender, TextChangedEventArgs e)
    {
        _headerTimer ??= CreateHeaderTimer();
        _headerTimer?.Stop();
        _headerTimer?.Start();
    }

    private DispatcherQueueTimer? CreateHeaderTimer()
    {
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(500);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => SaveReportHeader();
        return timer;
    }

    private void ReportHeader_LostFocus(object sender, RoutedEventArgs e) => SaveReportHeader();

    private void SaveReportHeader()
    {
        _headerTimer?.Stop();
        var text = ReportHeaderBox.Text.Trim();
        var value = text.Length == 0 ? null : text;
        if (value == App.Settings.ReportHeaderText)
        {
            return;
        }

        App.Settings.ReportHeaderText = value;
        App.SaveSettings();
    }

    private async void ChooseLogo_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindow));

            var file = await picker.PickSingleFileAsync();
            if (file is null)
            {
                return;
            }

            // Un file enorme non si legge nemmeno: la frase è la stessa.
            var info = new FileInfo(file.Path);
            if (info.Exists && info.Length > ReportLogo.MaxBytes * 4L)
            {
                ShowLogoProblem(ReportLogo.TooBigMessage);
                return;
            }

            var bytes = await Task.Run(() => File.ReadAllBytes(file.Path));
            var name = await Task.Run(() => ReportLogoStore.Save(bytes, out _));
            if (name is null)
            {
                ReportLogo.IsAcceptable(bytes, out var problem);
                ShowLogoProblem(problem ?? "Non è stato possibile salvare il logo. Riprova.");
                return;
            }

            App.Settings.ReportLogoFileName = name;
            App.SaveSettings();
            ShowLogo();
        }
        catch
        {
            ShowLogoProblem("Non è stato possibile leggere questo file. Prova con un altro.");
        }
    }

    private void RemoveLogo_Click(object sender, RoutedEventArgs e)
    {
        ReportLogoStore.Remove();
        App.Settings.ReportLogoFileName = null;
        App.SaveSettings();
        ShowLogo();
    }

    private void ShowLogoProblem(string message)
    {
        LogoProblem.Text = message;
        LogoProblem.Visibility = Visibility.Visible;
    }

    /// <summary>Mostra l'anteprima del logo salvato, se c'è e si legge.</summary>
    private async void ShowLogo()
    {
        LogoProblem.Visibility = Visibility.Collapsed;
        var bytes = ReportLogoStore.TryRead(App.Settings.ReportLogoFileName);
        if (bytes is null || !ReportLogo.IsAcceptable(bytes, out _))
        {
            LogoPreview.Source = null;
            LogoPreview.Visibility = Visibility.Collapsed;
            // Con un nome salvato il pulsante c'è sempre, anche se il file è sparito
            // o rovinato: così si può comunque toglierlo.
            RemoveLogoButton.Visibility = App.Settings.ReportLogoFileName is { Length: > 0 }
                ? Visibility.Visible : Visibility.Collapsed;
            return;
        }

        try
        {
            var image = new BitmapImage { DecodePixelHeight = 80 };
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using (var writer = new Windows.Storage.Streams.DataWriter(stream))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                writer.DetachStream();
            }

            stream.Seek(0);
            await image.SetSourceAsync(stream);
            LogoPreview.Source = image;
            LogoPreview.Visibility = Visibility.Visible;
            RemoveLogoButton.Visibility = Visibility.Visible;
        }
        catch
        {
            LogoPreview.Visibility = Visibility.Collapsed;
            RemoveLogoButton.Visibility = Visibility.Visible;
        }
    }

    private bool _loadingThemes;

    /// <summary>Popola l'elenco degli stili del PDF e seleziona quello in uso.</summary>
    private void LoadInvoiceThemes()
    {
        _loadingThemes = true;
        InvoiceThemePicker.Fill(InvoiceThemeCombo);
        _loadingThemes = false;
    }

    private void InvoiceTheme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingThemes)
        {
            return;
        }

        InvoiceThemePicker.Apply(InvoiceThemePicker.SelectedId(InvoiceThemeCombo));
    }

    /// <summary>
    /// Genera una fattura di esempio con lo stile scelto e la apre: così si vede
    /// com'è prima di usarlo.
    /// </summary>
    private async void PreviewTheme_Click(object sender, RoutedEventArgs e)
    {
        if (!await InvoiceThemePicker.PreviewAsync(InvoiceThemePicker.SelectedId(InvoiceThemeCombo)))
        {
            await ShowPreviewFailedAsync(XamlRoot);
        }
    }

    /// <summary>Messaggio comune quando la fattura di esempio non si apre.</summary>
    internal static async Task ShowPreviewFailedAsync(Microsoft.UI.Xaml.XamlRoot root)
    {
        try
        {
            await new ContentDialog
            {
                XamlRoot = root,
                Title = "Anteprima non aperta",
                Content = "Non è stato possibile aprire la fattura di esempio. Serve un programma per leggere i PDF " +
                          "(per esempio Microsoft Edge): se non c'è, installane uno e riprova.",
                CloseButtonText = "Ok"
            }.FollowAppTheme().ShowAsync();
        }
        catch
        {
            // Il messaggio è un aiuto in più.
        }
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeCombo.SelectedItem is ComboBoxItem item)
        {
            App.ApplyTheme(item.Tag as string ?? "system");
            App.SaveSettings();
        }
    }

    private void UpdateAssociation(IReadOnlyList<FileAssociationOption> options, bool enabled)
    {
        try
        {
            FileAssociationService.SetAssociations(options, enabled);

            // ".p7m", ".p7m e .xml", ".p7m, .tsd e .m7m"
            var names = options.Count == 1
                ? options[0].Extension
                : string.Join(", ", options.Take(options.Count - 1).Select(o => o.Extension)) + " e " + options[^1].Extension;
            AssociationStatusBar.Severity = InfoBarSeverity.Success;
            AssociationStatusBar.Title = (enabled, options.Count == 1) switch
            {
                (true, true) => $"{names} associato ad Apri P7M",
                (true, false) => $"{names} associati ad Apri P7M",
                (false, true) => $"{names} non è più associato",
                (false, false) => $"{names} non sono più associati"
            };
            AssociationStatusBar.Message = "La modifica è stata applicata a Esplora file.";
            AssociationStatusBar.IsOpen = true;
        }
        catch (Exception ex)
        {
            AssociationStatusBar.Severity = InfoBarSeverity.Error;
            AssociationStatusBar.Title = "Non è stato possibile modificare l'associazione";
            AssociationStatusBar.Message = ex.Message;
            AssociationStatusBar.IsOpen = true;
        }
    }
}
