using ApriP7M.Store;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel;
using Windows.System;

namespace ApriP7M.App.Views;

public sealed partial class AboutPage : Page
{
    // In sviluppo usiamo il fake; nel pacchetto Store si userà MicrosoftStoreService.
    private readonly IStoreService _store = new MicrosoftStoreService();

    public AboutPage()
    {
        InitializeComponent();
        VersionText.Text = $"Versione {GetVersion()}";

        // Due versioni, due modi di aggiornarsi: il testo dice quello vero.
        UpdatesText.Text = ApriP7M.App.Services.AppDistribution.IsPackagedStoreApp
            ? "Gli aggiornamenti arrivano dal Microsoft Store."
            : "Hai la versione scaricata dal sito: le nuove versioni si scaricano da aprip7m.it. " +
              "La versione del Microsoft Store invece si aggiorna da sola.";
    }

    private static string GetVersion()
    {
        try
        {
            var v = Package.Current.Id.Version;
            return $"{v.Major}.{v.Minor}.{v.Build}";
        }
        catch
        {
            return "2.0.0";
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        try
        {
            var result = await _store.CheckForUpdatesAsync();

            if (result.UpdateAvailable)
            {
                UpdateBar.Title = "È disponibile una nuova versione di Apri P7M";
                UpdateBar.Severity = InfoBarSeverity.Informational;
            }
            else if (result.CheckSucceeded)
            {
                UpdateBar.Title = "Nessun aggiornamento: hai già l'ultima versione";
                UpdateBar.Severity = InfoBarSeverity.Success;
            }
            else
            {
                UpdateBar.Title = "Il controllo automatico c'è solo nella versione del Microsoft Store. " +
                    "Se hai scaricato l'app dal sito, trovi le nuove versioni su aprip7m.it/download";
                UpdateBar.Severity = InfoBarSeverity.Informational;
            }

            // Il pulsante "Aggiorna da Microsoft Store" non serve quando sei già aggiornato.
            if (UpdateBar.ActionButton is Button action)
            {
                action.Visibility = !result.UpdateAvailable && result.CheckSucceeded
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }

            UpdateBar.IsOpen = true;
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private async void OpenStore_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _store.OpenStorePageForUpdateAsync();
        }
        catch
        {
            // Un link che non si apre non deve far cadere l'app.
        }
    }

    private async void OpenGitHub_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await Launcher.LaunchUriAsync(new Uri("https://github.com/luigiplacidi/ApriP7M"));
        }
        catch
        {
            // Un link che non si apre non deve far cadere l'app.
        }
    }
}
