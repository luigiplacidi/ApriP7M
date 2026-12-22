using System.Globalization;
using System.Text;

using ApriP7M.Core.Invoice;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Riepilogo CSV dei documenti elaborati: una riga per documento, con i dati di
/// testata della fattura, il file prodotto e l'esito.
///
/// Il separatore è il punto e virgola, quello che Excel italiano si aspetta, e
/// il file esce in UTF-8 con BOM così accenti e simboli si aprono correttamente
/// con un doppio clic. Funzione pura: nessun accesso al disco.
/// </summary>
public static class BatchCsvExporter
{
    internal const char Separator = ';';
    internal const string NewLine = "\r\n";

    internal static readonly string[] Header =
    [
        "Data", "Fornitore", "P.IVA fornitore", "Cliente", "P.IVA/C.F. cliente", "Numero", "Tipo",
        "Imponibile", "IVA", "Totale", "Valuta",
        "File prodotto", "Esito", "Messaggio"
    ];

    /// <summary>
    /// Una cella del riepilogo. <see cref="AsText"/> impedisce a Excel di
    /// "interpretarla": un numero fattura "1/2026" diventerebbe una data e una
    /// partita IVA "01234567890" perderebbe lo zero iniziale.
    /// </summary>
    private readonly record struct Cell(string Value, bool AsText = false)
    {
        public static implicit operator Cell(string value) => new(value);
    }

    /// <summary>
    /// Riepilogo come testo CSV.
    /// <paramref name="onlyInvoices"/>: con true restano solo i documenti di cui
    /// abbiamo i dati di fattura. Le righe senza (un PDF qualsiasi, un file
    /// rovinato) sono rumore in un foglio destinato alla contabilità.
    /// </summary>
    public static string ToCsv(BatchConversionResult result, bool onlyInvoices = false)
    {
        ArgumentNullException.ThrowIfNull(result);
        return ToCsv(result.Items, onlyInvoices);
    }

    /// <summary>Riepilogo di un elenco di esiti come testo CSV.</summary>
    public static string ToCsv(IEnumerable<BatchItemResult> items, bool onlyInvoices = false)
    {
        ArgumentNullException.ThrowIfNull(items);

        var builder = new StringBuilder();
        AppendRow(builder, Header.Select(h => (Cell)h).ToList());

        foreach (var row in BuildRows(items, onlyInvoices))
        {
            AppendRow(builder,
            [
                row.Date,
                row.Supplier,
                new Cell(row.SupplierVat, AsText: true),
                row.Customer,
                new Cell(row.CustomerId, AsText: true),
                new Cell(row.Number, AsText: true),
                row.Type,
                row.Taxable.Csv,
                row.Tax.Csv,
                row.Total.Csv,
                row.Currency,
                row.File,
                row.Status,
                row.Message
            ]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Un importo del riepilogo: il testo come esce nel CSV e, se è davvero un
    /// numero, il valore (con il segno già applicato) per il foglio .xlsx.
    /// </summary>
    internal readonly record struct ListAmount(string Csv, decimal? Number);

    /// <summary>
    /// Una riga dell'elenco, uguale per CSV e .xlsx: i due file si costruiscono
    /// da qui, così non possono dire cose diverse. <see cref="DateValue"/> è la
    /// data se è una data vera (aaaa-mm-gg), altrimenti resta solo il testo.
    /// <see cref="CustomerId"/> è la P.IVA del cliente o, se manca, il suo codice fiscale.
    /// </summary>
    internal sealed record ListRow(
        string Date, DateOnly? DateValue, string Supplier, string SupplierVat,
        string Customer, string CustomerId, string Number, string Type,
        ListAmount Taxable, ListAmount Tax, ListAmount Total, string Currency,
        string File, string Status, string Message);

    /// <summary>Le righe dell'elenco, con le stesse regole del CSV.</summary>
    internal static List<ListRow> BuildRows(IEnumerable<BatchItemResult> items, bool onlyInvoices)
    {
        ArgumentNullException.ThrowIfNull(items);

        var rows = new List<ListRow>();
        foreach (var item in items)
        {
            // Con onlyInvoices contano solo i documenti convertiti in questo
            // giro: un "già convertito" (da un giro precedente) non ha fatto
            // niente ora e non deve finire risommato nel nuovo elenco.
            if (onlyInvoices && (item.Invoice is null || item.Status != BatchItemStatus.Converted))
            {
                continue;
            }

            // Un file con più fatture (lotto) dà una riga per fattura: ognuna con
            // la sua data, il suo tipo e i suoi importi.
            List<InvoiceSummary?> invoices = item.Invoice?.Bodies is { Count: > 1 } bodies
                ? [.. bodies]
                : [item.Invoice];

            foreach (var invoice in invoices)
            {
                // Le note di credito riducono il dovuto: con il segno meno le somme
                // in Excel tornano giuste.
                var negate = invoice?.IsCreditNote == true;
                var date = FormatDate(invoice?.Date);

                rows.Add(new ListRow(
                    date,
                    DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                        ? d : null,
                    invoice?.SupplierName ?? "",
                    invoice?.SupplierVatNumber ?? "",
                    invoice?.CustomerName.Trim() ?? "",
                    CustomerId(invoice),
                    invoice?.Number ?? "",
                    DocumentTypeLabel(invoice?.DocumentType),
                    Amount(invoice?.TaxableAmount, negate),
                    Amount(invoice?.Tax, negate),
                    Amount(invoice?.TotalAmount, negate),
                    invoice?.Currency ?? "",
                    OutputFileName(item),
                    BatchStatusText.Label(item.Status),
                    Message(item, invoice)));
            }
        }

        return rows;
    }

    /// <summary>
    /// Chi riceve la fattura: la P.IVA, altrimenti il codice fiscale (stessa
    /// scelta di <see cref="InvoiceIdentity"/>); vuoto se mancano entrambi.
    /// </summary>
    private static string CustomerId(InvoiceSummary? invoice)
    {
        var vat = invoice?.CustomerVatNumber.Trim() ?? "";
        return vat.Length > 0 ? vat : invoice?.CustomerTaxCode.Trim() ?? "";
    }

    /// <summary>
    /// Solo la data, senza orario né fuso: alcune fatture scrivono
    /// "2026-09-15T00:00:00" o "2026-09-15+02:00" invece di "2026-09-15", e in
    /// una colonna Excel la cella deve restare una data che si ordina. Stessa
    /// regola del nome del PDF.
    /// </summary>
    private static string FormatDate(string? date) => InvoiceFileNaming.DateOnly(date);

    /// <summary>"Nota di credito (TD04)": a parole, con il codice per chi lo usa.</summary>
    private static string DocumentTypeLabel(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return "";
        }

        var label = FatturaPaCodes.DocumentType(code);
        return string.Equals(label, code.Trim(), StringComparison.OrdinalIgnoreCase)
            ? code.Trim()
            : $"{label} ({code.Trim()})";
    }

    /// <summary>Nota aggiunta al messaggio quando gli importi della fattura non tornano.</summary>
    public const string AmountsIncompleteNote = "Importi incompleti: controllare la fattura";

    /// <summary>
    /// Nota aggiunta al messaggio quando la fattura non indica il totale
    /// (ImportoTotaleDocumento è facoltativo): la cella resta vuota e la somma
    /// della colonna in Excel verrebbe più bassa senza che nessuno se ne accorga.
    /// </summary>
    public const string TotalMissingNote = "Totale non indicato nella fattura";

    /// <summary>
    /// Nome suggerito per il file del riepilogo, con la data passata dal
    /// chiamante (es. <c>elenco-fatture-2026-09-23.csv</c>). Funzione pura.
    /// </summary>
    public static string SuggestFileName(DateTime date)
        => "elenco-fatture-" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv";

    /// <summary>
    /// Riepilogo come byte pronti da scrivere su file: UTF-8 con BOM, perché
    /// senza BOM Excel su Windows sbaglia la codifica degli accenti.
    /// </summary>
    public static byte[] ToCsvBytes(BatchConversionResult result, bool onlyInvoices = false)
    {
        ArgumentNullException.ThrowIfNull(result);

        var csv = ToCsv(result, onlyInvoices);
        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(csv);

        var bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);
        return bytes;
    }

    /// <summary>
    /// Importo pronto per Excel italiano: virgola decimale e nessuna divisa
    /// attaccata, così la colonna resta numerica e ci si possono fare le somme.
    /// La divisa sta in una colonna sua.
    ///
    /// <para>
    /// La sostituzione avviene solo dopo aver verificato che il valore sia
    /// davvero un numero (formato FatturaPA, punto decimale): un testo qualsiasi
    /// viene lasciato intatto invece di essere storpiato.
    /// </para>
    /// </summary>
    private static ListAmount Amount(string? amount, bool negate)
    {
        var text = FormatAmount(amount, negate);
        return !string.IsNullOrWhiteSpace(amount)
            && decimal.TryParse(amount.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var n)
            ? new ListAmount(text, negate && n > 0 ? -n : n)
            : new ListAmount(text, null);
    }

    private static string FormatAmount(string? amount, bool negate = false)
    {
        if (string.IsNullOrWhiteSpace(amount))
        {
            return "";
        }

        var value = amount.Trim();
        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
        {
            return value;
        }

        if (negate && number > 0)
        {
            // Nota di credito: sempre negativa, anche se nell'XML è scritta positiva.
            value = "-" + value;
        }

        return value.Replace('.', ',');
    }

    /// <summary>
    /// Messaggio della riga, con la nota sugli importi incompleti quando una
    /// voce della fattura non era un numero, e quella sul totale quando la
    /// fattura non lo indica: in entrambi i casi la somma in Excel sarebbe
    /// sbagliata senza che nessuno se ne accorga. Il totale non si calcola:
    /// imponibile + IVA non tiene conto di bollo, arrotondamenti e ritenute.
    /// </summary>
    private static string Message(BatchItemResult item, InvoiceSummary? invoice)
    {
        var message = item.ErrorMessage ?? "";
        if (invoice?.AmountsIncomplete == true)
        {
            message = Append(message, AmountsIncompleteNote);
        }

        if (invoice is not null && string.IsNullOrWhiteSpace(invoice.TotalAmount))
        {
            message = Append(message, TotalMissingNote);
        }

        return message;

        // Le note non finiscono con il punto: fra due note ci vuole un separatore.
        static string Append(string text, string note)
            => text.Length == 0 ? note
                : text.EndsWith('.') ? text + " " + note
                : text + ". " + note;
    }

    /// <summary>
    /// Solo il nome del PDF prodotto, non il percorso completo: la cartella la
    /// conosce già chi ha lanciato la conversione. Il percorso arriva da
    /// Path.Combine, quindi separiamo su entrambi i separatori per non dipendere
    /// dall'OS su cui girano i test.
    /// </summary>
    private static string OutputFileName(BatchItemResult item)
    {
        var path = item.OutputPath;
        if (string.IsNullOrEmpty(path))
        {
            return "";
        }

        var separator = path.LastIndexOfAny(['/', '\\']);
        return separator >= 0 ? path[(separator + 1)..] : path;
    }

    private static void AppendRow(StringBuilder builder, IReadOnlyList<Cell> fields)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(Separator);
            }
            builder.Append(fields[i].AsText ? EscapeAsText(fields[i].Value) : Escape(fields[i].Value));
        }

        builder.Append(NewLine);
    }

    /// <summary>
    /// Cella che Excel deve tenere come testo: la forma <c>="valore"</c>. È
    /// sicura perché dal valore si tolgono virgolette e caratteri di controllo,
    /// quindi non può uscire dalla stringa e diventare una formula vera.
    /// </summary>
    private static string EscapeAsText(string? value)
    {
        var clean = new StringBuilder();
        foreach (var c in value ?? string.Empty)
        {
            if (c != '"' && !char.IsControl(c))
            {
                clean.Append(c);
            }
        }

        if (clean.Length == 0)
        {
            return "";
        }

        var formula = "=\"" + clean + "\"";
        return '"' + formula.Replace("\"", "\"\"") + '"';
    }

    /// <summary>
    /// Numero semplice, eventualmente negativo, con punto o virgola decimale
    /// ("-12.50", "-12,50", "-3"). Controllo a mano, senza cultura: qualunque
    /// altra cosa dopo il "-" (lettere, operatori, parentesi) non è un numero.
    /// </summary>
    private static bool IsPlainNumber(string field)
    {
        var i = field[0] == '-' ? 1 : 0;
        var digits = 0;
        var separators = 0;

        for (; i < field.Length; i++)
        {
            var c = field[i];
            if (c is >= '0' and <= '9')
            {
                digits++;
            }
            else if (c is '.' or ',' && digits > 0 && separators == 0 && i < field.Length - 1)
            {
                separators++;
            }
            else
            {
                return false;
            }
        }

        return digits > 0;
    }

    internal static string Escape(string? value)
    {
        var field = value ?? string.Empty;

        // Un campo che inizia con "=", "+", "@", tabulazione o ritorno a capo
        // verrebbe interpretato come formula dal foglio di calcolo: lo
        // neutralizziamo con un apice. Lo stesso per il "-", tranne quando il
        // campo è un numero (un importo negativo è legittimo e deve restare numero).
        if (field.Length > 0 &&
            (field[0] is '=' or '+' or '@' or '\t' or '\r' || (field[0] == '-' && !IsPlainNumber(field))))
        {
            field = "'" + field;
        }

        // Tra virgolette anche con virgola e tabulazione: se il file viene aperto
        // con un programma che usa la virgola come separatore (Excel in inglese,
        // LibreOffice), un campo non si spezza in due e non diventa una formula.
        var needsQuotes = field.Contains(Separator)
            || (field.Contains(',') && !IsPlainNumber(field))
            || field.Contains('\t')
            || field.Contains('"')
            || field.Contains('\n')
            || field.Contains('\r');

        return needsQuotes ? '"' + field.Replace("\"", "\"\"") + '"' : field;
    }
}
