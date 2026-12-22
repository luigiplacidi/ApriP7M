using System.Collections.ObjectModel;
using System.Globalization;
using ApriP7M.App.Services;
using ApriP7M.Core;
using ApriP7M.Core.Diagnostics;
using ApriP7M.Core.Detection;
using ApriP7M.Core.Support;
using ApriP7M.Core.Ui;
using ApriP7M.Store;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ApriP7M.App.ViewModels;

/// <summary>Una riga di risultato mostrata nella UI.</summary>
public sealed partial class ResultItem : ObservableObject
{
    public required string DisplayName { get; init; }
    public required FileKind Kind { get; init; }
    public required OpenedDocument Document { get; init; }

    public string KindLabel => Kind switch
    {
        FileKind.Pdf => "PDF",
        FileKind.InvoiceXml => "Fattura XML",
        FileKind.Xml => "XML",
        FileKind.Zip => "Archivio",
        FileKind.P7m => "P7M",
        _ => "Documento"
    };

    public bool HasReadablePdf => Document.ReadablePdf is { Length: > 0 };
    public bool HasAttachments => Document.Attachments.Count > 0;

    // Nomi per lo screen reader: in un elenco dieci pulsanti "Visualizza"
    // uguali non dicono quale documento aprono.
    public string ViewAccessibleName => $"Visualizza {DisplayName}";
    public string RemoveAccessibleName => $"Rimuovi {DisplayName} dalla cronologia";
}

public sealed partial class HomeViewModel : ObservableObject
{
    // Ricreato a ogni apertura: così un cambio di tema del PDF ha effetto subito.
    private static DocumentService CreateService()
        => new(ApriP7M.Core.Pdf.InvoiceTheme.FromId(App.Settings.InvoiceThemeId));

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool HasResults { get; set; }

    [ObservableProperty]
    public partial string? DiagnosticPreview { get; set; }

    public string? OpenedSourceName { get; private set; }

    public ObservableCollection<ResultItem> Results { get; } = new();
    public ObservableCollection<ResultItem> RecentResults { get; } = new();

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasRecentResults => RecentResults.Count > 0;
    public bool HasDiagnosticPreview => !string.IsNullOrWhiteSpace(DiagnosticPreview);

    // Comodo per il binding: disabilita "Scegli il file dal PC" mentre si
    // apre un file, invece di lasciarlo premibile una seconda volta a metà lavoro.
    public bool IsNotBusy => !IsBusy;

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsNotBusy));
    }

    partial void OnDiagnosticPreviewChanged(string? value)
    {
        OnPropertyChanged(nameof(HasDiagnosticPreview));
    }

    /// <summary>
    /// Apre un file dal percorso indicato. L'elaborazione gira fuori dal thread UI.
    /// Tutto in locale: nessun upload.
    /// </summary>
    public async Task OpenFileAsync(string filePath)
    {
        ErrorMessage = null;
        DiagnosticPreview = null;
        Results.Clear();
        HasResults = false;
        // Nome del file aperto: l'anteprima lo mostra quando contiene più documenti.
        OpenedSourceName = Path.GetFileName(filePath);
        IsBusy = true;
        try
        {
            var service = CreateService();
            var docs = await Task.Run(() => service.Open(filePath));

            foreach (var doc in docs)
            {
                var item = new ResultItem
                {
                    DisplayName = doc.DisplayName,
                    Kind = doc.Kind,
                    Document = doc
                };

                Results.Add(item);
                AddRecent(item);
            }
            HasResults = Results.Count > 0;

            if (HasResults)
            {
                CountSuccessfulOpen();
            }
        }
        catch (ApriP7MException ex)
        {
            // Messaggio utente chiaro; nessun contenuto del documento. Per un file
            // probabilmente rovinato prima cosa fare (riscaricarlo), poi il motivo preciso.
            ErrorMessage = OpenErrorText.Message(ex.Code, ex.Message);

            // La nota diagnostica rilegge il file: fuori dal thread UI, perché su
            // un percorso di rete irraggiungibile aspetterebbe secondi con la
            // finestra bloccata. Se il file non c'è non c'è nulla da leggere.
            var skipRead = ex.Code == ErrorCode.FileNotFound;
            DiagnosticPreview = await Task.Run(() => BuildDiagnosticPreview(filePath, ex, skipRead));
        }
        catch
        {
            ErrorMessage = OpenErrorText.UnexpectedMessage;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Conta le aperture riuscite: serve a proporre il sostegno al momento
    /// giusto (dopo qualche uso), non a ogni apertura. Se il salvataggio delle
    /// impostazioni fallisce il documento è comunque aperto bene: niente errore.
    /// </summary>
    private static void CountSuccessfulOpen()
    {
        try
        {
            App.Settings.SuccessfulOpenCount++;
            App.SaveSettings();
        }
        catch
        {
            // Solo un contatore: il file è già aperto.
        }
    }

    /// <summary>
    /// Dopo un'apertura riuscita, una volta sola nella vita dell'installazione
    /// (<c>ReviewRequested</c>), chiede la recensione nativa dello Store — ma
    /// solo nella versione pacchettizzata dal Microsoft Store: nell'installer
    /// dal sito l'API non è disponibile e non deve fare nulla.
    /// Va chiamata dopo che il documento è mostrato e <c>IsBusy</c> è spento,
    /// fuori da <see cref="OpenFileAsync"/>: un errore qui non è un errore di apertura.
    /// </summary>
    public async Task RequestReviewIfDueAsync()
    {
        try
        {
            if (!HasResults
                || !SupportPrompts.ShouldInvite(SupportMoment.ReviewRequest, SupportSessionState.Build(App.Settings), DateTime.UtcNow))
            {
                return;
            }

            if (AppDistribution.IsPackagedStoreApp)
            {
                try
                {
                    await new MicrosoftStoreService().RequestRateAndReviewAsync();
                    SupportSessionState.MarkInvited(App.Settings);
                }
                catch
                {
                    // La recensione non deve mai bloccare né rompere l'apertura del file.
                }
            }

            // Una volta sola comunque: anche nell'installer dal sito, dove non si
            // può davvero chiedere, non si deve ritentare a ogni apertura.
            App.Settings.ReviewRequested = true;
            App.SaveSettings();
        }
        catch
        {
            // Impostazioni non salvabili o altro: la recensione è un di più.
        }
    }

    private static string? BuildDiagnosticPreview(string filePath, ApriP7MException error, bool fileMissing)
    {
        try
        {
            if (fileMissing)
            {
                // Niente file: niente intestazione da leggere né dimensione.
                return new DiagnosticBuilder(
                    "2.0.0",
                    Environment.OSVersion.VersionString,
                    CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)
                    .FromError(error, FileKind.Unknown, -1).ToPreviewJson();
            }

            var kind = FileTypeDetector.Detect(filePath);
            var size = File.Exists(filePath) ? new FileInfo(filePath).Length : -1;
            var builder = new DiagnosticBuilder(
                "2.0.0",
                Environment.OSVersion.VersionString,
                CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

            return builder.FromError(error, kind, size).ToPreviewJson();
        }
        catch
        {
            return null;
        }
    }

    private void AddRecent(ResultItem item)
    {
        RecentResults.Insert(0, item);
        while (RecentResults.Count > 8)
        {
            RecentResults.RemoveAt(RecentResults.Count - 1);
        }

        OnPropertyChanged(nameof(HasRecentResults));
    }

    public void RemoveRecent(ResultItem item)
    {
        if (RecentResults.Remove(item))
        {
            OnPropertyChanged(nameof(HasRecentResults));
        }
    }

    public void ClearRecent()
    {
        if (RecentResults.Count == 0)
        {
            return;
        }

        RecentResults.Clear();
        OnPropertyChanged(nameof(HasRecentResults));
    }
}
