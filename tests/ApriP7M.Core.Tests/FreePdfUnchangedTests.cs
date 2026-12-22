using System.Text;
using System.Text.RegularExpressions;
using ApriP7M.Core.Invoice;
using ApriP7M.Core.Pdf;
using ApriP7M.Core.Tests.Legacy;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Promessa pubblica: il PDF di cortesia della versione gratuita resta IDENTICO
/// a quello della versione già pubblicata. Qui confrontiamo, byte per byte, il
/// renderer attuale (tema Classico e nessun tema) con una copia congelata del
/// renderer pubblicato. Le sole differenze ammesse sono le date di creazione
/// incorporate nel PDF, che cambiano a ogni generazione.
///
/// Solo su Windows: su Linux i caratteri "Segoe UI" non esistono e il PDF
/// cambierebbe per il sostituto, non per il nostro codice. Altrove il test
/// risulta "saltato", non "superato". La CI esegue questi test anche su
/// Windows (job core-tests-windows), quindi la promessa è controllata a ogni PR.
/// </summary>
[Collection(nameof(PdfSerialCollection))]
public class FreePdfUnchangedTests
{
    // Unica differenza voluta rispetto alla 1.0.12: le date sono scritte gg/mm/aaaa
    // (nel file XML sono aaaa-mm-gg). Qui la data è già in quella forma, che il
    // renderer nuovo lascia com'è e la copia congelata stampa così com'è: il
    // confronto resta byte per byte. La conversione ha il suo test sotto.
    private static InvoiceModel Sample(bool withAttachment)
    {
        var model = new InvoiceModel();
        model.Supplier.Name = "Acme S.r.l.";
        model.Supplier.VatNumber = "IT01234567890";
        model.Supplier.Address = "Via Roma 1, 20100 Milano MI";
        model.Customer.Name = "Mario Rossi";
        model.Customer.FiscalCode = "RSSMRA80A01F205X";
        model.Customer.Address = "Via Verdi 10, 00100 Roma";

        var doc = new InvoiceDocument
        {
            DocumentType = "TD01", Number = "2026/001", Date = "15/01/2026",
            TotalAmount = "1220.00", Currency = "EUR"
        };
        doc.Lines.Add(new InvoiceLine { LineNumber = "1", Description = "Consulenza", Quantity = "10.00", UnitPrice = "80.00", VatRate = "22.00", TotalPrice = "800.00" });
        doc.Lines.Add(new InvoiceLine { LineNumber = "2", Description = "Assistenza", Quantity = "2.00", UnitPrice = "100.00", VatRate = "22.00", TotalPrice = "200.00" });
        doc.VatSummaries.Add(new VatSummary { VatRate = "22.00", TaxableAmount = "1000.00", Tax = "220.00" });
        model.Documents.Add(doc);

        if (withAttachment)
        {
            model.Attachments.Add(new EmbeddedAttachment { FileName = "ordine", Format = "PDF", Content = [1, 2, 3] });
        }

        return model;
    }

    // Le date di creazione/modifica sono diverse a ogni generazione: le neutralizziamo.
    private static string Normalize(byte[] pdf)
        => Regex.Replace(Encoding.Latin1.GetString(pdf), @"D:\d{14}[^)>]*", "D:00000000000000");

    [WindowsOnlyTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClassicoPdf_IsIdenticalToPublishedVersion(bool withAttachment)
    {
        // Giro di riscaldamento: la prima generazione dopo l'avvio esce leggermente
        // diversa anche dal renderer pubblicato confrontato con sé stesso (la
        // libreria sta ancora caricando i caratteri). Da lì in poi è stabile.
        LegacyInvoicePdfRenderer.Render(Sample(withAttachment));
        InvoicePdfRenderer.Render(Sample(withAttachment));

        var published = Normalize(LegacyInvoicePdfRenderer.Render(Sample(withAttachment)));
        var withoutTheme = Normalize(InvoicePdfRenderer.Render(Sample(withAttachment)));
        var classico = Normalize(InvoicePdfRenderer.Render(Sample(withAttachment), InvoiceTheme.Classico));

        Assert.True(published == withoutTheme, "Il PDF gratuito (senza tema) è diverso da quello pubblicato.");
        Assert.True(published == classico, "Il tema Classico è diverso dal PDF pubblicato.");
    }

    [Fact]
    public void Pdf_ShowsDatesAsDayMonthYear()
    {
        static InvoiceModel WithDates(string date, string due)
        {
            var model = Sample(false);
            model.Documents[0].Date = date;
            var terms = new PaymentTerms();
            terms.Details.Add(new PaymentDetail { Method = "MP05", DueDate = due, Amount = "1220.00" });
            model.Documents[0].Payments.Add(terms);
            return model;
        }

        InvoicePdfRenderer.Render(WithDates("15/01/2026", "15/02/2026")); // riscaldamento

        // Date del file XML (con o senza fuso) devono dare lo stesso PDF di quelle già all'italiana.
        var expected = Normalize(InvoicePdfRenderer.Render(WithDates("15/01/2026", "15/02/2026")));
        var fromXml = Normalize(InvoicePdfRenderer.Render(WithDates("2026-01-15", "2026-02-15+01:00")));
        var iso = Normalize(InvoicePdfRenderer.Render(WithDates("2026-01-16", "2026-02-15")));

        Assert.True(expected == fromXml, "Le date aaaa-mm-gg (anche con fuso) non sono scritte gg/mm/aaaa nel PDF.");
        Assert.False(expected == iso, "Il confronto non distingue date diverse.");
    }
}

/// <summary>
/// I confronti byte per byte girano da soli, dopo gli altri test: la libreria
/// PDF, usata in parallelo da più test, può variare l'output mentre carica i
/// caratteri.
/// </summary>
[CollectionDefinition(nameof(PdfSerialCollection), DisableParallelization = true)]
public sealed class PdfSerialCollection;

/// <summary>
/// Theory eseguita solo su Windows: sugli altri sistemi compare come saltata,
/// con il motivo, invece di risultare superata senza aver controllato nulla.
/// </summary>
public sealed class WindowsOnlyTheoryAttribute : TheoryAttribute
{
    public WindowsOnlyTheoryAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Solo su Windows: il confronto byte per byte richiede i caratteri Segoe UI.";
        }
    }
}
