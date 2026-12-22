using ApriP7M.Core.Signatures;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace ApriP7M.App.Controls;

/// <summary>
/// Chi ha firmato il documento, in una frase, con il pulsante "Dettagli della
/// firma". Resta nascosto se il documento non ha firme.
/// </summary>
public sealed partial class SignatureBanner : UserControl
{
    private IReadOnlyList<SignatureInfo> _signatures = [];
    private IReadOnlyList<TimestampInfo> _timestamps = [];

    public SignatureBanner()
    {
        InitializeComponent();

        // Di solito il pulsante sta accanto alla frase; quando lo spazio non
        // basta o il testo di Windows è grande va in fondo, sotto l'avvertenza,
        // e la frase prende tutta la riga.
        Services.AdaptiveButtonRow.Attach(
            this,
            () => 620,
            stack =>
            {
                Grid.SetColumnSpan(SentenceText, stack ? 2 : 1);
                Grid.SetRow(DetailsButton, stack ? 2 : 0);
                Grid.SetColumn(DetailsButton, stack ? 1 : 2);
                Grid.SetColumnSpan(DetailsButton, stack ? 2 : 1);
                DetailsButton.HorizontalAlignment = stack ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
                DetailsButton.Margin = stack ? new Thickness(0, 4, 0, 0) : new Thickness(0);
            });

        Loaded += (_, _) => VisualStateManager.GoToState(this, _toneState, false);
    }

    /// <summary>Mostra le firme del documento attuale; nasconde il riquadro se non ce ne sono.</summary>
    public void Show(IReadOnlyList<SignatureInfo> signatures, IReadOnlyList<TimestampInfo> timestamps)
    {
        _signatures = signatures;
        _timestamps = timestamps;

        var sentence = SignatureSummary.Describe(signatures, timestamps);
        if (sentence is null)
        {
            _announceVersion++;
            Visibility = Visibility.Collapsed;
            SentenceText.Text = string.Empty;
            return;
        }

        var error = sentence.Tone == SignatureTone.Error;
        ShowSentence(sentence.Text, error ? SignatureSummary.AlertIn(sentence.Text) : null);
        DisclaimerText.Text = SignatureSummary.Disclaimer;

        _toneState = sentence.Tone switch
        {
            SignatureTone.Error => "ErrorTone",
            SignatureTone.Info => "InfoTone",
            _ => "OkTone"
        };
        VisualStateManager.GoToState(this, _toneState, false);

        // Solo per la firma che non corrisponde la frase è "assertiva": chi usa
        // l'Assistente vocale la sente anche se sta leggendo altro.
        AutomationProperties.SetLiveSetting(SentenceText, error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Off);
        Visibility = Visibility.Visible;

        // Il riquadro non prende il focus: senza un annuncio, con l'Assistente
        // vocale si sentiva il titolo e il documento, ma non la frase della firma.
        // Si annuncia dopo l'impaginazione, quando il riquadro è davvero a schermo;
        // se nel frattempo è arrivato un altro documento, vale solo l'ultimo.
        var version = ++_announceVersion;
        var text = sentence.Text;

        void Announce()
        {
            if (version == _announceVersion && Visibility == Visibility.Visible)
            {
                Services.Narrator.Notify(SentenceText, text, important: error, activityId: "ApriP7M.Firma");
            }
        }

        void AnnounceAfterLayout()
            => DispatcherQueue?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Announce);

        if (IsLoaded)
        {
            AnnounceAfterLayout();
        }
        else
        {
            // Prima apertura: la pagina non è ancora a schermo.
            RoutedEventHandler? onLoaded = null;
            onLoaded = (_, _) =>
            {
                Loaded -= onLoaded;
                AnnounceAfterLayout();
            };
            Loaded += onLoaded;
        }
    }

    /// <summary>
    /// La frase della firma. Nel riquadro rosso solo "Attenzione: …" è in
    /// grassetto, il resto (nomi, cosa fare) in peso normale: tre righe tutte in
    /// grassetto pesavano troppo. Il testo, anche per l'Assistente vocale, è
    /// sempre la frase intera: i pezzi uniti la ridanno identica.
    /// </summary>
    private void ShowSentence(string text, string? alert)
    {
        var start = alert is null ? -1 : text.IndexOf(alert, StringComparison.Ordinal);
        if (start < 0)
        {
            SentenceText.Text = text;
            return;
        }

        SentenceText.Inlines.Clear();
        if (start > 0)
        {
            SentenceText.Inlines.Add(new Run { Text = text[..start] });
        }

        SentenceText.Inlines.Add(new Run { Text = alert!, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });

        var end = start + alert!.Length;
        if (end < text.Length)
        {
            SentenceText.Inlines.Add(new Run { Text = text[end..] });
        }
    }

    // Ogni Show ne fa un'altra: l'annuncio rimandato parte solo se è ancora l'ultimo.
    private int _announceVersion;

    // Aspetto attuale (Ok, Info, Error): si riapplica quando il riquadro entra a
    // schermo, nel caso Show sia arrivato prima che fosse caricato.
    private string _toneState = "OkTone";

    private async void Details_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await Views.SignatureDetailsDialog.ShowAsync(XamlRoot, _signatures, _timestamps);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            // Un altro dialogo già aperto: non succede nulla.
        }
        catch (Exception ex)
        {
            Services.CrashLogService.Record("UI", ex);
        }
    }
}
