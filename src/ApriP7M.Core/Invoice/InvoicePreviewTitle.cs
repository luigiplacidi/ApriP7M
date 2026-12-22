using System.Globalization;

namespace ApriP7M.Core.Invoice;

/// <summary>
/// Titolo dell'anteprima documento per le fatture: "{Fornitore} · n. {Numero} ·
/// {data}". Un pezzo mancante viene semplicemente omesso (niente "· ·" vuoti):
/// chi riceve una fattura senza numero vede comunque fornitore e data, non un
/// titolo rotto. La data si mostra come "gg/mm/aaaa" quando è nel formato ISO
/// della FatturaPA ("aaaa-mm-gg"); altrimenti si mostra com'è nell'XML, perché
/// un formato diverso dall'ISO è già un'eccezione e reinventarlo rischierebbe
/// di fraintenderlo.
/// Riguarda solo il titolo dell'anteprima: non tocca i nomi dei file generati
/// dalla conversione in blocco (<see cref="ApriP7M.Core.Batch.InvoiceFileNaming"/>,
/// che ha le sue regole per i nomi su disco).
/// </summary>
public static class InvoicePreviewTitle
{
    /// <summary>Costruisce il titolo. Vuoto se la fattura non ha alcun dato utilizzabile.</summary>
    public static string Build(InvoiceSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        var parts = new List<string>(3);

        if (!string.IsNullOrWhiteSpace(summary.SupplierName))
        {
            parts.Add(summary.SupplierName.Trim());
        }

        if (!string.IsNullOrWhiteSpace(summary.Number))
        {
            parts.Add($"n. {summary.Number.Trim()}");
        }

        var date = FormatDate(summary.Date);
        if (date.Length > 0)
        {
            parts.Add(date);
        }

        return string.Join(" · ", parts);
    }

    private static string FormatDate(string? raw)
    {
        return InvoiceDateFormat.ToItalian(raw);
    }
}
