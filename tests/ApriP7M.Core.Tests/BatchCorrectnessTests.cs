using System.IO.Compression;
using System.Text;
using ApriP7M.Core.Batch;
using ApriP7M.Core.Invoice;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Correttezza dei dati della conversione in blocco, dai rilievi dell'audit:
/// la stessa fattura da due file non raddoppia PDF e totali, il totale mancante
/// si vede, l'elenco dopo un'interruzione si dichiara parziale, le fatture
/// semplificate hanno un messaggio vero, date con fuso orario, "Sostituisci"
/// che non perde fatture diverse, identità stabili negli ZIP e "Interrompi"
/// anche dentro uno ZIP.
/// </summary>
public class BatchCorrectnessTests : IDisposable
{
    private const string VatA = "01234567890";
    private const string VatB = "09876543210";

    private readonly string _root;

    public BatchCorrectnessTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "aprip7m-correctness-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Pulizia best effort.
        }
    }

    // ------------------------------------------------------------------
    // I1 — la stessa fattura da due sorgenti: un solo PDF, una sola riga
    // ------------------------------------------------------------------

    [Fact]
    public async Task Convert_SameInvoiceInFolderAndZip_ConvertedOnce()
    {
        var source = NewFolder("in");
        var xml = Invoice(VatA, "Acme Srl", Body("TD01", "2026-01-10", "100", "122.00"));
        File.WriteAllText(Path.Combine(source, "a.xml"), xml, Encoding.UTF8);
        var zip = WriteZip(source, "download.zip", ("a.xml", xml));
        var destination = Path.Combine(_root, "out");

        var result = await Run(destination, [Path.Combine(source, "a.xml"), zip]);

        Assert.Equal(1, result.SucceededCount);
        var duplicate = Assert.Single(result.Items, i => i.Status == BatchItemStatus.Skipped);
        Assert.True(duplicate.IsDuplicate);
        Assert.Contains("stessa fattura", duplicate.ErrorMessage);
        Assert.Contains("\"a.xml\"", duplicate.ErrorMessage);
        Assert.DoesNotContain(source, duplicate.ErrorMessage);

        Assert.Single(Directory.GetFiles(destination));
        Assert.Equal(1, DataRows(BatchCsvExporter.ToCsv(result, onlyInvoices: true)));
    }

    [Fact]
    public async Task Convert_SameInvoiceTwiceInsideZip_DuplicateNamesTheEntryAndTheArchive()
    {
        var source = NewFolder("in");
        var xml = Invoice(VatA, "Acme Srl", Body("TD01", "2026-01-10", "100", "122.00"));
        var zip = WriteZip(source, "download.zip", ("a.xml", xml), ("copia.xml", xml));

        var result = await Run(Path.Combine(_root, "out"), [zip]);

        Assert.Equal(1, result.SucceededCount);
        var duplicate = Assert.Single(result.Items, i => i.IsDuplicate);
        Assert.Contains("\"a.xml\"", duplicate.ErrorMessage);
        Assert.Contains("\"download.zip\"", duplicate.ErrorMessage);
    }

    [Fact]
    public async Task Convert_SameContentDifferentMtime_IsAlreadyConverted()
    {
        var source = NewFolder("in");
        var path = Path.Combine(source, "f1.xml");
        File.WriteAllText(path, Invoice(VatA, "Acme Srl", Body("TD01", "2026-01-10", "7", "122.00")), Encoding.UTF8);
        var destination = Path.Combine(_root, "out");
        var history = new History();

        var first = await Run(destination, [path], history: history);
        Assert.Equal(1, first.SucceededCount);

        // Lo stesso file riscaricato (o copiato da una chiavetta): stessa
        // fattura, data di modifica diversa.
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(1));

        var second = await Run(destination, [path], history: history);

        var item = Assert.Single(second.Items);
        Assert.Equal(BatchItemStatus.AlreadyConverted, item.Status);
        Assert.Single(Directory.GetFiles(destination));
    }

    [Fact]
    public async Task Convert_SameInvoiceCopiedToAnotherFolder_IsAlreadyConverted()
    {
        var first = NewFolder("chiavetta");
        var second = NewFolder("copia");
        var xml = Invoice(VatA, "Acme Srl", Body("TD01", "2026-01-10", "7", "122.00"));
        File.WriteAllText(Path.Combine(first, "f1.xml"), xml, Encoding.UTF8);
        WriteZip(second, "fatture-riscaricate.zip", ("IT01234567890_00007.xml", xml));
        var destination = Path.Combine(_root, "out");
        var history = new History();

        await Run(destination, [Path.Combine(first, "f1.xml")], history: history);
        var again = await Run(destination, [Path.Combine(second, "fatture-riscaricate.zip")], history: history);

        Assert.Equal(BatchItemStatus.AlreadyConverted, Assert.Single(again.Items).Status);
        Assert.Single(Directory.GetFiles(destination));
    }

    [Fact]
    public async Task Convert_Reconvert_IgnoresHistoryButStillSkipsDuplicatesInTheSameRun()
    {
        var source = NewFolder("in");
        var xml = Invoice(VatA, "Acme Srl", Body("TD01", "2026-01-10", "7", "122.00"));
        File.WriteAllText(Path.Combine(source, "a.xml"), xml, Encoding.UTF8);
        File.WriteAllText(Path.Combine(source, "b.xml"), xml, Encoding.UTF8);
        var destination = Path.Combine(_root, "out");

        // "Converti di nuovo": nessuna memoria delle conversioni precedenti.
        var result = await Run(destination, Files(source, "a.xml", "b.xml"));

        Assert.Equal(1, result.SucceededCount);
        Assert.True(Assert.Single(result.Items, i => i.Status == BatchItemStatus.Skipped).IsDuplicate);
    }

    [Fact]
    public async Task Convert_LotWithTwoDifferentBodies_IsNotADuplicateOfItself()
    {
        var source = NewFolder("in");
        File.WriteAllText(Path.Combine(source, "lotto.xml"), Invoice(VatA, "Acme Srl",
            Body("TD01", "2026-01-10", "1", "122.00"),
            Body("TD01", "2026-01-11", "2", "244.00")), Encoding.UTF8);

        // La stessa fattura n. 1 arriva anche da sola: è già nel lotto.
        File.WriteAllText(Path.Combine(source, "singola.xml"), Invoice(VatA, "Acme Srl",
            Body("TD01", "2026-01-10", "1", "122.00")), Encoding.UTF8);

        var result = await Run(Path.Combine(_root, "out"), Files(source, "lotto.xml", "singola.xml"));

        var lot = result.Items[0];
        Assert.Equal(BatchItemStatus.Converted, lot.Status);
        Assert.Equal(2, lot.InvoiceKeys.Count);
        Assert.True(result.Items[1].IsDuplicate);
        Assert.Equal(2, DataRows(BatchCsvExporter.ToCsv(result, onlyInvoices: true)));
    }

    [Fact]
    public async Task Convert_DifferentSuppliersSameNumberAndDate_AreNotDuplicates()
    {
        var source = NewFolder("in");
        File.WriteAllText(Path.Combine(source, "a.xml"),
            Invoice(VatA, "Alfa", Body("TD01", "2026-01-10", "1", "10.00")), Encoding.UTF8);
        File.WriteAllText(Path.Combine(source, "b.xml"),
            Invoice(VatB, "Beta", Body("TD01", "2026-01-10", "1", "10.00")), Encoding.UTF8);

        var result = await Run(Path.Combine(_root, "out"), Files(source, "a.xml", "b.xml"));

        Assert.Equal(2, result.SucceededCount);
    }

    [Fact]
    public async Task Convert_SamePdfInTwoFiles_IsStillConvertedTwice()
    {
        // I documenti che non sono fatture continuano con la chiave del file.
        var source = NewFolder("in");
        File.WriteAllBytes(Path.Combine(source, "a.pdf"), MinimalPdf);
        File.WriteAllBytes(Path.Combine(source, "b.pdf"), MinimalPdf);

        var result = await Run(Path.Combine(_root, "out"), Files(source, "a.pdf", "b.pdf"));

        Assert.Equal(2, result.SucceededCount);
        Assert.All(result.Items, i => Assert.Empty(i.InvoiceKeys));
    }

    [Fact]
    public void InvoiceIdentity_UsesSupplierTypeNumberAndDateOnly()
    {
        var a = InvoiceSummary.FromInvoice(XmlInvoiceParser.Parse(Encoding.UTF8.GetBytes(
            Invoice(VatA, "Acme Srl", Body("TD01", "2026-01-10", "7", "122.00")))));
        var sameWithOtherName = InvoiceSummary.FromInvoice(XmlInvoiceParser.Parse(Encoding.UTF8.GetBytes(
            Invoice(VatA, "ACME S.R.L.", Body("TD01", "2026-01-10+01:00", "7", "122.00")))));
        var creditNote = InvoiceSummary.FromInvoice(XmlInvoiceParser.Parse(Encoding.UTF8.GetBytes(
            Invoice(VatA, "Acme Srl", Body("TD04", "2026-01-10", "7", "122.00")))));

        Assert.Single(InvoiceIdentity.Keys(a));
        Assert.Equal(InvoiceIdentity.Keys(a), InvoiceIdentity.Keys(sameWithOtherName));
        Assert.NotEqual(InvoiceIdentity.Keys(a), InvoiceIdentity.Keys(creditNote));
        Assert.Empty(InvoiceIdentity.Keys(null));

        // Senza P.IVA si usa il codice fiscale; senza nessuno dei due niente identità.
        var withTaxCode = new InvoiceSummary { SupplierTaxCode = "RSSMRA80A01F205X", Number = "1", Date = "2026-01-10", DocumentType = "TD01" };
        Assert.Single(InvoiceIdentity.Keys(withTaxCode));
        var anonymous = new InvoiceSummary { Number = "1", Date = "2026-01-10", DocumentType = "TD01" };
        Assert.Empty(InvoiceIdentity.Keys(anonymous));
    }

    // ------------------------------------------------------------------
    // I2 — totale mancante: cella vuota e nota nel Messaggio
    // ------------------------------------------------------------------

    [Fact]
    public void Csv_MissingTotal_IsFlagged()
    {
        var single = SummaryOf(Invoice(VatA, "Acme", Body("TD01", "2026-01-10", "7", total: null)));
        var lot = SummaryOf(Invoice(VatA, "Acme",
            Body("TD01", "2026-01-10", "1", "122.00"),
            Body("TD01", "2026-01-11", "2", total: null)));

        var csv = BatchCsvExporter.ToCsv(
        [
            BatchItemResult.Converted("a.xml", "a.pdf", "a.xml", single),
            BatchItemResult.Converted("lotto.xml", "lotto.pdf", "lotto.xml", lot)
        ], onlyInvoices: true);

        var rows = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(r => r.Split(';')).ToList();
        Assert.Equal(3, rows.Count);

        // Fattura singola senza totale: cella vuota, nota nel messaggio.
        Assert.Equal("", rows[0][9]);
        Assert.Contains(BatchCsvExporter.TotalMissingNote, rows[0][13]);

        // Lotto: il primo corpo ha il totale (nessuna nota), il secondo no.
        Assert.Equal("122,00", rows[1][9]);
        Assert.DoesNotContain(BatchCsvExporter.TotalMissingNote, rows[1][13]);
        Assert.Equal("", rows[2][9]);
        Assert.Contains(BatchCsvExporter.TotalMissingNote, rows[2][13]);
    }

    // ------------------------------------------------------------------
    // I3 / M7 — elenco parziale dopo un'interruzione, nessun elenco vuoto
    // ------------------------------------------------------------------

    [Fact]
    public void CsvPolicy_CanceledRun_UsesPartialName()
    {
        var invoice = SummaryOf(Invoice(VatA, "Acme", Body("TD01", "2026-01-10", "7", "10.00")));
        var converted = BatchItemResult.Converted("a.xml", "a.pdf", "a.xml", invoice);
        var date = new DateTime(2026, 12, 21);

        var canceled = new BatchConversionResult { Items = [converted], Canceled = true };
        var finished = new BatchConversionResult { Items = [converted] };

        Assert.Equal("elenco-fatture-2026-12-21-parziale.csv", BatchCsvPolicy.FileName(canceled, date));
        Assert.Equal("elenco-fatture-2026-12-21.csv", BatchCsvPolicy.FileName(finished, date));
    }

    [Fact]
    public void CsvPolicy_NoInvoiceConvertedInThisRun_WritesNothing()
    {
        var invoice = SummaryOf(Invoice(VatA, "Acme", Body("TD01", "2026-01-10", "7", "10.00")));

        var onlyAlreadyDone = new BatchConversionResult
        {
            Items = [BatchItemResult.AlreadyConverted("a.xml", "k#0", "a.xml", invoice)]
        };
        var onlyPdf = new BatchConversionResult
        {
            Items = [BatchItemResult.Converted("x.pdf", "x.pdf", "x.pdf", invoice: null)]
        };
        var withInvoice = new BatchConversionResult
        {
            Items = [BatchItemResult.Converted("a.xml", "a.pdf", "a.xml", invoice)]
        };

        Assert.False(BatchCsvPolicy.ShouldWrite(onlyAlreadyDone));
        Assert.False(BatchCsvPolicy.ShouldWrite(onlyPdf));
        Assert.False(BatchCsvPolicy.ShouldWrite(BatchConversionResult.Empty));
        Assert.True(BatchCsvPolicy.ShouldWrite(withInvoice));
    }

    // ------------------------------------------------------------------
    // I4 — fattura semplificata: messaggio vero
    // ------------------------------------------------------------------

    [Fact]
    public async Task SimplifiedInvoice_SaysItIsSimplified_InSingleOpenAndInConversion()
    {
        var bytes = Encoding.UTF8.GetBytes(SimplifiedInvoice);

        var ex = Assert.Throws<ApriP7MException>(() => new DocumentService().Open(bytes, "fsm.xml"));
        Assert.Contains("fattura elettronica semplificata", ex.Message);
        Assert.DoesNotContain("non sembra una fattura", ex.Message);

        var source = NewFolder("in");
        File.WriteAllBytes(Path.Combine(source, "fsm.xml"), bytes);
        var result = await Run(Path.Combine(_root, "out"), Files(source, "fsm.xml"));

        var item = Assert.Single(result.Items);
        Assert.NotEqual(BatchItemStatus.Converted, item.Status);
        Assert.Contains("fattura elettronica semplificata", item.ErrorMessage);
        // Il file è valido: riscaricarlo non serve, niente consiglio.
        Assert.Equal(BatchFailureKind.Other, item.FailureKind);
        Assert.Null(BatchOutcome.For(result).ProblemAdvice);
    }

    [Fact]
    public async Task SimplifiedInvoiceInsideZip_IsNamedAsSimplified()
    {
        var source = NewFolder("in");
        var zip = WriteZip(source, "download.zip",
            ("fsm.xml", SimplifiedInvoice),
            ("a.xml", Invoice(VatA, "Acme", Body("TD01", "2026-01-10", "7", "10.00"))));

        var result = await Run(Path.Combine(_root, "out"), [zip]);

        Assert.Equal(1, result.SucceededCount);
        var failed = Assert.Single(result.Items, i => i.Status == BatchItemStatus.Failed);
        Assert.Contains("fsm.xml", failed.ErrorMessage);
        Assert.Contains("semplificata", failed.ErrorMessage);
        Assert.DoesNotContain("danneggiat", failed.ErrorMessage);
        Assert.Equal(BatchFailureKind.Other, failed.FailureKind);
        Assert.Null(BatchOutcome.For(result).ProblemAdvice);
    }

    [Fact]
    public async Task DamagedFiles_AreUnreadable_AndGetTheAdvice()
    {
        var source = NewFolder("in");
        File.WriteAllBytes(Path.Combine(source, "rotto.p7m"), Encoding.ASCII.GetBytes("non valido"));
        File.WriteAllBytes(Path.Combine(source, "troncata.xml"), Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><p:FatturaElettronica"));
        var zip = WriteZip(source, "download.zip",
            ("rotta.xml.p7m", "non valido"),
            ("a.xml", Invoice(VatA, "Acme", Body("TD01", "2026-01-10", "7", "10.00"))));

        var result = await Run(Path.Combine(_root, "out"), [.. Files(source, "rotto.p7m", "troncata.xml"), zip]);

        var failed = result.Items.Where(i => i.Status == BatchItemStatus.Failed).ToList();
        Assert.Equal(3, failed.Count);
        Assert.All(failed, f => Assert.Equal(BatchFailureKind.Unreadable, f.FailureKind));
        Assert.StartsWith("Prova a scaricare di nuovo questi file e riconvertili", BatchOutcome.For(result).ProblemAdvice);
    }

    // ------------------------------------------------------------------
    // M1 — date con fuso orario: solo la data
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("2026-09-15+02:00")]
    [InlineData("2026-09-15-02:00")]
    [InlineData("2026-09-15Z")]
    [InlineData("2026-09-15T10:00:00+02:00")]
    public void Naming_DateWithTimezone_IsDateOnly(string date)
    {
        var summary = new InvoiceSummary { Date = date, SupplierName = "Acme Srl", Number = "12" };

        Assert.Equal("2026-09-15_Acme-Srl_12.pdf", InvoiceFileNaming.BuildPdfFileName(summary, "x.xml"));
        Assert.Equal("15-09-2026_2026_09", FileNamePattern.Build("{data-it}_{anno}_{mese}", summary, "x.xml", 1,
            new DateTime(2026, 12, 21), null).Replace(".pdf", ""));
    }

    [Fact]
    public void Csv_DateWithTimezone_IsDateOnly()
    {
        var summary = new InvoiceSummary { Date = "2026-09-15+02:00", SupplierName = "Acme", Number = "12" };

        var csv = BatchCsvExporter.ToCsv([BatchItemResult.Converted("a.xml", "a.pdf", "a.xml", summary)]);

        Assert.StartsWith("2026-09-15;", csv.Split("\r\n")[1]);
    }

    // ------------------------------------------------------------------
    // M3 — "Sostituisci" non sovrascrive il PDF di una fattura diversa
    // ------------------------------------------------------------------

    [OnlyOnWindowsTheory]
    [InlineData("Rossi Srl")]
    [InlineData("ROSSI S.R.L.")]
    public async Task Convert_Overwrite_DifferentInvoiceSameName_DoesNotOverwrite(string otherSupplier)
    {
        var first = NewFolder("giro1");
        var second = NewFolder("giro2");
        File.WriteAllText(Path.Combine(first, "a.xml"),
            Invoice(VatA, "Rossi S.r.l.", Body("TD01", "2026-01-01", "1", "100.00")), Encoding.UTF8);
        File.WriteAllText(Path.Combine(second, "b.xml"),
            Invoice(VatB, otherSupplier, Body("TD01", "2026-01-01", "1", "999.00")), Encoding.UTF8);
        var destination = Path.Combine(_root, "out");
        var history = new History();

        var run1 = await Run(destination, Files(first, "a.xml"), FileConflictPolicy.Overwrite, history);
        var firstPdf = File.ReadAllBytes(run1.Items[0].OutputPath!);

        var run2 = await Run(destination, Files(second, "b.xml"), FileConflictPolicy.Overwrite, history);

        var item = Assert.Single(run2.Items);
        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.True(item.WasRenamed);
        Assert.Equal(2, Directory.GetFiles(destination).Length);
        Assert.Equal(firstPdf, File.ReadAllBytes(run1.Items[0].OutputPath!));
    }

    [Fact]
    public async Task Convert_Overwrite_SameDocumentAgain_IsOverwritten()
    {
        var source = NewFolder("in");
        File.WriteAllText(Path.Combine(source, "a.xml"),
            Invoice(VatA, "Rossi S.r.l.", Body("TD01", "2026-01-01", "1", "100.00")), Encoding.UTF8);
        var destination = Path.Combine(_root, "out");
        var history = new History();

        await Run(destination, Files(source, "a.xml"), FileConflictPolicy.Overwrite, history);

        // "Converti di nuovo" con "Sostituisci": stesso documento, stesso PDF.
        var again = await Run(destination, Files(source, "a.xml"), FileConflictPolicy.Overwrite,
            history, ignoreHistoryForSkip: true);

        var item = Assert.Single(again.Items);
        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.False(item.WasRenamed);
        Assert.Single(Directory.GetFiles(destination));
    }

    // ------------------------------------------------------------------
    // M4 — identità di un documento in uno ZIP
    // ------------------------------------------------------------------

    [Fact]
    public async Task DocumentKey_ZipEntry_DoesNotDependOnOtherEntriesReadability()
    {
        var source = NewFolder("in");
        var zip = WriteZip(source, "fatture.zip",
            ("rotto.xml.p7m", "non è un p7m"),
            ("b.xml", Invoice(VatA, "Beta", Body("TD01", "2026-02-02", "2", "10.00"))));

        var result = await Run(Path.Combine(_root, "out"), [zip]);

        var converted = Assert.Single(result.Items, i => i.Status == BatchItemStatus.Converted);
        // La voce rotta occupa comunque la sua posizione: "b.xml" è la seconda
        // voce dell'archivio, e resta tale anche quando la prima si aprirà.
        Assert.EndsWith("#1", converted.DocumentKey);
    }

    // ------------------------------------------------------------------
    // M5 — "Interrompi" dentro uno ZIP; ZIP già fatto non ridisegnato
    // ------------------------------------------------------------------

    [Fact]
    public async Task Convert_CancelInsideZip_StopsBeforeNextEntry()
    {
        var source = NewFolder("in");
        var zip = WriteZip(source, "fatture.zip",
            ("a.xml", Invoice(VatA, "Alfa", Body("TD01", "2026-02-01", "1", "10.00"))),
            ("b.xml", Invoice(VatA, "Alfa", Body("TD01", "2026-02-02", "2", "10.00"))),
            ("c.xml", Invoice(VatA, "Alfa", Body("TD01", "2026-02-03", "3", "10.00"))));
        var destination = Path.Combine(_root, "out");

        using var cts = new CancellationTokenSource();
        var result = await new BatchConverter().ConvertAsync([zip], new BatchConversionOptions
        {
            DestinationFolder = destination,
            OnConverted = _ => cts.Cancel()
        }, cancellationToken: cts.Token);

        Assert.True(result.Canceled);
        Assert.Equal(1, result.SucceededCount);
        Assert.Single(Directory.GetFiles(destination));
    }

    [Fact]
    public async Task Convert_ZipAlreadyConverted_IsNotRenderedAgain()
    {
        var source = NewFolder("in");
        var zip = WriteZip(source, "fatture.zip",
            ("a.xml", Invoice(VatA, "Alfa", Body("TD01", "2026-02-01", "1", "10.00"))),
            ("b.xml", Invoice(VatA, "Alfa", Body("TD01", "2026-02-02", "2", "10.00"))),
            ("c.xml", Invoice(VatA, "Alfa", Body("TD01", "2026-02-03", "3", "10.00"))));
        var destination = Path.Combine(_root, "out");
        var history = new History();

        var renders = 0;
        var service = new DocumentService(null, (invoice, theme) =>
        {
            renders++;
            return ApriP7M.Core.Pdf.InvoicePdfRenderer.Render(invoice, theme);
        });

        var first = await Run(destination, [zip], history: history, converter: new BatchConverter(service));
        Assert.Equal(3, first.SucceededCount);
        Assert.Equal(3, renders);

        renders = 0;
        var second = await Run(destination, [zip], history: history, converter: new BatchConverter(service));

        Assert.Equal(3, second.AlreadyConvertedCount);
        Assert.Equal(0, renders);
    }

    // ------------------------------------------------------------------
    // Revisione, giro 1
    // ------------------------------------------------------------------

    // 1 — autofatture (TD17 e simili): fornitore estero, numero e data del cliente.

    [Fact]
    public async Task Convert_SelfInvoicesOfDifferentCustomers_AreNotDuplicates()
    {
        var source = NewFolder("in");
        const string amazon = "LU20260743";
        File.WriteAllText(Path.Combine(source, "cliente1.xml"), InvoiceTo(amazon, "Amazon EU", CustomerVat(VatA),
            Body("TD17", "2026-01-31", "1", "122.00")), Encoding.UTF8);
        File.WriteAllText(Path.Combine(source, "cliente2.xml"), InvoiceTo(amazon, "Amazon EU", CustomerVat(VatB),
            Body("TD17", "2026-01-31", "1", "122.00")), Encoding.UTF8);

        var result = await Run(Path.Combine(_root, "out"), Files(source, "cliente1.xml", "cliente2.xml"));

        Assert.Equal(2, result.SucceededCount);
        Assert.DoesNotContain(result.Items, i => i.IsDuplicate);
        Assert.Equal(2, DataRows(BatchCsvExporter.ToCsv(result, onlyInvoices: true)));
    }

    [Fact]
    public void InvoiceIdentity_IncludesTheCustomer_VatFirstThenTaxCode()
    {
        static InvoiceSummary With(string customerVat, string customerTaxCode) => new()
        {
            SupplierVatNumber = "IT" + VatA, Number = "1", Date = "2026-01-31", DocumentType = "TD17",
            CustomerVatNumber = customerVat, CustomerTaxCode = customerTaxCode
        };

        var a = InvoiceIdentity.Keys(With("IT" + VatA, ""));
        var b = InvoiceIdentity.Keys(With("IT" + VatB, ""));
        var vatAndCf = InvoiceIdentity.Keys(With("IT" + VatA, "RSSMRA80A01F205X"));
        var onlyCf = InvoiceIdentity.Keys(With("", "RSSMRA80A01F205X"));
        var none = InvoiceIdentity.Keys(With("", ""));

        Assert.NotEqual(a, b);
        Assert.Equal(a, vatAndCf);         // la P.IVA prevale sul codice fiscale
        Assert.NotEqual(a, onlyCf);
        Assert.Single(none);               // cliente vuoto ammesso
        Assert.NotEqual(none, onlyCf);

        // Dal parser: P.IVA e CF del cliente arrivano nel riepilogo.
        var parsed = SummaryOf(InvoiceTo(VatA, "Acme", CustomerVat(VatB), Body("TD01", "2026-01-10", "7", "10.00")));
        Assert.Equal("IT" + VatB, parsed.CustomerVatNumber);
        Assert.Equal("IT" + VatB, parsed.Bodies[0].CustomerVatNumber);
        Assert.Equal("RSSMRA80A01F205X",
            SummaryOf(Invoice(VatA, "Acme", Body("TD01", "2026-01-10", "7", "10.00"))).CustomerTaxCode);
    }

    // Cliente nell'Elenco fatture: nome e P.IVA (o, senza, codice fiscale)
    // subito dopo la P.IVA del fornitore, vuoti se mancano.

    [Fact]
    public void List_HasCustomerColumns_RightAfterTheSupplierVat()
    {
        var header = BatchCsvExporter.ToCsv(new BatchConversionResult { Items = [] }).Split("\r\n")[0].Split(';');

        Assert.Equal(["Data", "Fornitore", "P.IVA fornitore", "Cliente", "P.IVA/C.F. cliente", "Numero"], header[..6]);
    }

    [Fact]
    public void List_Customer_NameAndVat_OrTaxCode_OrEmpty()
    {
        var company = SummaryOf(InvoiceTo(VatA, "Acme", CustomerVat(VatB) + "<CodiceFiscale>RSSMRA80A01F205X</CodiceFiscale>",
            Body("TD01", "2026-01-10", "1", "10.00")));
        var person = SummaryOf(Invoice(VatA, "Acme", Body("TD01", "2026-01-11", "2", "10.00")));
        var nobody = new InvoiceSummary { Date = "2026-01-12", Number = "3", SupplierName = "Acme" };

        var rows = BatchCsvExporter.ToCsv(
            [
                BatchItemResult.Converted("a.xml", "a.pdf", "a.xml", company),
                BatchItemResult.Converted("b.xml", "b.pdf", "b.xml", person),
                BatchItemResult.Converted("c.xml", "c.pdf", "c.xml", nobody)
            ], onlyInvoices: true)
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(r => r.Split(';')).ToList();

        Assert.Equal("Mario Rossi", rows[0][3]);
        Assert.Equal("\"=\"\"IT" + VatB + "\"\"\"", rows[0][4]); // P.IVA prima del CF, come testo per Excel
        Assert.Equal("Mario Rossi", rows[1][3]);
        Assert.Equal("\"=\"\"RSSMRA80A01F205X\"\"\"", rows[1][4]);
        Assert.Equal("", rows[2][3]);
        Assert.Equal("", rows[2][4]);
        Assert.All(rows, r => Assert.Equal(14, r.Length));
    }

    [Fact]
    public void List_Lot_EveryRowHasTheCustomer()
    {
        var lot = SummaryOf(InvoiceTo(VatA, "Acme", CustomerVat(VatB),
            Body("TD01", "2026-01-10", "1", "10.00"), Body("TD01", "2026-01-11", "2", "20.00")));

        var rows = BatchCsvExporter.ToCsv([BatchItemResult.Converted("l.xml", "l.pdf", "l.xml", lot)], onlyInvoices: true)
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(r => r.Split(';')).ToList();

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal("Mario Rossi", r[3]));
        Assert.All(rows, r => Assert.Equal("\"=\"\"IT" + VatB + "\"\"\"", r[4]));
    }

    // 2 — i doppioni non sono problemi.

    [Fact]
    public void Outcome_DuplicatesAreNotProblems_ButAreCounted()
    {
        var invoice = SummaryOf(Invoice(VatA, "Acme", Body("TD01", "2026-01-10", "7", "10.00")));
        var duplicate = BatchItemResult.Duplicate("a.xml.p7m", "È la stessa fattura del file \"a.xml\": …",
            "a.xml", invoice, "k#0", InvoiceIdentity.Keys(invoice));
        var result = new BatchConversionResult
        {
            Items = [BatchItemResult.Converted("a.xml", "a.pdf", "a.xml", invoice), duplicate]
        };

        var outcome = BatchOutcome.For(result);

        Assert.Equal(BatchOutcomeSeverity.Success, outcome.Severity);
        Assert.Equal(0, outcome.OtherSkippedCount);
        Assert.Equal(1, outcome.DuplicateCount);
        Assert.Contains("1 doppione ignorato (stessa fattura in più file)", outcome.CountParts);
        Assert.DoesNotContain(outcome.CountParts, p => p.Contains("saltat"));
        Assert.False(BatchOutcome.IsProblem(duplicate));
        Assert.Equal(BatchItemStatus.Skipped, duplicate.Status);

        var two = new BatchConversionResult { Items = [result.Items[0], duplicate, duplicate] };
        Assert.Contains("2 doppioni ignorati (stessa fattura in più file)", BatchOutcome.For(two).CountParts);
    }

    [Fact]
    public void Outcome_RealSkips_AreRowsToReview_ButTheOutcomeIsSuccess()
    {
        var invoice = SummaryOf(Invoice(VatA, "Acme", Body("TD01", "2026-01-10", "7", "10.00")));
        var skipped = BatchItemResult.Skipped("b.xml", "Nella cartella di destinazione esiste già \"x.pdf\".");
        var result = new BatchConversionResult
        {
            Items = [BatchItemResult.Converted("a.xml", "a.pdf", "a.xml", invoice), skipped]
        };

        var outcome = BatchOutcome.For(result);

        // Un documento pronto e nessuna firma che non corrisponde: è andato bene.
        // Il saltato resta da guardare, in un elenco neutro.
        Assert.Equal(BatchOutcomeSeverity.Success, outcome.Severity);
        Assert.Equal(1, outcome.OtherSkippedCount);
        Assert.True(BatchOutcome.IsProblem(skipped));
        Assert.True(outcome.HasRowsToReview);
    }

    // 3 — l'elenco dice cosa lascia fuori.

    [Fact]
    public void Outcome_CsvOmissionNote_NamesTheAlreadyConvertedDocuments()
    {
        var invoice = SummaryOf(Invoice(VatA, "Acme", Body("TD01", "2026-01-10", "7", "10.00")));
        var converted = BatchItemResult.Converted("a.xml", "a.pdf", "a.xml", invoice);
        var already = BatchItemResult.AlreadyConverted("b.xml", "k#0", "b.xml", invoice);

        Assert.Null(BatchOutcome.For(new BatchConversionResult { Items = [converted] }).CsvOmissionNote);
        Assert.Equal(
            "L'Elenco fatture per Excel comprende solo le fatture convertite ora: il documento già convertito prima non c'è.",
            BatchOutcome.For(new BatchConversionResult { Items = [converted, already] }).CsvOmissionNote);
        Assert.Equal(
            "L'Elenco fatture per Excel comprende solo le fatture convertite ora: i 2 documenti già convertiti prima non ci sono.",
            BatchOutcome.For(new BatchConversionResult { Items = [converted, already, already] }).CsvOmissionNote);
    }

    // 4 — una copia di un documento già fatto, nello stesso giro.

    [Fact]
    public async Task Convert_CopyOfDocumentAlreadyConvertedByFileKey_IsAlsoAlreadyConverted()
    {
        var source = NewFolder("in");
        var xml = Invoice(VatA, "Acme Srl", Body("TD01", "2026-01-10", "7", "122.00"));
        var path = Path.Combine(source, "a.xml");
        File.WriteAllText(path, xml, Encoding.UTF8);
        var destination = Path.Combine(_root, "out");

        // Storia di una versione precedente: conosce solo la chiave del file.
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var first = await Run(destination, [path]);
        keys.Add(Assert.Single(first.Items).DocumentKey!);
        var zip = WriteZip(source, "riscaricato.zip", ("a.xml", xml));

        var second = await new BatchConverter().ConvertAsync([path, zip], new BatchConversionOptions
        {
            DestinationFolder = destination,
            IsAlreadyConverted = (_, key) => keys.Contains(key)
        });

        Assert.Equal(2, second.AlreadyConvertedCount);
        Assert.Equal(0, second.SucceededCount);
        Assert.Single(Directory.GetFiles(destination));
    }

    // 5 — fattura semplificata riconosciuta dal codice, non dal testo.

    [Fact]
    public async Task SimplifiedInvoice_HasItsOwnErrorCode_AndOnlySimplifiedZipIsNotEmptyArchive()
    {
        var ex = Assert.Throws<ApriP7MException>(
            () => XmlInvoiceParser.Parse(Encoding.UTF8.GetBytes(SimplifiedInvoice)));
        Assert.Equal(ErrorCode.InvoiceSimplifiedUnsupported, ex.Code);

        var source = NewFolder("in");
        var zip = WriteZip(source, "solo-semplificate.zip", ("fsm.xml", SimplifiedInvoice));

        var result = await Run(Path.Combine(_root, "out"), [zip]);

        var item = Assert.Single(result.Items);
        Assert.False(item.IsEmptyArchive);
        Assert.Contains("semplificata", item.ErrorMessage);
        Assert.Contains("fsm.xml", item.ErrorMessage);
        Assert.DoesNotContain("danneggiat", item.ErrorMessage);
    }

    // ------------------------------------------------------------------
    // Helper
    // ------------------------------------------------------------------

    /// <summary>
    /// Memoria delle conversioni come la tiene l'app (BatchHistory), ridotta
    /// all'osso: chiave del documento e identità delle fatture → nome del PDF.
    /// </summary>
    private sealed class History
    {
        private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

        public void Remember(BatchItemResult item)
        {
            var name = Path.GetFileName(item.OutputPath!).ToUpperInvariant();
            _names[item.DocumentKey!] = name;
            foreach (var key in item.InvoiceKeys)
            {
                _names[key] = name;
            }
        }

        public bool IsConverted(string key) => _names.ContainsKey(key);

        public bool WasWrittenFor(string fileName, IReadOnlyList<string> keys)
            => keys.Any(k => _names.TryGetValue(k, out var name) && name == fileName.ToUpperInvariant());
    }

    private static readonly byte[] MinimalPdf = Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF");

    private string NewFolder(string name)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private static string[] Files(string folder, params string[] names)
        => names.Select(n => Path.Combine(folder, n)).ToArray();

    private static string WriteZip(string folder, string fileName, params (string Name, string Text)[] entries)
    {
        var path = Path.Combine(folder, fileName);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (name, text) in entries)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }
        return path;
    }

    private static Task<BatchConversionResult> Run(
        string destination,
        IEnumerable<string> paths,
        FileConflictPolicy onExists = FileConflictPolicy.RenameUnique,
        History? history = null,
        bool ignoreHistoryForSkip = false,
        BatchConverter? converter = null)
        => (converter ?? new BatchConverter()).ConvertAsync(paths, new BatchConversionOptions
        {
            DestinationFolder = destination,
            OnFileExists = onExists,
            // Una sola cartella dei PDF: la storia di prova non guarda la cartella.
            IsAlreadyConverted = history is null || ignoreHistoryForSkip ? null : (_, key) => history.IsConverted(key),
            OnConverted = history is null ? null : history.Remember,
            WasWrittenFor = history is null ? null : (_, name, keys) => history.WasWrittenFor(name, keys)
        });

    /// <summary>Righe di dati del CSV, intestazione esclusa.</summary>
    private static int DataRows(string csv)
        => csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length - 1;

    private static InvoiceSummary SummaryOf(string xml)
        => InvoiceSummary.FromInvoice(XmlInvoiceParser.Parse(Encoding.UTF8.GetBytes(xml)))!;

    private static string Body(string type, string date, string number, string? total)
    {
        var totalElement = total is null ? "" : $"<ImportoTotaleDocumento>{total}</ImportoTotaleDocumento>";
        return $"""
            <FatturaElettronicaBody>
              <DatiGenerali>
                <DatiGeneraliDocumento>
                  <TipoDocumento>{type}</TipoDocumento>
                  <Divisa>EUR</Divisa>
                  <Data>{date}</Data>
                  <Numero>{number}</Numero>
                  {totalElement}
                </DatiGeneraliDocumento>
              </DatiGenerali>
              <DatiBeniServizi>
                <DettaglioLinee>
                  <NumeroLinea>1</NumeroLinea>
                  <Descrizione>Consulenza</Descrizione>
                  <Quantita>1.00</Quantita>
                  <PrezzoUnitario>100.00</PrezzoUnitario>
                  <PrezzoTotale>100.00</PrezzoTotale>
                  <AliquotaIVA>22.00</AliquotaIVA>
                </DettaglioLinee>
                <DatiRiepilogo>
                  <AliquotaIVA>22.00</AliquotaIVA>
                  <ImponibileImporto>100.00</ImponibileImporto>
                  <Imposta>22.00</Imposta>
                </DatiRiepilogo>
              </DatiBeniServizi>
            </FatturaElettronicaBody>
            """;
    }

    /// <summary>Fattura FPR12 sintetica con uno o più corpi, per un cliente privato (solo CF).</summary>
    private static string Invoice(string vat, string supplier, params string[] bodies)
        => InvoiceTo(vat, supplier, "<CodiceFiscale>RSSMRA80A01F205X</CodiceFiscale>", bodies);

    /// <summary>Identificativi del cliente: P.IVA (IdFiscaleIVA) di un'azienda.</summary>
    private static string CustomerVat(string vat)
        => $"<IdFiscaleIVA><IdPaese>IT</IdPaese><IdCodice>{vat}</IdCodice></IdFiscaleIVA>";

    /// <summary>Fattura FPR12 sintetica con il cliente indicato (blocco di DatiAnagrafici).</summary>
    private static string InvoiceTo(string vat, string supplier, string customerIds, params string[] bodies) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <p:FatturaElettronica versione="FPR12" xmlns:p="http://ivaservizi.agenziaentrate.gov.it/docs/xsd/fatture/v1.2">
          <FatturaElettronicaHeader>
            <CedentePrestatore>
              <DatiAnagrafici>
                <IdFiscaleIVA><IdPaese>IT</IdPaese><IdCodice>{vat}</IdCodice></IdFiscaleIVA>
                <Anagrafica><Denominazione>{supplier}</Denominazione></Anagrafica>
              </DatiAnagrafici>
              <Sede><Indirizzo>Via Roma</Indirizzo><CAP>20100</CAP><Comune>Milano</Comune></Sede>
            </CedentePrestatore>
            <CessionarioCommittente>
              <DatiAnagrafici>
                {customerIds}
                <Anagrafica><Nome>Mario</Nome><Cognome>Rossi</Cognome></Anagrafica>
              </DatiAnagrafici>
              <Sede><Indirizzo>Via Verdi</Indirizzo><CAP>00100</CAP><Comune>Roma</Comune></Sede>
            </CessionarioCommittente>
          </FatturaElettronicaHeader>
          {string.Join("\n", bodies)}
        </p:FatturaElettronica>
        """;

    /// <summary>Fattura semplificata FSM10 minima (TD07).</summary>
    private const string SimplifiedInvoice = """
        <?xml version="1.0" encoding="UTF-8"?>
        <p:FatturaElettronicaSemplificata versione="FSM10" xmlns:p="http://ivaservizi.agenziaentrate.gov.it/docs/xsd/fatture/v1.0">
          <FatturaElettronicaHeader>
            <CedentePrestatore>
              <IdFiscaleIVA><IdPaese>IT</IdPaese><IdCodice>01234567890</IdCodice></IdFiscaleIVA>
              <Denominazione>Bar Sport</Denominazione>
            </CedentePrestatore>
          </FatturaElettronicaHeader>
          <FatturaElettronicaBody>
            <DatiGenerali>
              <DatiGeneraliDocumento>
                <TipoDocumento>TD07</TipoDocumento>
                <Divisa>EUR</Divisa>
                <Data>2026-01-01</Data>
                <Numero>5</Numero>
              </DatiGeneraliDocumento>
            </DatiGenerali>
            <DatiBeniServizi>
              <Descrizione>Caffè</Descrizione>
              <Importo>12.20</Importo>
              <DatiIVA><Aliquota>22.00</Aliquota></DatiIVA>
            </DatiBeniServizi>
          </FatturaElettronicaBody>
        </p:FatturaElettronicaSemplificata>
        """;
}
