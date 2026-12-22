namespace ApriP7M.Core.Invoice;

/// <summary>
/// Poche informazioni di testata di una fattura, quelle che servono a dare un
/// nome sensato al PDF prodotto e a compilare il riepilogo CSV. I valori sono
/// le stringhe lette dall'XML, senza riformattazioni: la FatturaPA è già
/// normalizzata (data ISO, importi con il punto decimale) e reinterpretarla
/// qui rischierebbe di alterare i dati.
/// </summary>
public sealed class InvoiceSummary
{
    /// <summary>Denominazione del cedente/prestatore (chi emette la fattura).</summary>
    public string SupplierName { get; init; } = "";

    /// <summary>Numero del documento (Numero), es. "2026/001".</summary>
    public string Number { get; init; } = "";

    /// <summary>Data del documento (Data), normalmente in formato ISO "aaaa-mm-gg".</summary>
    public string Date { get; init; } = "";

    /// <summary>Importo totale del documento (ImportoTotaleDocumento), può mancare.</summary>
    public string TotalAmount { get; init; } = "";

    /// <summary>Divisa (Divisa), es. "EUR".</summary>
    public string Currency { get; init; } = "";

    /// <summary>Tipo documento (TipoDocumento), es. "TD01".</summary>
    public string DocumentType { get; init; } = "";

    /// <summary>Partita IVA del cedente/prestatore, quando presente.</summary>
    public string SupplierVatNumber { get; init; } = "";

    /// <summary>
    /// Codice fiscale del cedente/prestatore, quando presente: identifica il
    /// fornitore che non ha partita IVA (vedi <see cref="Batch.InvoiceIdentity"/>).
    /// </summary>
    public string SupplierTaxCode { get; init; } = "";

    /// <summary>
    /// Denominazione (o nome e cognome) del cessionario/committente, chi riceve
    /// la fattura: per la colonna "Cliente" dell'Elenco fatture.
    /// </summary>
    public string CustomerName { get; init; } = "";

    /// <summary>Partita IVA del cessionario/committente (chi riceve la fattura), quando presente.</summary>
    public string CustomerVatNumber { get; init; } = "";

    /// <summary>Codice fiscale del cessionario/committente, quando presente.</summary>
    public string CustomerTaxCode { get; init; } = "";

    /// <summary>
    /// Totale imponibile: somma degli ImponibileImporto del riepilogo IVA, su
    /// tutti i corpi del file.
    /// Vuoto se il dato manca o non è interpretabile come numero.
    /// </summary>
    public string TaxableAmount { get; init; } = "";

    /// <summary>Totale imposta: somma delle Imposta del riepilogo IVA, su tutti i corpi.</summary>
    public string Tax { get; init; } = "";

    /// <summary>
    /// Quanti corpi documento (fatture) contiene il file: più di uno per un lotto.
    /// </summary>
    public int DocumentCount { get; init; } = 1;

    /// <summary>
    /// true se almeno un importo letto dall'XML non era un numero (o mancava in
    /// un lotto): imponibile, IVA o totale sono allora incompleti e vanno
    /// controllati sulla fattura. Nel riepilogo CSV compare una nota.
    /// </summary>
    public bool AmountsIncomplete { get; init; }

    /// <summary>
    /// Numero del primo corpo, senza l'indicazione "(+N)" dei lotti: è quello
    /// che finisce nel nome del PDF.
    /// </summary>
    internal string? FirstNumber { get; init; }

    /// <summary>
    /// Una voce per ogni fattura contenuta nel file, ciascuna con la sua data,
    /// il suo numero, il suo tipo e i suoi importi. Con una sola fattura
    /// contiene solo quella. Serve al riepilogo per Excel: in un lotto ogni
    /// fattura ha la sua riga (una nota di credito mescolata alle fatture non
    /// deve finire sommata con loro).
    /// </summary>
    public IReadOnlyList<InvoiceSummary> Bodies { get; init; } = [];

    /// <summary>
    /// true se è una nota di credito (TD04, o TD08 per il regime semplificato):
    /// gli importi vanno sottratti.
    /// </summary>
    public bool IsCreditNote
    {
        get
        {
            var type = DocumentType.Trim();
            return type.Equals("TD04", StringComparison.OrdinalIgnoreCase)
                || type.Equals("TD08", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>true quando non c'è alcun dato utilizzabile.</summary>
    public bool IsEmpty =>
        SupplierName.Length == 0 && Number.Length == 0 && Date.Length == 0;

    /// <summary>
    /// Ricava il riepilogo da una fattura già interpretata. Un XML può contenere
    /// più corpi documento (lotto di fatture): il PDF di cortesia li rende tutti.
    /// Data, numero e tipo sono quelli del primo corpo, che identifica il file
    /// agli occhi di chi lo riceve; il numero segnala gli altri corpi con "(+N)"
    /// (es. "2026/001 (+2)"). Imponibile, IVA e totale sono invece la somma di
    /// tutti i corpi, altrimenti un lotto risulterebbe sottostimato.
    /// </summary>
    public static InvoiceSummary? FromInvoice(InvoiceModel? invoice)
    {
        if (invoice?.Documents is not { Count: > 0 } documents)
        {
            return null;
        }

        var first = documents[0];
        var incomplete = false;

        var taxable = Sum(documents.SelectMany(d => d.VatSummaries).Select(v => v.TaxableAmount),
            ref incomplete);
        var tax = Sum(documents.SelectMany(d => d.VatSummaries).Select(v => v.Tax),
            ref incomplete);

        // Il totale del documento è facoltativo: se non c'è in nessun corpo
        // resta vuoto e non è un errore. Con un solo corpo resta la stringa
        // dell'XML, com'era; in un lotto si sommano i corpi, e un corpo senza
        // totale rende la somma incompleta.
        string total;
        if (documents.All(d => string.IsNullOrWhiteSpace(d.TotalAmount)))
        {
            total = "";
        }
        else if (documents.Count == 1)
        {
            total = first.TotalAmount;
            if (!TryParseAmount(total, out _))
            {
                incomplete = true;
            }
        }
        else
        {
            total = Sum(documents.Select(d => d.TotalAmount), ref incomplete);
        }

        var number = first.Number ?? "";
        if (documents.Count > 1)
        {
            var others = (documents.Count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            number = number.Length > 0 ? $"{number} (+{others})" : $"(+{others})";
        }

        return new InvoiceSummary
        {
            SupplierName = invoice.Supplier.Name ?? "",
            SupplierVatNumber = invoice.Supplier.VatNumber ?? "",
            SupplierTaxCode = invoice.Supplier.FiscalCode ?? "",
            CustomerName = invoice.Customer.Name ?? "",
            CustomerVatNumber = invoice.Customer.VatNumber ?? "",
            CustomerTaxCode = invoice.Customer.FiscalCode ?? "",
            Number = number,
            FirstNumber = first.Number ?? "",
            Date = first.Date ?? "",
            TotalAmount = total,
            Currency = first.Currency ?? "",
            DocumentType = first.DocumentType ?? "",
            TaxableAmount = taxable,
            Tax = tax,
            DocumentCount = documents.Count,
            AmountsIncomplete = incomplete,
            Bodies = documents.Select(d => ForBody(invoice, d)).ToList()
        };
    }

    /// <summary>Riepilogo di una sola fattura del file, con i suoi importi.</summary>
    private static InvoiceSummary ForBody(InvoiceModel invoice, InvoiceDocument document)
    {
        var incomplete = false;
        var taxable = Sum(document.VatSummaries.Select(v => v.TaxableAmount), ref incomplete);
        var tax = Sum(document.VatSummaries.Select(v => v.Tax), ref incomplete);

        var total = document.TotalAmount ?? "";
        if (total.Length > 0 && !TryParseAmount(total, out _))
        {
            incomplete = true;
        }

        return new InvoiceSummary
        {
            SupplierName = invoice.Supplier.Name ?? "",
            SupplierVatNumber = invoice.Supplier.VatNumber ?? "",
            SupplierTaxCode = invoice.Supplier.FiscalCode ?? "",
            CustomerName = invoice.Customer.Name ?? "",
            CustomerVatNumber = invoice.Customer.VatNumber ?? "",
            CustomerTaxCode = invoice.Customer.FiscalCode ?? "",
            Number = document.Number ?? "",
            FirstNumber = document.Number ?? "",
            Date = document.Date ?? "",
            TotalAmount = total,
            Currency = document.Currency ?? "",
            DocumentType = document.DocumentType ?? "",
            TaxableAmount = taxable,
            Tax = tax,
            DocumentCount = 1,
            AmountsIncomplete = incomplete
        };
    }

    /// <summary>
    /// Somma importi scritti come nella FatturaPA (punto decimale, cultura
    /// invariante). Le voci non interpretabili non entrano nella somma ma
    /// accendono <paramref name="incomplete"/>, così il problema resta visibile;
    /// lo stesso vale per le voci vuote, che qui sono obbligatorie. Se non
    /// resta nessuna voce il risultato è vuoto, così non inventiamo uno zero che
    /// non c'è.
    /// </summary>
    private static string Sum(IEnumerable<string?> amounts, ref bool incomplete)
    {
        decimal total = 0;
        var found = false;

        foreach (var amount in amounts)
        {
            if (string.IsNullOrWhiteSpace(amount))
            {
                incomplete = true;
                continue;
            }

            if (TryParseAmount(amount, out var value))
            {
                total += value;
                found = true;
            }
            else
            {
                incomplete = true;
            }
        }

        return found
            ? total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            : "";
    }

    private static bool TryParseAmount(string amount, out decimal value)
        => decimal.TryParse(amount.Trim(), System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out value);
}
