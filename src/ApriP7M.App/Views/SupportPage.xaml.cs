using ApriP7M.App.Services;
using ApriP7M.Store;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace ApriP7M.App.Views;

/// <summary>
/// Pagina dedicata al sostegno del progetto: perché l'app è gratuita, a cosa
/// servono le donazioni (facoltative) e l'interruttore per non vedere più gli
/// inviti sparsi nell'app. Raggiungibile dal menu, non solo dopo un uso.
/// </summary>
public sealed partial class SupportPage : Page
{
    private readonly IStoreService _store = new MicrosoftStoreService();
    private bool _initializing;

    public SupportPage()
    {
        InitializeComponent();

        // Pulsanti del caffè in colonna se lo spazio non basta o il testo di Windows è grande.
        AdaptiveButtonRow.Attach(
            this,
            () => 560,
            stack => DonationButtonsPanel.Orientation = stack ? Orientation.Vertical : Orientation.Horizontal);

        if (DonationLinks.HasSatispay)
        {
            SatispayButton.Visibility = Visibility.Visible;
        }

        _initializing = true;
        InviteToggle.IsOn = !App.Settings.SupportPromptOptOut;
        _initializing = false;
    }

    private async void Donate_Click(object sender, RoutedEventArgs e)
        => await OpenLinkAsync(DonationLinks.PayPal);

    private async void Satispay_Click(object sender, RoutedEventArgs e)
        => await OpenLinkAsync(DonationLinks.Satispay);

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

    private async void Review_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _store.RequestReviewAsync();
        }
        catch
        {
            // Un link che non si apre non deve far cadere l'app.
        }
    }

    private void InviteToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        // L'interruttore comanda lo stesso opt-out usato da tutti gli inviti
        // sparsi nell'app (anteprima, conversione in blocco): "Attivo" vuol
        // dire "si può propormi ogni tanto", non "sto facendo una donazione".
        App.Settings.SupportPromptOptOut = !InviteToggle.IsOn;
        App.SaveSettings();
    }
}
