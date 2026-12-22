using System.Globalization;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Quando scrivere l'"Elenco fatture per Excel" accanto ai PDF e con che nome.
/// Decisione pura, senza disco: la pagina la usa così com'è.
/// </summary>
public static class BatchCsvPolicy
{
    /// <summary>
    /// true se l'elenco ha almeno una riga: una fattura convertita in questo
    /// giro (le stesse righe di <see cref="BatchCsvExporter.ToCsv(BatchConversionResult, bool)"/>
    /// con <c>onlyInvoices</c>). Un foglio con la sola intestazione, quando
    /// tutto era già fatto o c'erano solo PDF, farebbe pensare a un errore.
    /// </summary>
    public static bool ShouldWrite(BatchConversionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return result.Items.Any(i => i.Status == BatchItemStatus.Converted && i.Invoice is not null);
    }

    /// <summary>
    /// Nome dell'elenco: <c>elenco-fatture-aaaa-mm-gg.csv</c>, oppure
    /// <c>elenco-fatture-aaaa-mm-gg-parziale.csv</c> se il giro è stato
    /// interrotto. Così chi lo apre dopo sa che mancano i documenti non ancora
    /// fatti, invece di prenderlo per l'elenco completo. Se il nome è già
    /// occupato il chiamante lo rende unico come sempre (" (2)").
    /// </summary>
    public static string FileName(BatchConversionResult result, DateTime date)
    {
        ArgumentNullException.ThrowIfNull(result);

        return result.Canceled
            ? "elenco-fatture-" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "-parziale.csv"
            : BatchCsvExporter.SuggestFileName(date);
    }

    /// <summary>
    /// Come <see cref="FileName"/> ma per il foglio Excel:
    /// <c>elenco-fatture-aaaa-mm-gg.xlsx</c> (o <c>-parziale.xlsx</c>).
    /// </summary>
    public static string XlsxFileName(BatchConversionResult result, DateTime date)
    {
        ArgumentNullException.ThrowIfNull(result);

        return InvoiceListXlsx.SuggestFileName(date, result.Canceled);
    }
}
