using ApriP7M.Core.Ui;
using Microsoft.UI.Xaml;
using Windows.UI.ViewManagement;

namespace ApriP7M.App.Services;

/// <summary>
/// Collega una riga di pulsanti alla regola <see cref="ButtonRowLayout"/>: guarda
/// la larghezza reale del contenitore (non quella della finestra, che comprende
/// il riquadro del menu) e la dimensione del testo di Windows, con
/// aggiornamento quando l'utente la cambia mentre l'app è aperta.
/// Scelta rispetto a un contenitore che va a capo da solo: in WinUI non c'è un
/// WrapPanel nativo, e la colonna dà pulsanti tutti larghi uguali, più facili da
/// colpire e da leggere per chi usa un testo grande.
/// </summary>
internal static class AdaptiveButtonRow
{
    /// <summary>
    /// <paramref name="host"/> è il contenitore di cui si misura la larghezza,
    /// <paramref name="neededWidth"/> quanto spazio serve alla riga a testo
    /// normale, <paramref name="apply"/> riceve true quando va messa in colonna.
    /// Restituisce l'azione che ripete il calcolo (per quando cambia ciò che serve).
    /// </summary>
    public static Action Attach(FrameworkElement host, Func<double> neededWidth, Action<bool> apply)
        => Watch(host, scale => apply(ButtonRowLayout.ShouldStack(scale, host.ActualWidth, neededWidth())));

    /// <summary>
    /// Chiama <paramref name="update"/> (con la scala del testo di Windows) quando
    /// cambia la larghezza del contenitore e quando l'utente cambia la dimensione
    /// del testo. Per chi misura da sé i pulsanti. Restituisce l'azione che ripete il calcolo.
    /// </summary>
    public static Action Watch(FrameworkElement host, Action<double> update)
    {
        UISettings? settings = null;
        Windows.Foundation.TypedEventHandler<UISettings, object>? changed = null;

        void Update()
        {
            try
            {
                update(CurrentTextScale(settings));
            }
            catch
            {
                // Un calcolo di impaginazione non deve mai far cadere la pagina.
            }
        }

        host.SizeChanged += (_, _) => Update();

        host.Loaded += (_, _) =>
        {
            try
            {
                settings = new UISettings();
                // L'evento arriva da un altro thread: si torna a quello dell'interfaccia.
                changed = (_, _) => host.DispatcherQueue.TryEnqueue(Update);
                settings.TextScaleFactorChanged += changed;
            }
            catch
            {
                settings = null;
            }

            Update();
        };

        host.Unloaded += (_, _) =>
        {
            if (settings is not null && changed is not null)
            {
                settings.TextScaleFactorChanged -= changed;
            }

            settings = null;
            changed = null;
        };

        return Update;
    }

    private static double CurrentTextScale(UISettings? settings)
    {
        try
        {
            return settings?.TextScaleFactor ?? new UISettings().TextScaleFactor;
        }
        catch
        {
            return 1.0;
        }
    }
}
