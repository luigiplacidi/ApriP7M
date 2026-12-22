namespace ApriP7M.Core.Ui;

/// <summary>
/// Decide se una riga di pulsanti va messa in colonna. La larghezza della
/// finestra non basta: chi usa "Dimensione del testo" di Windows (fino a 225%)
/// ingrandisce i caratteri ma non la finestra, e la riga esce dal bordo. Qui si
/// guarda lo spazio davvero disponibile nel contenitore e la scala del testo.
/// </summary>
public static class ButtonRowLayout
{
    /// <summary>Da questa scala del testo in su si va sempre in colonna.</summary>
    public const double LargeTextScale = 1.5;

    /// <param name="textScale">Scala del testo di Windows (1.0 = 100%).</param>
    /// <param name="availableWidth">Larghezza del contenitore in pixel; 0 se non ancora misurata.</param>
    /// <param name="neededWidthAtNormalText">Larghezza che la riga occupa a testo normale.</param>
    public static bool ShouldStack(double textScale, double availableWidth, double neededWidthAtNormalText)
    {
        var scale = Math.Max(1.0, textScale);
        if (scale >= LargeTextScale)
        {
            return true;
        }

        // Non ancora misurata: si tiene la riga, la misura successiva decide.
        if (availableWidth <= 0)
        {
            return false;
        }

        return neededWidthAtNormalText * scale > availableWidth;
    }
}
