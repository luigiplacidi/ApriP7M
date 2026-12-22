using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ApriP7M.App.Services;

/// <summary>
/// I dialoghi stanno fuori dalla pagina e prenderebbero il tema di Windows:
/// con l'app in chiaro e Windows in scuro conferme e avvisi si aprivano neri.
/// Prima di mostrarli si dà loro il tema scelto nell'app (quello della radice
/// della finestra, vedi App.ApplyTheme). "Come Windows" resta Default.
/// </summary>
internal static class DialogTheme
{
    /// <summary>Va chiamato dopo aver impostato XamlRoot, subito prima di ShowAsync.</summary>
    public static ContentDialog FollowAppTheme(this ContentDialog dialog)
    {
        dialog.RequestedTheme = (dialog.XamlRoot?.Content as FrameworkElement)?.RequestedTheme ?? ElementTheme.Default;
        return dialog;
    }
}
