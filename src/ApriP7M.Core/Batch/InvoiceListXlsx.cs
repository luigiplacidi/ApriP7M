using System.Globalization;

namespace ApriP7M.Core.Batch;

/// <summary>
/// L'"Elenco fatture per Excel" come foglio .xlsx vero: stesse righe del CSV
/// (vengono dallo stesso modello), ma con date e importi già in cella come
/// date e numeri, pronti da sommare e filtrare.
/// </summary>
public static class InvoiceListXlsx
{
    public const string SheetName = "Fatture";

    public static byte[] ToBytes(BatchConversionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var rows = BatchCsvExporter.BuildRows(result.Items, onlyInvoices: true)
            .Select(r => (IReadOnlyList<XlsxCell>)
            [
                r.DateValue is { } d ? new XlsxCell(XlsxCellKind.Date, Date: d) : Text(r.Date),
                Text(r.Supplier),
                Text(r.SupplierVat),
                Text(r.Customer),
                Text(r.CustomerId),
                Text(r.Number),
                Text(r.Type),
                Amount(r.Taxable),
                Amount(r.Tax),
                Amount(r.Total),
                Text(r.Currency),
                Text(r.File),
                Text(r.Status),
                Text(r.Message)
            ])
            .ToList();

        return XlsxWriter.Write(SheetName, BatchCsvExporter.Header, rows);
    }

    /// <summary>Nome suggerito: <c>elenco-fatture-aaaa-mm-gg.xlsx</c>, con "-parziale" se il giro è stato interrotto.</summary>
    public static string SuggestFileName(DateTime d, bool partial)
        => "elenco-fatture-" + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (partial ? "-parziale" : "") + ".xlsx";

    private static XlsxCell Text(string value) => new(XlsxCellKind.Text, Text: value);

    // Importo numerico se lo è; altrimenti il testo com'era (come nel CSV).
    private static XlsxCell Amount(BatchCsvExporter.ListAmount a)
        => a.Number is { } n ? new XlsxCell(XlsxCellKind.Number, Number: n) : Text(a.Csv);
}
