namespace ApriP7M.Core.Ui;

/// <summary>
/// Cosa dice la Home quando un file non si apre: un titolo sempre uguale,
/// senza colpe, e cosa fare adesso. Per i file probabilmente rovinati o
/// arrivati a metà prima il consiglio di riscaricarlo, poi la spiegazione
/// precisa solo se aggiunge qualcosa (vuoto, troppi archivi, non è una
/// fattura…): "danneggiato" o "non leggibile" lo dice già il consiglio, e
/// ripeterlo allungava il riquadro senza dire niente di nuovo. Per gli altri
/// motivi (file troppo grande, tipo non supportato, fattura semplificata…)
/// solo la spiegazione precisa, che dice già cosa succede: riscaricare non
/// servirebbe. Il codice dell'errore resta nei dettagli per l'assistenza.
/// </summary>
public static class OpenErrorText
{
    public const string Title = "Questo file non si riesce ad aprire";

    /// <summary>Consiglio per un file probabilmente rovinato o arrivato a metà.</summary>
    public const string DamagedAdvice =
        "Probabilmente è arrivato incompleto o rovinato: scaricalo di nuovo dalla PEC, " +
        "oppure chiedi a chi te l'ha mandato di inviarlo ancora.";

    /// <summary>Per un errore che non si sa spiegare: dove chiedere aiuto.</summary>
    public const string HelpLine = "Se ancora non va, scrivi a info@aprip7m.it.";

    /// <summary>Testo sotto il titolo per un errore inatteso, senza codice.</summary>
    public const string UnexpectedMessage = DamagedAdvice + "\n" + HelpLine;

    /// <summary>
    /// Testo sotto <see cref="Title"/>. <paramref name="detail"/> è il
    /// messaggio dell'errore (già in parole semplici): si mostra sempre,
    /// tranne quando ripete soltanto il consiglio (vedi <see cref="RepeatsAdvice"/>).
    /// </summary>
    public static string Message(ErrorCode code, string? detail)
    {
        var specific = detail?.Trim() ?? string.Empty;

        if (!LooksDamaged(code))
        {
            return specific.Length > 0 ? specific : DamagedAdvice;
        }

        return specific.Length > 0 && !RepeatsAdvice(specific) ? DamagedAdvice + "\n" + specific : DamagedAdvice;
    }

    /// <summary>
    /// true se la spiegazione dice solo "danneggiato" o "non leggibile", cioè
    /// quello che il consiglio dice già con "incompleto o rovinato".
    /// </summary>
    public static bool RepeatsAdvice(string detail) =>
        detail.Contains("danneggiat", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("non è leggibile", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("non si legge", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// true per i codici che di solito vogliono dire "file arrivato a metà o
    /// rovinato": vuoto, non leggibile, archivio danneggiato.
    /// </summary>
    public static bool LooksDamaged(ErrorCode code) => code is
        ErrorCode.EmptyFile or
        ErrorCode.NotValidCms or
        ErrorCode.CmsContentUnreadable or
        ErrorCode.TimestampedFileUnreadable or
        ErrorCode.InvoiceParseFailed or
        ErrorCode.ZipCorrupted or
        ErrorCode.Unexpected;
}
