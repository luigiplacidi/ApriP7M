namespace ApriP7M.Core.Invoice;

/// <summary>
/// Modello dati minimo di una fattura elettronica (FatturaPA), estratto dall'XML
/// per generare la copia leggibile in PDF. Non è una rappresentazione completa
/// dello standard: copre i campi mostrati nel PDF di cortesia.
/// </summary>
public sealed class InvoiceModel
{
    public string FormatVersion { get; set; } = "";   // es. FPR12 / FPA12

    public Party Supplier { get; set; } = new();        // CedentePrestatore
    public Party Customer { get; set; } = new();        // CessionarioCommittente

    public List<InvoiceDocument> Documents { get; set; } = new();

    public List<EmbeddedAttachment> Attachments { get; set; } = new();
}

/// <summary>Una fattura singola (un blocco FatturaElettronicaBody).</summary>
public sealed class InvoiceDocument
{
    public string DocumentType { get; set; } = "";     // TipoDocumento (es. TD01)
    public string Number { get; set; } = "";           // Numero
    public string Date { get; set; } = "";             // Data
    public string Currency { get; set; } = "";         // Divisa
    public string TotalAmount { get; set; } = "";      // ImportoTotaleDocumento

    public List<InvoiceLine> Lines { get; set; } = new();
    public List<VatSummary> VatSummaries { get; set; } = new();

    // Dati che servono a chi deve pagare o registrare la fattura. Nel PDF
    // compaiono solo se presenti: una fattura senza questi dati esce identica
    // a quella di sempre.
    public List<Withholding> Withholdings { get; set; } = new();    // DatiRitenuta
    public List<PensionFund> PensionFunds { get; set; } = new();    // DatiCassaPrevidenziale
    public string StampDutyAmount { get; set; } = "";               // DatiBollo/ImportoBollo
    public List<string> Reasons { get; set; } = new();              // Causale
    public List<PaymentTerms> Payments { get; set; } = new();       // DatiPagamento
}

/// <summary>Ritenuta d'acconto o previdenziale (DatiRitenuta).</summary>
public sealed class Withholding
{
    public string Type { get; set; } = "";             // TipoRitenuta (RT01...)
    public string Amount { get; set; } = "";           // ImportoRitenuta
    public string Rate { get; set; } = "";             // AliquotaRitenuta
    public string PaymentReason { get; set; } = "";    // CausalePagamento
}

/// <summary>Contributo cassa previdenziale (DatiCassaPrevidenziale).</summary>
public sealed class PensionFund
{
    public string Type { get; set; } = "";             // TipoCassa (TC01...)
    public string Rate { get; set; } = "";             // AlCassa
    public string Amount { get; set; } = "";           // ImportoContributoCassa
}

/// <summary>Condizioni e dettagli di pagamento (DatiPagamento).</summary>
public sealed class PaymentTerms
{
    public string Conditions { get; set; } = "";       // CondizioniPagamento (TP01...)
    public List<PaymentDetail> Details { get; set; } = new();
}

public sealed class PaymentDetail
{
    public string Method { get; set; } = "";           // ModalitaPagamento (MP05...)
    public string DueDate { get; set; } = "";          // DataScadenzaPagamento
    public string Amount { get; set; } = "";           // ImportoPagamento
    public string Iban { get; set; } = "";             // IBAN
    public string Bank { get; set; } = "";             // IstitutoFinanziario
    public string Beneficiary { get; set; } = "";      // Beneficiario
}

public sealed class Party
{
    public string Name { get; set; } = "";             // Denominazione o Nome+Cognome
    public string VatNumber { get; set; } = "";        // IdFiscaleIVA
    public string FiscalCode { get; set; } = "";       // CodiceFiscale
    public string Address { get; set; } = "";          // Indirizzo + CAP + Comune + Prov
}

public sealed class InvoiceLine
{
    public string LineNumber { get; set; } = "";
    public string Description { get; set; } = "";
    public string Quantity { get; set; } = "";
    public string UnitPrice { get; set; } = "";
    public string TotalPrice { get; set; } = "";
    public string VatRate { get; set; } = "";
}

public sealed class VatSummary
{
    public string VatRate { get; set; } = "";
    public string TaxableAmount { get; set; } = "";    // ImponibileImporto
    public string Tax { get; set; } = "";              // Imposta
    public string Nature { get; set; } = "";           // Natura (N1...N7), per operazioni senza IVA
    public string Chargeability { get; set; } = "";    // EsigibilitaIVA (I, D, S = split payment)
}

/// <summary>Allegato incorporato nell'XML (Allegati/Attachment, base64).</summary>
public sealed class EmbeddedAttachment
{
    public string FileName { get; set; } = "";
    public string Format { get; set; } = "";
    public byte[] Content { get; set; } = Array.Empty<byte>();
}
