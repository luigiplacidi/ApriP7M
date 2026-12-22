namespace ApriP7M.Core.Ui;

/// <summary>Come disporre promemoria e pulsanti del piede dell'anteprima.</summary>
public enum FooterLayout
{
    /// <summary>Promemoria a sinistra, pulsanti in riga a destra.</summary>
    Beside,

    /// <summary>Promemoria sopra, pulsanti in riga sotto.</summary>
    HintAbove,

    /// <summary>Promemoria sopra, pulsanti uno sotto l'altro.</summary>
    Column
}

/// <summary>
/// Decide in base alla larghezza MISURATA dei pulsanti (non a costanti): i
/// pulsanti restano in riga alla loro larghezza naturale e vanno in colonna
/// solo se non ci stanno. Il testo grande allarga i pulsanti misurati, quindi
/// il caso si risolve da solo.
/// </summary>
public static class FooterLayoutRules
{
    public static FooterLayout Decide(
        double availableWidth, double buttonsNaturalWidth, double hintMinWidth, bool hasHint, double spacing)
    {
        // Non ancora misurato: si tiene la riga, la misura successiva decide.
        if (availableWidth <= 0)
        {
            return FooterLayout.Beside;
        }

        if (buttonsNaturalWidth > availableWidth)
        {
            return FooterLayout.Column;
        }

        if (!hasHint || buttonsNaturalWidth + spacing + hintMinWidth <= availableWidth)
        {
            return FooterLayout.Beside;
        }

        return FooterLayout.HintAbove;
    }
}
