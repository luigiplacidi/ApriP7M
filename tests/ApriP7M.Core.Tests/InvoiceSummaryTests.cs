using ApriP7M.Core.Batch;
using ApriP7M.Core.Invoice;
using Xunit;

namespace ApriP7M.Core.Tests;

public class InvoiceSummaryTests
{
    private static InvoiceModel InvoiceWith(params (string Rate, string Taxable, string Tax)[] rows)
    {
        var model = new InvoiceModel();
        model.Supplier.Name = "Acme S.r.l.";
        model.Supplier.VatNumber = "IT01234567890";

        var doc = new InvoiceDocument
        {
            DocumentType = "TD01",
            Number = "2026/001",
            Date = "2026-01-15",
            TotalAmount = "1220.00",
            Currency = "EUR"
        };

        foreach (var row in rows)
        {
            doc.VatSummaries.Add(new VatSummary
            {
                VatRate = row.Rate,
                TaxableAmount = row.Taxable,
                Tax = row.Tax
            });
        }

        model.Documents.Add(doc);
        return model;
    }

    [Fact]
    public void SumsTaxableAndTaxAcrossVatRates()
    {
        // Due aliquote diverse: il riepilogo deve sommarle entrambe.
        var summary = InvoiceSummary.FromInvoice(InvoiceWith(
            ("22.00", "1000.00", "220.00"),
            ("10.00", "500.00", "50.00")));

        Assert.NotNull(summary);
        Assert.Equal("1500.00", summary!.TaxableAmount);
        Assert.Equal("270.00", summary.Tax);
    }

    [Fact]
    public void KeepsSupplierVatNumber()
    {
        var summary = InvoiceSummary.FromInvoice(InvoiceWith(("22.00", "100.00", "22.00")));
        Assert.Equal("IT01234567890", summary!.SupplierVatNumber);
    }

    [Fact]
    public void LeavesAmountsEmptyWhenThereIsNoVatSummary()
    {
        // Senza riepilogo IVA non inventiamo uno zero che non esiste.
        var summary = InvoiceSummary.FromInvoice(InvoiceWith());

        Assert.Equal("", summary!.TaxableAmount);
        Assert.Equal("", summary.Tax);
    }

    [Fact]
    public void IgnoresUnreadableAmounts()
    {
        var summary = InvoiceSummary.FromInvoice(InvoiceWith(
            ("22.00", "1000.00", "220.00"),
            ("22.00", "non un numero", "")));

        Assert.Equal("1000.00", summary!.TaxableAmount);
        Assert.Equal("220.00", summary.Tax);
        Assert.True(summary.AmountsIncomplete);
    }

    [Fact]
    public void Csv_WritesAmountsWithItalianDecimalComma()
    {
        var summary = InvoiceSummary.FromInvoice(InvoiceWith(("22.00", "1000.00", "220.00")));
        var result = new BatchConversionResult
        {
            Items = [BatchItemResult.Converted("/tmp/f.xml", "/tmp/out/f.pdf", "f", summary)]
        };

        var row = BatchCsvExporter.ToCsv(result).Split("\r\n")[1];
        var columns = row.Split(';');

        // Data;Fornitore;P.IVA;Cliente;P.IVA/C.F. cliente;Numero;Tipo;Imponibile;IVA;Totale;Valuta;...
        Assert.Equal("\"=\"\"IT01234567890\"\"\"", columns[2]);   // testo per Excel
        Assert.Equal("1000,00", columns[7]);
        Assert.Equal("220,00", columns[8]);
        Assert.Equal("1220,00", columns[9]);
        Assert.Equal("EUR", columns[10]);
    }

    [Fact]
    public void Csv_OnlyInvoices_SkipsRowsWithoutInvoiceData()
    {
        var summary = InvoiceSummary.FromInvoice(InvoiceWith(("22.00", "100.00", "22.00")));
        var result = new BatchConversionResult
        {
            Items =
            [
                BatchItemResult.Converted("/tmp/f.xml", "/tmp/out/f.pdf", "f", summary),
                BatchItemResult.Failed("/tmp/rotto.p7m", "File danneggiato."),
                BatchItemResult.Converted("/tmp/altro.pdf", "/tmp/out/altro.pdf", "altro", null)
            ]
        };

        var tutte = BatchCsvExporter.ToCsv(result).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var soloFatture = BatchCsvExporter.ToCsv(result, onlyInvoices: true)
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(4, tutte.Length);        // intestazione + 3 righe
        Assert.Equal(2, soloFatture.Length);  // intestazione + 1 fattura
        Assert.Contains("2026/001", soloFatture[1]);
    }

    // --- Lotto di fatture: più corpi nello stesso file ------------------

    private static InvoiceModel Batch(params (string Number, string Total, string Taxable, string Tax)[] bodies)
    {
        var model = new InvoiceModel();
        model.Supplier.Name = "Acme S.r.l.";

        foreach (var body in bodies)
        {
            var doc = new InvoiceDocument
            {
                DocumentType = "TD01",
                Number = body.Number,
                Date = "2026-01-15",
                TotalAmount = body.Total,
                Currency = "EUR"
            };
            doc.VatSummaries.Add(new VatSummary { VatRate = "22.00", TaxableAmount = body.Taxable, Tax = body.Tax });
            model.Documents.Add(doc);
        }

        return model;
    }

    [Fact]
    public void Batch_SumsAmountsOfAllBodies()
    {
        var summary = InvoiceSummary.FromInvoice(Batch(
            ("2026/001", "122.00", "100.00", "22.00"),
            ("2026/002", "244.00", "200.00", "44.00"),
            ("2026/003", "366.00", "300.00", "66.00")));

        Assert.NotNull(summary);
        Assert.Equal("600.00", summary!.TaxableAmount);
        Assert.Equal("132.00", summary.Tax);
        Assert.Equal("732.00", summary.TotalAmount);
        Assert.Equal(3, summary.DocumentCount);
        Assert.False(summary.AmountsIncomplete);

        // Data, tipo e numero del primo corpo; il numero dice che ce ne sono altri.
        Assert.Equal("2026/001 (+2)", summary.Number);
        Assert.Equal("2026-01-15", summary.Date);
        Assert.Equal("TD01", summary.DocumentType);

        // Nel nome del PDF il numero del primo corpo segnala con "+2" che il
        // lotto ne contiene altri due.
        Assert.Equal("2026-01-15_Acme-Srl_2026-001+2.pdf", InvoiceFileNaming.BuildPdfFileName(summary, "lotto.xml"));
    }

    [Fact]
    public void SingleBody_KeepsNumberAndTotalAsWritten()
    {
        var summary = InvoiceSummary.FromInvoice(Batch(("2026/001", "122.0", "100.00", "22.00")));

        Assert.Equal("2026/001", summary!.Number);
        Assert.Equal("122.0", summary.TotalAmount);
        Assert.Equal(1, summary.DocumentCount);
        Assert.False(summary.AmountsIncomplete);
    }

    [Fact]
    public void Batch_BodyWithoutTotal_MarksAmountsIncomplete()
    {
        var summary = InvoiceSummary.FromInvoice(Batch(
            ("1", "122.00", "100.00", "22.00"),
            ("2", "", "100.00", "22.00")));

        Assert.Equal("122.00", summary!.TotalAmount);
        Assert.True(summary.AmountsIncomplete);
    }

    [Fact]
    public void Batch_NoTotalsAnywhere_IsNotAnError()
    {
        // Il totale è facoltativo: se manca ovunque non c'è niente di incompleto.
        var summary = InvoiceSummary.FromInvoice(Batch(
            ("1", "", "100.00", "22.00"),
            ("2", "", "100.00", "22.00")));

        Assert.Equal("", summary!.TotalAmount);
        Assert.False(summary.AmountsIncomplete);
    }

    [Fact]
    public void UnreadableAmounts_AreFlaggedAndNotedInCsv()
    {
        var summary = InvoiceSummary.FromInvoice(InvoiceWith(
            ("22.00", "1000.00", "220.00"),
            ("22.00", "non un numero", "")));

        Assert.True(summary!.AmountsIncomplete);

        var result = new BatchConversionResult
        {
            Items = [BatchItemResult.Converted("/tmp/f.xml", "/tmp/out/f.pdf", "f", summary)]
        };
        var columns = BatchCsvExporter.ToCsv(result).Split("\r\n")[1].Split(';');

        Assert.Equal("Convertito", columns[12]);
        Assert.Equal("Importi incompleti: controllare la fattura", columns[13]);
    }

    [Fact]
    public void CompleteAmounts_HaveNoNoteInCsv()
    {
        var summary = InvoiceSummary.FromInvoice(InvoiceWith(("22.00", "1000.00", "220.00")));
        Assert.False(summary!.AmountsIncomplete);

        var result = new BatchConversionResult
        {
            Items = [BatchItemResult.Converted("/tmp/f.xml", "/tmp/out/f.pdf", "f", summary)]
        };
        var columns = BatchCsvExporter.ToCsv(result).Split("\r\n")[1].Split(';');

        Assert.Equal("", columns[13]);
    }
}
