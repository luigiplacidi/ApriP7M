using ApriP7M.Core.Invoice;

namespace ApriP7M.App.Views;

/// <summary>
/// Fattura finta usata solo per mostrare l'anteprima dei temi del PDF.
/// Dati inventati: non tocca mai i documenti dell'utente.
/// </summary>
internal static class SampleInvoice
{
    public static InvoiceModel Build()
    {
        var model = new InvoiceModel();

        model.Supplier.Name = "Studio Bianchi S.r.l.";
        model.Supplier.VatNumber = "IT01234567890";
        model.Supplier.Address = "Via Roma 1, 20100 Milano MI";

        model.Customer.Name = "Mario Rossi";
        model.Customer.FiscalCode = "RSSMRA80A01F205X";
        model.Customer.Address = "Via Verdi 10, 00100 Roma RM";

        var doc = new InvoiceDocument
        {
            DocumentType = "TD01",
            Number = "2026/001",
            Date = "2026-01-15",
            TotalAmount = "1.220,00",
            Currency = "EUR"
        };

        doc.Lines.Add(new InvoiceLine
        {
            LineNumber = "1",
            Description = "Consulenza tecnica",
            Quantity = "10,00",
            UnitPrice = "80,00",
            VatRate = "22,00",
            TotalPrice = "800,00"
        });
        doc.Lines.Add(new InvoiceLine
        {
            LineNumber = "2",
            Description = "Assistenza e manutenzione",
            Quantity = "2,00",
            UnitPrice = "100,00",
            VatRate = "22,00",
            TotalPrice = "200,00"
        });

        doc.VatSummaries.Add(new VatSummary
        {
            VatRate = "22,00",
            TaxableAmount = "1.000,00",
            Tax = "220,00"
        });

        model.Documents.Add(doc);
        return model;
    }
}
