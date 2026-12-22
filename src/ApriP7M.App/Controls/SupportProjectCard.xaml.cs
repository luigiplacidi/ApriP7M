using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ApriP7M.App.Controls;

/// <summary>
/// Rimando breve al sostegno del progetto, usato in "Informazioni e aiuto".
/// Il resto (perché l'app è gratis, a cosa servono le donazioni, i pulsanti
/// per offrire un caffè o lasciare una recensione) sta nella pagina dedicata
/// "Sostieni Apri P7M", raggiungibile anche dal menu principale.
/// </summary>
public sealed partial class SupportProjectCard : UserControl
{
    public SupportProjectCard()
    {
        InitializeComponent();

        // Testo e pulsante in colonna se lo spazio non basta o il testo di Windows è grande.
        Services.AdaptiveButtonRow.Attach(
            this,
            () => 850,
            stack =>
            {
                SupportCardGrid.Orientation = stack ? Orientation.Vertical : Orientation.Horizontal;
                SupportLinkButton.HorizontalAlignment = stack ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
            });
    }

    private void GoToSupportPage_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is MainWindow window)
        {
            window.NavigateTo("support");
        }
    }
}
