using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace ApriP7M.App.Services;

/// <summary>
/// Dopo un crash, al riavvio: mostra un avviso rassicurante e lascia decidere
/// all'utente se mandare una nota tecnica, con i dettagli veri visibili solo
/// a richiesta (Expander chiuso). Niente parte da solo.
/// </summary>
public static class CrashReportPrompt
{
    // I programmi di posta tagliano i link mailto troppo lunghi.
    private const int MaxMailBody = 1500;

    public static async Task ShowIfPendingAsync(XamlRoot root)
    {
        // Si toglie subito: se l'utente chiude la finestra senza rispondere,
        // quel crash è comunque "già proposto" e non ricompare.
        if (!CrashLogService.TakePending(out var report))
        {
            return;
        }

        // TextBlock e non TextBox: la casella di testo di WinUI non va a capo
        // sul solo "\n" e mostrava soltanto la prima riga del rapporto.
        var preview = new ScrollViewer
        {
            MaxHeight = 260,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock
            {
                Text = report,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Cascadia Mono, Consolas"),
                FontSize = 13
            }
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(preview, "Dettagli dell'errore che verrebbero mandati");

        // Chiuso all'inizio: chi non vuole vedere i dettagli tecnici non li vede.
        var details = new Expander
        {
            Header = "Vedi cosa verrebbe mandato",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = preview
        };

        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["StrongTextStyle"],
            Text = "Non hai rotto niente: i tuoi documenti sono al sicuro."
        });
        content.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = "Se vuoi, puoi mandare a Luigi, che ha creato l'app, una nota tecnica per aiutarlo a correggere " +
                   "l'errore. Non è obbligatorio e non contiene documenti, nomi di file o cartelle."
        });
        content.Children.Add(details);

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "L'ultima volta Apri P7M si è chiuso all'improvviso",
            Content = content,
            PrimaryButtonText = "Manda per email",
            SecondaryButtonText = "Copia i dettagli",
            CloseButtonText = "Non mandare"
            // Nessun DefaultButton: non deve sembrare che mandare l'email sia
            // la scelta "consigliata". L'utente decide senza spinte.
        };

        ContentDialogResult choice;
        try
        {
            choice = await dialog.FollowAppTheme().ShowAsync();
        }
        catch
        {
            // Un altro dialogo aperto: l'avviso non è stato visto, si riproverà al prossimo avvio.
            CrashLogService.RestorePending(report);
            return;
        }

        var showCopyConfirmation = false;

        if (choice == ContentDialogResult.Primary)
        {
            // I programmi di posta vogliono gli "a capo" di Windows.
            var body = (report.Length > MaxMailBody ? report[..MaxMailBody] + "\n[…]" : report)
                .Replace("\r\n", "\n").Replace("\n", "\r\n");
            var uri = new Uri("mailto:info@aprip7m.it?subject=" + Uri.EscapeDataString("Errore di Apri P7M") +
                              "&body=" + Uri.EscapeDataString(body));
            var opened = false;
            try
            {
                opened = await Windows.System.Launcher.LaunchUriAsync(uri);
            }
            catch
            {
                opened = false;
            }

            if (!opened)
            {
                // Senza programma di posta: almeno negli appunti, con l'avviso di dove incollarlo.
                CopyToClipboard(report);
                showCopyConfirmation = true;
            }
        }
        else if (choice == ContentDialogResult.Secondary)
        {
            CopyToClipboard(report);
            showCopyConfirmation = true;
        }

        if (showCopyConfirmation)
        {
            // Il primo dialogo è già chiuso: i ContentDialog non si possono
            // sovrapporre, quindi questo si mostra solo adesso.
            await ShowCopyConfirmationAsync(root);
        }
    }

    private static async Task ShowCopyConfirmationAsync(XamlRoot root)
    {
        try
        {
            var confirm = new ContentDialog
            {
                XamlRoot = root,
                Title = "Copiato",
                Content = "Copiato: incollalo in un'email a info@aprip7m.it",
                CloseButtonText = "OK"
            };
            await confirm.FollowAppTheme().ShowAsync();
        }
        catch
        {
            // Niente di grave: il testo è comunque negli appunti.
        }
    }

    private static void CopyToClipboard(string text)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch
        {
            // Appunti non disponibili: il testo era comunque a schermo.
        }
    }
}
