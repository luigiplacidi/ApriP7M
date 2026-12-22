using System.IO.Compression;
using System.Text;
using ApriP7M.Core.Batch;
using ApriP7M.Core.Invoice;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Conversione in blocco: rinomina dei PDF prodotti, tetto massimo di
/// documenti, tolleranza ai file corrotti, riepilogo CSV. I file di prova sono creati
/// in una cartella temporanea e rimossi alla fine: nessuna dipendenza esterna.
/// </summary>
public class BatchConversionTests : IDisposable
{
    private readonly string _root;

    public BatchConversionTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "aprip7m-batch-tests", Guid.NewGuid().ToString("N"));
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
            // Pulizia best effort: un file ancora bloccato non deve far fallire i test.
        }
    }

    // ------------------------------------------------------------------
    // Rinomina: schema data_fornitore_numero
    // ------------------------------------------------------------------

    [Fact]
    public void Naming_UsesDateSupplierNumber()
    {
        var summary = new InvoiceSummary
        {
            Date = "2026-01-15",
            SupplierName = "Acme S.r.l.",
            Number = "2026/001"
        };

        // Il punto delle sigle si toglie ("Srl", non "S-r-l"): il fornitore
        // resta leggibile con le sue maiuscole/minuscole originali.
        Assert.Equal("2026-01-15_Acme-Srl_2026-001.pdf",
            InvoiceFileNaming.BuildPdfFileName(summary, "fattura.xml"));
    }

    [Fact]
    public void Naming_SupplierPunctuation_BecomesDashesKeepingCase()
    {
        // Esempio del task: spazi e "&" diventano un solo trattino, i punti
        // della sigla "S.N.C." si tolgono invece di spezzarla lettera per lettera.
        var summary = new InvoiceSummary { SupplierName = "ROSSI MARIO & FIGLI S.N.C." };

        Assert.Equal("ROSSI-MARIO-FIGLI-SNC.pdf",
            InvoiceFileNaming.BuildPdfFileName(summary, "x.xml"));
    }

    [Fact]
    public void Naming_NumberWithSpaceAndSlash_BecomesDashes()
    {
        var summary = new InvoiceSummary { Number = "FPR 12/26" };

        Assert.Equal("FPR-12-26.pdf", InvoiceFileNaming.BuildPdfFileName(summary, "x.xml"));
    }

    [Fact]
    public void Naming_CreditNoteTD04_StartsWithNC()
    {
        var summary = new InvoiceSummary
        {
            DocumentType = "TD04",
            Date = "2026-01-15",
            SupplierName = "Acme",
            Number = "7"
        };

        Assert.Equal("NC_2026-01-15_Acme_7.pdf", InvoiceFileNaming.BuildPdfFileName(summary, "x.xml"));
    }

    [Fact]
    public void Naming_CreditNoteTD08_StartsWithNC()
    {
        var summary = new InvoiceSummary { DocumentType = "TD08", SupplierName = "Acme", Number = "7" };

        Assert.StartsWith("NC_", InvoiceFileNaming.BuildPdfFileName(summary, "x.xml"));
    }

    [Fact]
    public void Naming_Lot_AppendsRemainingCountToNumber()
    {
        // Lotto di 3 fatture: nel nome resta il numero del primo corpo con
        // "+2" (due fatture in più), non il solo numero del primo corpo.
        var summary = new InvoiceSummary { FirstNumber = "123", DocumentCount = 3, SupplierName = "Acme" };

        Assert.Equal("Acme_123+2.pdf", InvoiceFileNaming.BuildPdfFileName(summary, "x.xml"));
    }

    [Fact]
    public void Naming_NormalizesItalianDate()
    {
        var summary = new InvoiceSummary { Date = "15/01/2026", Number = "7" };

        Assert.Equal("2026-01-15_7.pdf", InvoiceFileNaming.BuildPdfFileName(summary, "fattura.xml"));
    }

    [Fact]
    public void Naming_IgnoresTimePartOfDate()
    {
        var summary = new InvoiceSummary { Date = "2026-03-02T00:00:00", Number = "12" };

        Assert.Equal("2026-03-02_12.pdf", InvoiceFileNaming.BuildPdfFileName(summary, "fattura.xml"));
    }

    // --- Dati mancanti: il nome degrada con grazia -----------------------

    [Fact]
    public void Naming_FallsBackToOriginalNameWhenSummaryIsNull()
    {
        Assert.Equal("IT01234567890_00001.pdf",
            InvoiceFileNaming.BuildPdfFileName(null, "IT01234567890_00001.xml.p7m"));
    }

    [Fact]
    public void Naming_FallsBackToOriginalNameWhenAllFieldsAreEmpty()
    {
        var summary = new InvoiceSummary();

        Assert.Equal("fattura-vuota.pdf",
            InvoiceFileNaming.BuildPdfFileName(summary, "fattura-vuota.xml"));
    }

    [Fact]
    public void Naming_OmitsMissingSegments()
    {
        // Senza fornitore restano data e numero, senza segmenti vuoti in mezzo.
        var summary = new InvoiceSummary { Date = "2026-01-15", Number = "2026/001" };
        Assert.Equal("2026-01-15_2026-001.pdf", InvoiceFileNaming.BuildPdfFileName(summary, "x.xml"));

        // Con il solo fornitore il nome è quello.
        var onlySupplier = new InvoiceSummary { SupplierName = "Acme" };
        Assert.Equal("Acme.pdf", InvoiceFileNaming.BuildPdfFileName(onlySupplier, "x.xml"));
    }

    [Fact]
    public void Naming_UsesGenericStemWhenEverythingIsMissing()
    {
        Assert.Equal("documento.pdf", InvoiceFileNaming.BuildPdfFileName(null, ""));
        Assert.Equal("documento.pdf", InvoiceFileNaming.BuildPdfFileName(null, null));
    }

    // --- Caratteri non validi su Windows --------------------------------

    [Fact]
    public void Naming_RemovesInvalidCharactersFromSegments()
    {
        var summary = new InvoiceSummary
        {
            Date = "2026-01-15",
            SupplierName = "Ditta <Rossi> / \"Figli\" | & Co.",
            Number = "A\\2026*01?"
        };

        var name = InvoiceFileNaming.BuildPdfFileName(summary, "fattura.xml");

        Assert.DoesNotContain('<', name);
        Assert.DoesNotContain('>', name);
        Assert.DoesNotContain(':', name);
        Assert.DoesNotContain('"', name);
        Assert.DoesNotContain('/', name);
        Assert.DoesNotContain('\\', name);
        Assert.DoesNotContain('|', name);
        Assert.DoesNotContain('?', name);
        Assert.DoesNotContain('*', name);
        Assert.Equal("2026-01-15_Ditta-Rossi-Figli-Co_A-2026-01.pdf", name);
    }

    [Fact]
    public void Naming_StripsInvalidCharactersFromOriginalName()
    {
        // Il nome originale può arrivare da una entry ZIP con percorso dentro.
        var name = InvoiceFileNaming.BuildPdfFileName(null, "cartella/sotto\\fat:tura?.xml");

        Assert.Equal("fat_tura_.pdf", name);
    }

    [Fact]
    public void Naming_DoesNotEndWithDotOrSpace()
    {
        var name = InvoiceFileNaming.BuildPdfFileName(null, "documento . .xml");

        Assert.False(name.StartsWith('.'));
        Assert.EndsWith(".pdf", name);
        Assert.DoesNotContain(". .pdf", name);
    }

    [Fact]
    public void Naming_EscapesWindowsReservedNames()
    {
        Assert.Equal("_CON.pdf", InvoiceFileNaming.BuildPdfFileName(null, "CON.xml"));
        Assert.Equal("_nul.pdf", InvoiceFileNaming.BuildPdfFileName(null, "nul.pdf"));
    }

    [Fact]
    public void Naming_KeepsFileNameShort()
    {
        var summary = new InvoiceSummary
        {
            Date = "2026-01-15",
            SupplierName = new string('A', 300),
            Number = new string('9', 300)
        };

        var name = InvoiceFileNaming.BuildPdfFileName(summary, "fattura.xml");

        Assert.True(name.Length <= 120, $"nome troppo lungo: {name.Length}");
        Assert.EndsWith(".pdf", name);
    }

    [Fact]
    public void MakeUnique_AddsProgressiveSuffix()
    {
        var taken = new HashSet<string> { "fattura.pdf", "fattura (2).pdf" };

        Assert.Equal("fattura (3).pdf", InvoiceFileNaming.MakeUnique("fattura.pdf", taken.Contains));
        Assert.Equal("libero.pdf", InvoiceFileNaming.MakeUnique("libero.pdf", taken.Contains));
    }

    // ------------------------------------------------------------------
    // Conversione in blocco
    // ------------------------------------------------------------------

    [Fact]
    public async Task Convert_InvoiceAndPdf_WritesBothFiles()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "fattura.xml", "2026-01-15", "Acme S.r.l.", "2026/001", "122.00");
        File.WriteAllBytes(Path.Combine(source, "allegato.pdf"), MinimalPdf);

        var destination = Path.Combine(_root, "out");
        var result = await Run(destination, Files(source, "fattura.xml", "allegato.pdf"));

        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(0, result.FailedCount);
        Assert.False(result.Canceled);

        Assert.True(File.Exists(Path.Combine(destination, "2026-01-15_Acme-Srl_2026-001.pdf")));
        Assert.True(File.Exists(Path.Combine(destination, "allegato.pdf")));

        // Ogni file prodotto è davvero un PDF.
        foreach (var item in result.Items)
        {
            Assert.NotNull(item.OutputPath);
            var head = File.ReadAllBytes(item.OutputPath!).Take(4).ToArray();
            Assert.Equal(Encoding.ASCII.GetBytes("%PDF"), head);
        }
    }

    [Fact]
    public async Task Convert_CreatesDestinationFolder()
    {
        var source = NewFolder("in");
        File.WriteAllBytes(Path.Combine(source, "doc.pdf"), MinimalPdf);

        var destination = Path.Combine(_root, "nuova", "sotto");
        Assert.False(Directory.Exists(destination));

        var result = await Run(destination, Files(source, "doc.pdf"));

        Assert.True(Directory.Exists(destination));
        Assert.Equal(1, result.SucceededCount);
    }

    // --- Un file corrotto non deve fermare il blocco ---------------------

    [Fact]
    public async Task Convert_CorruptedFile_DoesNotStopTheBatch()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "prima.xml", "2026-01-10", "Alfa", "1", "10.00");
        File.WriteAllBytes(Path.Combine(source, "rotto.p7m"), Encoding.ASCII.GetBytes("questo non è un p7m"));
        WriteInvoice(source, "terza.xml", "2026-01-12", "Beta", "3", "30.00");

        var destination = Path.Combine(_root, "out");
        var result = await Run(destination, Files(source, "prima.xml", "rotto.p7m", "terza.xml"));

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(1, result.FailedCount);

        var failed = Assert.Single(result.Items, i => i.Status == BatchItemStatus.Failed);
        Assert.EndsWith("rotto.p7m", failed.SourcePath);
        Assert.False(string.IsNullOrWhiteSpace(failed.ErrorMessage));
        Assert.Null(failed.OutputPath);

        // I due documenti validi sono stati scritti comunque.
        Assert.True(File.Exists(Path.Combine(destination, "2026-01-10_Alfa_1.pdf")));
        Assert.True(File.Exists(Path.Combine(destination, "2026-01-12_Beta_3.pdf")));
    }

    [Fact]
    public async Task Convert_MissingFile_IsReportedAndBatchContinues()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "valida.xml", "2026-02-01", "Gamma", "9", "50.00");

        var destination = Path.Combine(_root, "out");
        var paths = new[] { Path.Combine(source, "inesistente.xml"), Path.Combine(source, "valida.xml") };

        var result = await Run(destination, paths);

        Assert.Equal(1, result.SucceededCount);
        Assert.Equal(1, result.FailedCount);
    }

    [Fact]
    public async Task Convert_NonInvoiceXml_IsSkippedNotFailed()
    {
        var source = NewFolder("in");
        File.WriteAllText(Path.Combine(source, "note.xml"), "<note><riga>ciao</riga></note>");

        var result = await Run(Path.Combine(_root, "out"), Files(source, "note.xml"));

        var item = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Skipped, item.Status);
        Assert.Contains("non è una fattura", item.ErrorMessage);
    }

    // --- Tetto massimo di documenti (opzione della Core) --------------------

    [Fact]
    public async Task Convert_AllDocuments_AreConverted()
    {
        var source = NewFolder("in");
        for (var i = 1; i <= 4; i++)
        {
            WriteInvoice(source, $"f{i}.xml", "2026-01-0" + i, "Fornitore" + i, i.ToString(), "10.00");
        }

        var result = await Run(Path.Combine(_root, "out"),
            Files(source, "f1.xml", "f2.xml", "f3.xml", "f4.xml"));

        Assert.Equal(4, result.SucceededCount);
        Assert.Equal(0, result.SkippedCount);
    }

    // --- Conflitti di nome ----------------------------------------------

    [Fact]
    public async Task Convert_RenameUnique_KeepsBothFiles()
    {
        var source = NewFolder("in");
        // Due fornitori diversi che si chiamano entrambi "Acme", stessa data e
        // stesso numero: fatture diverse, ma stesso nome proposto.
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");
        WriteInvoice(source, "b.xml", "2026-01-15", "Acme", "1", "10.00", vat: OtherVat);

        var destination = Path.Combine(_root, "out");
        var result = await Run(destination, Files(source, "a.xml", "b.xml"),
            onExists: FileConflictPolicy.RenameUnique);

        Assert.Equal(2, result.SucceededCount);
        Assert.True(File.Exists(Path.Combine(destination, "2026-01-15_Acme_1.pdf")));
        Assert.True(File.Exists(Path.Combine(destination, "2026-01-15_Acme_1 (2).pdf")));
    }

    [Fact]
    public async Task Convert_NameCollision_MarksWasRenamed()
    {
        var source = NewFolder("in");
        // Due fatture distinte (fornitori diversi, entrambi "Acme") con lo
        // stesso nome proposto, quindi la seconda deve essere rinominata "(2)".
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");
        WriteInvoice(source, "b.xml", "2026-01-15", "Acme", "1", "10.00", vat: OtherVat);

        var destination = Path.Combine(_root, "out");
        var result = await Run(destination, Files(source, "a.xml", "b.xml"),
            onExists: FileConflictPolicy.RenameUnique);

        Assert.Equal(2, result.SucceededCount);
        var first = result.Items[0];
        var second = result.Items[1];

        Assert.False(first.WasRenamed);
        Assert.True(second.WasRenamed);
        Assert.EndsWith(" (2).pdf", second.OutputPath);
    }

    [Fact]
    public async Task Convert_OriginalNameEndingInParenDigit_IsNotMarkedAsRenamed()
    {
        // Il file originale si chiama già "fattura (1).xml" (per esempio
        // scaricato due volte dal browser): il PDF prodotto finisce per
        // "(1).pdf" senza che ci sia stata nessuna collisione da risolvere.
        var source = NewFolder("in");
        WriteInvoice(source, "fattura (1).xml", "2026-01-15", "Acme", "1", "10.00");

        var destination = Path.Combine(_root, "out");
        var result = await Run(destination, Files(source, "fattura (1).xml"),
            scheme: BatchNamingScheme.OriginalName);

        var item = Assert.Single(result.Items);
        Assert.False(item.WasRenamed);
        Assert.True(File.Exists(Path.Combine(destination, "fattura (1).pdf")));
    }

    [Fact]
    public async Task Convert_Skip_LeavesExistingFileUntouched()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");

        var destination = NewFolder("out");
        var existing = Path.Combine(destination, "2026-01-15_Acme_1.pdf");
        File.WriteAllText(existing, "vecchio");

        var result = await Run(destination, Files(source, "a.xml"),
            onExists: FileConflictPolicy.Skip);

        var item = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Skipped, item.Status);
        Assert.Equal("vecchio", File.ReadAllText(existing));
        Assert.Single(Directory.GetFiles(destination));
    }

    [Fact]
    public async Task Convert_Overwrite_ReplacesExistingFile()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");

        var destination = NewFolder("out");
        var existing = Path.Combine(destination, "2026-01-15_Acme_1.pdf");
        File.WriteAllText(existing, "vecchio");

        var result = await Run(destination, Files(source, "a.xml"),
            onExists: FileConflictPolicy.Overwrite);

        Assert.Equal(1, result.SucceededCount);
        Assert.Single(Directory.GetFiles(destination));
        Assert.NotEqual("vecchio", File.ReadAllText(existing));
    }

    // --- Schema "come l'originale" --------------------------------------

    [Fact]
    public async Task Convert_OriginalNameScheme_KeepsSourceName()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "IT123_00007.xml", "2026-01-15", "Acme", "7", "10.00");

        var destination = Path.Combine(_root, "out");
        await Run(destination, Files(source, "IT123_00007.xml"),
            scheme: BatchNamingScheme.OriginalName);

        Assert.True(File.Exists(Path.Combine(destination, "IT123_00007.pdf")));
    }

    // --- Avanzamento e annullamento -------------------------------------

    [Fact]
    public async Task Convert_ReportsProgressForEveryFile()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");
        WriteInvoice(source, "b.xml", "2026-01-16", "Beta", "2", "20.00");

        var progress = new ProgressCollector();

        var converter = new BatchConverter();
        var result = await converter.ConvertAsync(
            Files(source, "a.xml", "b.xml"),
            new BatchConversionOptions { DestinationFolder = Path.Combine(_root, "out") },
            progress);

        Assert.Equal(2, result.SucceededCount);

        Assert.Equal(2, progress.Updates.Count);
        Assert.All(progress.Updates, u => Assert.Equal(2, u.Total));
        Assert.Equal(1, progress.Updates[0].Processed);
        Assert.Equal(2, progress.Updates[1].Processed);
        Assert.EndsWith("a.xml", progress.Updates[0].CurrentFile);
        Assert.Equal(BatchItemStatus.Converted, progress.Updates[0].LastResult!.Status);
    }

    // --- OnConverted: ogni PDF scritto si segnala subito, non solo a fine lavoro ---
    // Serve a chi chiama (la UI) per ricordare i documenti fatti man mano: se il
    // lavoro viene interrotto a metà, quelli già annotati non vengono ripetuti.

    [Fact]
    public async Task Convert_ReportsEachConvertedDocumentAsItHappens()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");
        WriteInvoice(source, "b.xml", "2026-01-16", "Beta", "2", "20.00");
        WriteInvoice(source, "c.xml", "2026-01-17", "Gamma", "3", "30.00");

        var reported = new List<BatchItemResult>();
        var destination = Path.Combine(_root, "out");

        var converter = new BatchConverter();
        var result = await converter.ConvertAsync(
            Files(source, "a.xml", "b.xml", "c.xml"),
            new BatchConversionOptions
            {
                DestinationFolder = destination,
                OnConverted = item => reported.Add(item)
            });

        Assert.Equal(3, result.SucceededCount);

        // Tre chiamate, una per documento, nello stesso ordine della conversione.
        Assert.Equal(3, reported.Count);
        Assert.Equal(
            result.Items.Select(i => i.DocumentKey).ToList(),
            reported.Select(r => r.DocumentKey).ToList());
        Assert.Equal(
            result.Items.Select(i => i.OutputPath).ToList(),
            reported.Select(r => r.OutputPath).ToList());

        Assert.All(reported, r =>
        {
            Assert.NotNull(r.DocumentKey);
            Assert.NotNull(r.OutputPath);
        });
    }

    [Fact]
    public async Task Convert_OnConvertedThrows_DoesNotStopTheBatch()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");
        WriteInvoice(source, "b.xml", "2026-01-16", "Beta", "2", "20.00");

        var converter = new BatchConverter();
        var result = await converter.ConvertAsync(
            Files(source, "a.xml", "b.xml"),
            new BatchConversionOptions
            {
                DestinationFolder = Path.Combine(_root, "out"),
                OnConverted = _ => throw new InvalidOperationException("boom")
            });

        // Un callback che fallisce non deve far perdere i documenti successivi.
        Assert.Equal(2, result.SucceededCount);
    }

    [Fact]
    public async Task Convert_Canceled_ReturnsPartialResult()
    {
        var source = NewFolder("in");
        for (var i = 1; i <= 3; i++)
        {
            WriteInvoice(source, $"f{i}.xml", "2026-01-0" + i, "Fornitore", i.ToString(), "10.00");
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // annullato prima di iniziare

        var converter = new BatchConverter();
        var result = await converter.ConvertAsync(
            Files(source, "f1.xml", "f2.xml", "f3.xml"),
            new BatchConversionOptions { DestinationFolder = Path.Combine(_root, "out") },
            progress: null,
            cancellationToken: cts.Token);

        Assert.True(result.Canceled);
        Assert.Equal(0, result.TotalCount);
    }

    [Fact]
    public async Task Convert_LeavesNoTempFiles_AndNothingToRemoveAfterwards()
    {
        var source = NewFolder("in");
        for (var i = 1; i <= 3; i++)
        {
            WriteInvoice(source, $"f{i}.xml", "2026-01-0" + i, "Fornitore" + i, i.ToString(), "10.00");
        }

        var destination = Path.Combine(_root, "out");
        var converter = new BatchConverter();

        await converter.ConvertAsync(Files(source, "f1.xml", "f2.xml", "f3.xml"),
            new BatchConversionOptions { DestinationFolder = destination });

        Assert.Empty(Directory.GetFiles(destination, "*.tmp"));
        Assert.Equal(0, converter.RemoveLeftoverTempFiles());
    }

    [Fact]
    public void TempFileRegistry_DeletesOnlyTheFilesStillRegistered()
    {
        var folder = NewFolder("temp");
        var left = Path.Combine(folder, "fattura.pdf.1a2b3c4d.tmp");
        var done = Path.Combine(folder, "altra.pdf.5e6f7a8b.tmp");
        var users = Path.Combine(folder, "mio.tmp");
        foreach (var path in new[] { left, done, users })
        {
            File.WriteAllText(path, "x");
        }

        var registry = new TempFileRegistry();
        registry.Add(left);
        registry.Add(done);
        registry.Remove(done);
        registry.Add(Path.Combine(folder, "gia-sparito.tmp"));

        Assert.Equal(0, registry.DeleteAll());

        Assert.False(File.Exists(left));
        Assert.True(File.Exists(done));   // tolto dall'elenco: non è più affar nostro
        Assert.True(File.Exists(users));  // un .tmp dell'utente non si tocca
        Assert.Equal(0, registry.Count);
    }

    [OnlyOnWindowsFact]
    public void TempFileRegistry_FileStillOpen_StaysRegistered()
    {
        var path = Path.Combine(NewFolder("aperto"), "x.pdf.12345678.tmp");
        var registry = new TempFileRegistry();
        registry.Add(path);

        using (new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.Equal(1, registry.DeleteAll());
            Assert.Equal(1, registry.Count);
        }

        Assert.Equal(0, registry.DeleteAll());
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Convert_EmptyList_ReturnsEmptyResult()
    {
        var result = await Run(Path.Combine(_root, "out"), Array.Empty<string>());

        Assert.Equal(0, result.TotalCount);
        Assert.False(result.Canceled);
    }

    // ------------------------------------------------------------------
    // Riepilogo CSV
    // ------------------------------------------------------------------

    [Fact]
    public async Task Csv_ContainsHeaderAndOneRowPerDocument()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "fattura.xml", "2026-01-15", "Acme S.r.l.", "2026/001", "122.00");
        File.WriteAllBytes(Path.Combine(source, "rotto.p7m"), Encoding.ASCII.GetBytes("non valido"));

        var result = await Run(Path.Combine(_root, "out"), Files(source, "fattura.xml", "rotto.p7m"));

        var csv = BatchCsvExporter.ToCsv(result);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(
            "Data;Fornitore;P.IVA fornitore;Cliente;P.IVA/C.F. cliente;Numero;Tipo;Imponibile;IVA;Totale;Valuta;File prodotto;Esito;Messaggio",
            lines[0]);
        Assert.Equal(3, lines.Length); // intestazione + 2 documenti

        Assert.Contains("2026-01-15", lines[1]);
        Assert.Contains("Acme S.r.l.", lines[1]);
        Assert.Contains("2026/001", lines[1]);
        // Importi con la virgola decimale e divisa in colonna a parte: così
        // Excel italiano li tratta come numeri e ci si possono fare le somme.
        Assert.Contains("122,00", lines[1]);
        Assert.Contains("EUR", lines[1]);
        Assert.DoesNotContain("122.00", lines[1]);
        Assert.Contains("2026-01-15_Acme-Srl_2026-001.pdf", lines[1]);
        Assert.Contains("Convertito", lines[1]);

        Assert.Contains("Non convertito", lines[2]);
    }

    [Fact]
    public void Csv_QuotesFieldsContainingTheSeparator()
    {
        var result = ResultWith(BatchItemResult.Converted(
            "/tmp/fattura.xml",
            "/tmp/out/fattura.pdf",
            "fattura",
            new InvoiceSummary
            {
                Date = "2026-01-15",
                SupplierName = "Rossi; Bianchi & \"Figli\"",
                Number = "1",
                TotalAmount = "10.00",
                Currency = "EUR"
            }));

        var row = BatchCsvExporter.ToCsv(result).Split("\r\n")[1];

        Assert.Contains("\"Rossi; Bianchi & \"\"Figli\"\"\"", row);
        // Il nome del file prodotto, non il percorso completo.
        Assert.Contains("fattura.pdf", row);
        Assert.DoesNotContain("/tmp/out/", row);
    }

    [Fact]
    public void Csv_NeutralizesFormulaLikeFields()
    {
        var result = ResultWith(BatchItemResult.Converted(
            "/tmp/x.xml", "/tmp/out/x.pdf", "x",
            new InvoiceSummary { SupplierName = "=CMD()", Number = "1" }));

        var row = BatchCsvExporter.ToCsv(result).Split("\r\n")[1];

        Assert.Contains("'=CMD()", row);
    }

    [Fact]
    public void Csv_LeavesEmptyColumnsForDocumentsWithoutInvoiceData()
    {
        var result = ResultWith(BatchItemResult.Failed("/tmp/rotto.p7m", "File danneggiato."));

        var row = BatchCsvExporter.ToCsv(result).Split("\r\n")[1];

        // 11 colonne di dati vuote (cliente compreso), poi esito e messaggio.
        Assert.Equal(";;;;;;;;;;;;Non convertito;File danneggiato.", row);
    }

    [Fact]
    public void CsvBytes_StartWithUtf8Bom()
    {
        var result = ResultWith(BatchItemResult.Converted(
            "/tmp/x.xml", "/tmp/out/x.pdf", "x",
            new InvoiceSummary { SupplierName = "Società Anonima", Number = "1" }));

        var bytes = BatchCsvExporter.ToCsvBytes(result);

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
        Assert.Contains("Società Anonima", Encoding.UTF8.GetString(bytes));
    }

    // ------------------------------------------------------------------
    // I metadati della fattura arrivano dal DocumentService
    // ------------------------------------------------------------------

    [Fact]
    public void DocumentService_InvoiceXml_ExposesInvoiceSummary()
    {
        var xml = Encoding.UTF8.GetBytes(Invoice("2026-01-15", "Acme S.r.l.", "2026/001", "122.00"));

        var doc = Assert.Single(new DocumentService().Open(xml, "fattura.xml"));

        Assert.NotNull(doc.InvoiceSummary);
        Assert.Equal("2026-01-15", doc.InvoiceSummary!.Date);
        Assert.Equal("Acme S.r.l.", doc.InvoiceSummary.SupplierName);
        Assert.Equal("2026/001", doc.InvoiceSummary.Number);
        Assert.Equal("122.00", doc.InvoiceSummary.TotalAmount);
        Assert.Equal("EUR", doc.InvoiceSummary.Currency);
        Assert.Equal("TD01", doc.InvoiceSummary.DocumentType);
        Assert.False(doc.InvoiceSummary.IsEmpty);
    }

    [Fact]
    public void DocumentService_Pdf_HasNoInvoiceSummary()
    {
        var doc = Assert.Single(new DocumentService().Open(MinimalPdf, "documento.pdf"));

        Assert.Null(doc.InvoiceSummary);
    }

    // ------------------------------------------------------------------
    // Correzioni della revisione: ripetizione, limite per documenti,
    // collisioni, progressivo, ZIP rovinati, CSV, nomi riservati
    // ------------------------------------------------------------------

    // --- "I prossimi 5": ripetendo si avanza sui documenti successivi ----

    [Fact]
    public async Task Convert_Repeat_AdvancesToTheNextDocuments()
    {
        // Una conversione interrotta (qui: fatta sui primi 5 file) e poi
        // ripetuta su tutti: i documenti già fatti si saltano, si fanno gli altri.
        var source = NewFolder("in");
        var names = new List<string>();
        for (var i = 1; i <= 12; i++)
        {
            var name = $"f{i:00}.xml";
            WriteInvoice(source, name, "2026-01-15", "Fornitore" + i, i.ToString(), "10.00");
            names.Add(name);
        }

        var paths = Files(source, names.ToArray());
        var destination = Path.Combine(_root, "out");

        // L'archivio delle chiavi lo tiene il chiamante: qui un semplice insieme.
        var converted = new HashSet<string>(StringComparer.Ordinal);
        void Remember(BatchConversionResult r)
        {
            foreach (var item in r.Items.Where(i => i.Status == BatchItemStatus.Converted))
            {
                converted.Add(item.DocumentKey!);
            }
        }

        var first = await Run(destination, paths.Take(5), isAlreadyConverted: converted.Contains);
        Remember(first);
        Assert.Equal(5, first.SucceededCount);
        Assert.Equal(0, first.AlreadyConvertedCount);

        var second = await Run(destination, paths, isAlreadyConverted: converted.Contains);
        Remember(second);
        Assert.Equal(5, second.AlreadyConvertedCount);
        Assert.Equal(7, second.SucceededCount);
        // Sono stati convertiti i file dal 6 al 12, non di nuovo i primi.
        Assert.All(second.Items.Where(i => i.Status == BatchItemStatus.Converted),
            i => Assert.Contains(Path.GetFileName(i.SourcePath), names.Skip(5)));

        // 12 documenti, 12 PDF distinti.
        Assert.Equal(12, converted.Count);
        Assert.Equal(12, Directory.GetFiles(destination).Length);

        var already = second.Items.First(i => i.Status == BatchItemStatus.AlreadyConverted);
        Assert.Equal("Già convertito in una conversione precedente.", already.ErrorMessage);
        Assert.Equal("Già convertito", BatchStatusText.Label(already.Status));
        Assert.Null(already.OutputPath);
    }

    [Fact]
    public async Task Convert_ModifiedFile_IsConvertedAgain()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");
        var paths = Files(source, "a.xml");
        var destination = Path.Combine(_root, "out");

        var converted = new HashSet<string>();
        var first = await Run(destination, paths, isAlreadyConverted: converted.Contains);
        converted.Add(Assert.Single(first.Items).DocumentKey!);

        // Stesso percorso ma contenuto diverso: la chiave cambia.
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "12345.00");
        File.SetLastWriteTimeUtc(paths[0], DateTime.UtcNow.AddMinutes(1));

        var second = await Run(destination, paths, isAlreadyConverted: converted.Contains);
        Assert.Equal(BatchItemStatus.Converted, Assert.Single(second.Items).Status);
    }

    [Fact]
    public void DocumentKey_IsStableAndNormalized()
    {
        var time = new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc);

        var a = BatchDocumentKey.ForFile(@"C:\Dati\Fatture\F1.xml", 1234, time);
        var b = BatchDocumentKey.ForFile("c:/dati/fatture/f1.xml", 1234, time);
        Assert.Equal(a, b);

        Assert.NotEqual(a, BatchDocumentKey.ForFile(@"C:\Dati\Fatture\F1.xml", 1235, time));
        Assert.NotEqual(a, BatchDocumentKey.ForFile(@"C:\Dati\Fatture\F1.xml", 1234, time.AddTicks(1)));

        Assert.Equal(a + "#0", BatchDocumentKey.ForDocument(a, 0));
        Assert.Equal(a + "#12", BatchDocumentKey.ForDocument(a, 12));
        Assert.Contains(time.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), a);
    }

    // --- Il limite conta i documenti, anche dentro uno ZIP --------------

    [Fact]
    public async Task Convert_Zip_EachDocumentHasItsKey_AndRepeatingSkipsThem()
    {
        var source = NewFolder("in");
        var zip = WriteZip(source, "fatture.zip", Enumerable.Range(1, 8)
            .Select(i => ($"f{i}.xml", Invoice("2026-02-0" + i, "Fornitore" + i, i.ToString(), "10.00")))
            .ToArray());
        var destination = Path.Combine(_root, "out");
        var converted = new HashSet<string>();

        var first = await Run(destination, [zip], isAlreadyConverted: converted.Contains);

        Assert.Equal(8, first.SucceededCount);
        Assert.Equal(8, Directory.GetFiles(destination).Length);

        // Chiavi distinte per ogni documento dello ZIP: file + "#indice".
        var keys = first.Items.Select(i => i.DocumentKey).ToList();
        Assert.Equal(8, keys.Distinct().Count());
        Assert.EndsWith("#0", keys[0]);
        Assert.EndsWith("#7", keys[7]);

        foreach (var item in first.Items.Where(i => i.Status == BatchItemStatus.Converted))
        {
            converted.Add(item.DocumentKey!);
        }

        var second = await Run(destination, [zip], isAlreadyConverted: converted.Contains);

        Assert.Equal(8, second.AlreadyConvertedCount);
        Assert.Equal(0, second.SucceededCount);
        Assert.Equal(8, Directory.GetFiles(destination).Length);
    }

    [Fact]
    public async Task Convert_FailedDocument_DoesNotStopTheOthers()
    {
        var source = NewFolder("in");
        File.WriteAllBytes(Path.Combine(source, "rotto.p7m"), Encoding.ASCII.GetBytes("non valido"));
        WriteInvoice(source, "a.xml", "2026-01-01", "Alfa", "1", "10.00");

        var result = await Run(Path.Combine(_root, "out"), Files(source, "rotto.p7m", "a.xml"));

        Assert.Equal(1, result.FailedCount);
        Assert.Equal(1, result.SucceededCount);
    }

    // --- Collisioni di nome dentro lo stesso lavoro ---------------------

    [Fact]
    public async Task Convert_Overwrite_SameNameInSameBatch_WritesDistinctPdfs()
    {
        var source = NewFolder("in");
        // 20 fatture di fornitori diversi che si chiamano tutti "Acme", con la
        // stessa data e lo stesso numero: stesso nome proposto per tutte.
        var zip = WriteZip(source, "stesse.zip", Enumerable.Range(1, 20)
            .Select(i => ($"f{i:00}.xml", Invoice("2026-01-15", "Acme", "1", "10.00",
                vat: i.ToString("00000000000", System.Globalization.CultureInfo.InvariantCulture))))
            .ToArray());
        var destination = Path.Combine(_root, "out");

        var result = await Run(destination, [zip], onExists: FileConflictPolicy.Overwrite);

        Assert.Equal(20, result.SucceededCount);
        Assert.Equal(20, Directory.GetFiles(destination).Length);
        Assert.Equal(20, result.Items.Select(i => i.OutputPath).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.True(File.Exists(Path.Combine(destination, "2026-01-15_Acme_1.pdf")));
        Assert.True(File.Exists(Path.Combine(destination, "2026-01-15_Acme_1 (20).pdf")));
    }

    [Fact]
    public async Task Convert_Overwrite_ReplacesTheProposedName_ButUniqueNameAvoidsExistingFiles()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");
        WriteInvoice(source, "b.xml", "2026-01-15", "Acme", "1", "10.00", vat: OtherVat); // un altro "Acme"

        var destination = NewFolder("out");
        File.WriteAllText(Path.Combine(destination, "2026-01-15_Acme_1.pdf"), "vecchio");
        File.WriteAllText(Path.Combine(destination, "2026-01-15_Acme_1 (2).pdf"), "vecchio");

        var result = await Run(destination, Files(source, "a.xml", "b.xml"),
            onExists: FileConflictPolicy.Overwrite);

        Assert.Equal(2, result.SucceededCount);

        // Il nome proposto viene sovrascritto, come chiesto.
        Assert.NotEqual("vecchio", File.ReadAllText(Path.Combine(destination, "2026-01-15_Acme_1.pdf")));

        // Il doppione del lavoro non finisce sopra un "(2)" che c'era già prima.
        Assert.Equal("vecchio", File.ReadAllText(Path.Combine(destination, "2026-01-15_Acme_1 (2).pdf")));
        Assert.Equal(Path.Combine(destination, "2026-01-15_Acme_1 (3).pdf"), result.Items[1].OutputPath);
        Assert.Equal(3, Directory.GetFiles(destination).Length);
    }

    [Fact]
    public async Task Convert_Skip_SameNameInSameBatch_UniqueNameAvoidsExistingFiles()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");
        WriteInvoice(source, "b.xml", "2026-01-15", "Acme", "1", "10.00", vat: OtherVat); // un altro "Acme"

        var destination = NewFolder("out");
        File.WriteAllText(Path.Combine(destination, "2026-01-15_Acme_1 (2).pdf"), "vecchio");

        var result = await Run(destination, Files(source, "a.xml", "b.xml"),
            onExists: FileConflictPolicy.Skip);

        Assert.Equal(2, result.SucceededCount);
        Assert.Equal("vecchio", File.ReadAllText(Path.Combine(destination, "2026-01-15_Acme_1 (2).pdf")));
        Assert.True(File.Exists(Path.Combine(destination, "2026-01-15_Acme_1 (3).pdf")));
    }

    // --- La cartella di destinazione non si rilegge mai ------------------

    [Fact]
    public async Task Convert_SourceEqualsDestination_RepeatedThreeTimes_NoDuplicates()
    {
        var folder = NewFolder("fatture");
        for (var i = 1; i <= 8; i++)
        {
            WriteInvoice(folder, $"f{i}.xml", "2026-01-15", "Fornitore" + i, i.ToString(), "10.00");
        }

        var converted = new HashSet<string>(StringComparer.Ordinal);

        // Come la UI: a ogni giro si rilegge il contenuto della cartella, che
        // ora contiene anche i PDF prodotti prima.
        async Task<BatchConversionResult> Round()
        {
            var result = await Run(folder, Directory.GetFiles(folder), isAlreadyConverted: converted.Contains);
            foreach (var item in result.Items.Where(i => i.Status == BatchItemStatus.Converted))
            {
                converted.Add(item.DocumentKey!);
            }
            return result;
        }

        var first = await Round();
        Assert.Equal(8, first.SucceededCount);
        Assert.Equal(0, first.ExcludedInDestinationCount);

        for (var round = 0; round < 2; round++)
        {
            var again = await Round();
            Assert.Equal(0, again.SucceededCount);
            Assert.Equal(8, again.ExcludedInDestinationCount);
            Assert.Equal(8, again.AlreadyConvertedCount);
            Assert.Equal(8, again.TotalCount);
            Assert.DoesNotContain(again.Items, i => i.SourcePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        }

        var pdfs = Directory.GetFiles(folder, "*.pdf");
        Assert.Equal(8, pdfs.Length);
        Assert.DoesNotContain(pdfs, p => Path.GetFileName(p).Contains("(2)"));
    }

    [Fact]
    public async Task Convert_DestinationInsideSource_WithSubfolders_IsNotReadAgain()
    {
        var source = NewFolder("archivio");
        var sub = Path.Combine(source, "gennaio");
        Directory.CreateDirectory(sub);
        WriteInvoice(source, "a.xml", "2026-01-15", "Alfa", "1", "10.00");
        WriteInvoice(sub, "b.xml", "2026-01-16", "Beta", "2", "10.00");
        File.WriteAllBytes(Path.Combine(sub, "scansione.pdf"), MinimalPdf);

        // Destinazione in una sottocartella della partenza.
        var destination = Path.Combine(source, "pdf");

        var first = await Run(destination, Directory.GetFiles(source, "*", SearchOption.AllDirectories));
        Assert.Equal(3, first.SucceededCount);
        Assert.Equal(0, first.ExcludedInDestinationCount);

        // Un PDF anche in una sottocartella della destinazione.
        var deeper = Path.Combine(destination, "vecchi");
        Directory.CreateDirectory(deeper);
        File.WriteAllBytes(Path.Combine(deeper, "altro.pdf"), MinimalPdf);

        var second = await Run(destination, Directory.GetFiles(source, "*", SearchOption.AllDirectories));

        // Si rifanno solo i tre file di partenza (qui senza memoria dei già
        // convertiti): i quattro PDF della destinazione non vengono toccati.
        Assert.Equal(4, second.ExcludedInDestinationCount);
        Assert.Equal(3, second.TotalCount);
        Assert.DoesNotContain(second.Items, i => BatchConverter.IsInsideFolder(i.SourcePath, destination));
        Assert.Equal(3, second.SucceededCount);
    }

    [Fact]
    public async Task Convert_SimilarFolderName_IsNotExcluded()
    {
        // "out" è la destinazione, "out2" no: il suo PDF va convertito.
        var other = NewFolder("out2");
        File.WriteAllBytes(Path.Combine(other, "scansione.pdf"), MinimalPdf);
        var destination = Path.Combine(_root, "out");

        var result = await Run(destination, Files(other, "scansione.pdf"));

        Assert.Equal(0, result.ExcludedInDestinationCount);
        Assert.Equal(1, result.SucceededCount);
    }

    [Theory]
    [InlineData(@"C:\PDF\a.pdf", @"C:\PDF", true)]
    [InlineData(@"C:\PDF\sotto\a.pdf", @"C:\PDF", true)]
    [InlineData(@"c:/pdf/Sotto/A.PDF", @"C:\PDF\", true)]
    [InlineData(@"C:\PDF2\a.pdf", @"C:\PDF", false)]
    [InlineData(@"C:\PDF", @"C:\PDF", false)]
    [InlineData(@"C:\PDF.pdf", @"C:\PDF", false)]
    [InlineData(@"C:\Altro\..\PDF\a.pdf", @"C:\PDF", true)]
    [InlineData(@"C:\PDF\..\Altro\a.pdf", @"C:\PDF", false)]
    [InlineData(@"C:\a.pdf", @"C:\", true)]
    [InlineData(@"D:\PDF\a.pdf", @"C:\PDF", false)]
    [InlineData(@"\\server\share\PDF\a.pdf", @"\\server\share\PDF", true)]
    [InlineData(@"\\server\share\PDF2\a.pdf", @"\\server\share\PDF", false)]
    [InlineData("/home/u/pdf/a.pdf", "/home/u/pdf", true)]
    [InlineData("/home/u/pdf2/a.pdf", "/home/u/pdf", false)]
    [InlineData("", @"C:\PDF", false)]
    [InlineData(@"C:\PDF\a.pdf", "", false)]
    public void IsInsideFolder_ComparesNormalizedPaths(string file, string folder, bool expected)
    {
        Assert.Equal(expected, BatchConverter.IsInsideFolder(file, folder));
    }

    [Theory]
    [InlineData(@"C:\PDF\a.pdf", true)]
    [InlineData(@"C:\PDF\a.PDF", true)]
    [InlineData(@"C:\PDF\a.pdf.p7m", false)]
    [InlineData(@"C:\PDF\a.xml", false)]
    [InlineData(@"C:\PDF\a.zip", false)]
    [InlineData(@"C:\PDF2\a.pdf", false)]
    public void IsInDestination_OnlyPdfsInsideTheDestination(string file, bool expected)
    {
        Assert.Equal(expected, BatchConverter.IsInDestination(file, @"C:\PDF"));
    }

    [Fact]
    public async Task Convert_Skip_SameNameInSameBatch_IsRenamedNotSkipped()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-15", "Acme", "1", "10.00");
        WriteInvoice(source, "b.xml", "2026-01-15", "Acme", "1", "10.00", vat: OtherVat); // un altro "Acme"

        var destination = Path.Combine(_root, "out");
        var result = await Run(destination, Files(source, "a.xml", "b.xml"),
            onExists: FileConflictPolicy.Skip);

        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(0, result.SkippedCount);
        Assert.DoesNotContain(result.Items, i => (i.ErrorMessage ?? "").Contains("esiste già"));
        Assert.True(File.Exists(Path.Combine(destination, "2026-01-15_Acme_1 (2).pdf")));
    }

    // --- Progressivo {n} senza buchi ------------------------------------

    [Fact]
    public async Task Convert_SequenceCountsOnlyWrittenPdfs()
    {
        var source = NewFolder("in");
        WriteInvoice(source, "a.xml", "2026-01-01", "Alfa", "1", "10.00");
        File.WriteAllBytes(Path.Combine(source, "rotto.p7m"), Encoding.ASCII.GetBytes("non valido"));
        File.WriteAllText(Path.Combine(source, "note.xml"), "<note><riga>ciao</riga></note>");
        WriteInvoice(source, "b.xml", "2026-01-02", "Beta", "2", "10.00");

        var destination = Path.Combine(_root, "out");
        var result = await Run(destination, Files(source, "a.xml", "rotto.p7m", "note.xml", "b.xml"),
            scheme: BatchNamingScheme.Custom, pattern: "{n}_{nome}");

        Assert.Equal(2, result.SucceededCount);
        Assert.True(File.Exists(Path.Combine(destination, "001_a.pdf")));
        Assert.True(File.Exists(Path.Combine(destination, "002_b.pdf")));
    }

    // --- Entry ZIP rovinate ---------------------------------------------

    [Fact]
    public async Task Convert_ZipWithBrokenEntry_ReportsAnError()
    {
        var source = NewFolder("in");
        var zip = WriteZip(source, "misto.zip",
            ("a.xml", Invoice("2026-03-01", "Alfa", "1", "10.00")),
            ("rotta.xml.p7m", "questo non è un p7m"),
            ("b.xml", Invoice("2026-03-02", "Beta", "2", "10.00")));

        var result = await Run(Path.Combine(_root, "out"), [zip]);

        Assert.Equal(2, result.SucceededCount);
        var failed = Assert.Single(result.Items, i => i.Status == BatchItemStatus.Failed);
        Assert.Contains("1 file dell'archivio non si è potuto aprire", failed.ErrorMessage);
        Assert.Contains("rotta.xml.p7m", failed.ErrorMessage);
        Assert.Null(failed.DocumentKey);

        // L'apertura singola resta tollerante: i documenti validi si vedono comunque.
        Assert.Equal(2, new DocumentService().Open(zip).Count);
    }

    [Fact]
    public async Task Convert_ZipWithOnlyBrokenEntries_FailsWithCount()
    {
        var source = NewFolder("in");
        var zip = WriteZip(source, "rotto.zip",
            ("x.p7m", "non valido"),
            ("y.p7m", "non valido"));

        var result = await Run(Path.Combine(_root, "out"), [zip]);

        var failed = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Failed, failed.Status);
        Assert.Contains("2 file dell'archivio non si sono potuti aprire", failed.ErrorMessage);
    }

    [Fact]
    public async Task Convert_ZipWithoutDocuments_IsMarkedEmptyArchive()
    {
        // Uno ZIP vuoto (o con soli file non convertibili): non è un "problema"
        // da segnalare come i documenti rovinati, solo un archivio senza fatture.
        var source = NewFolder("in");
        var zip = WriteZip(source, "vuoto.zip");

        var result = await Run(Path.Combine(_root, "out"), [zip]);

        var item = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Skipped, item.Status);
        Assert.True(item.IsEmptyArchive);
    }

    // --- CSV ------------------------------------------------------------

    [Fact]
    public void Csv_OnlyDocumentsConvertedInThisRun()
    {
        // onlyInvoices tiene solo i documenti convertiti in questo giro: un
        // "già convertito" (da un giro precedente) è rumore, non va risommato.
        var invoice = new InvoiceSummary { Date = "2026-01-15", Number = "1" };
        var result = ResultWith(
            BatchItemResult.Converted("/tmp/a.xml", "/tmp/out/a.pdf", "a", invoice),
            BatchItemResult.AlreadyConverted("/tmp/b.xml", "chiave-b", "b", invoice));

        var righe = BatchCsvExporter.ToCsv(result, onlyInvoices: true)
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(2, righe.Length); // intestazione + 1 sola riga
        Assert.Contains("Convertito", righe[1]);
    }

    [Fact]
    public void CreditNote_TD08_IsNegative()
    {
        var summary = new InvoiceSummary
        {
            DocumentType = "TD08",
            Number = "1",
            Date = "2026-01-15",
            TaxableAmount = "100.00",
            Tax = "22.00",
            TotalAmount = "122.00"
        };

        Assert.True(summary.IsCreditNote);

        var result = ResultWith(BatchItemResult.Converted("/tmp/x.xml", "/tmp/out/x.pdf", "x", summary));
        var columns = BatchCsvExporter.ToCsv(result).Split("\r\n")[1].Split(';');

        Assert.Equal("-100,00", columns[7]);
        Assert.Equal("-22,00", columns[8]);
        Assert.Equal("-122,00", columns[9]);
    }

    [Fact]
    public void Csv_DateWithTime_IsDateOnly()
    {
        var summary = new InvoiceSummary { Date = "2026-09-15T00:00:00", Number = "1" };
        var result = ResultWith(BatchItemResult.Converted("/tmp/x.xml", "/tmp/out/x.pdf", "x", summary));

        var columns = BatchCsvExporter.ToCsv(result).Split("\r\n")[1].Split(';');

        Assert.Equal("2026-09-15", columns[0]);
    }

    [Fact]
    public void Csv_NeutralizesLeadingMinusButKeepsNegativeAmounts()
    {
        var result = ResultWith(BatchItemResult.Converted(
            "/tmp/x.xml", "/tmp/out/x.pdf", "x",
            new InvoiceSummary
            {
                SupplierName = "-2+3+cmd|' /C calc'!A0",
                Number = "-12,50",
                TotalAmount = "-12.50",
                DocumentType = "\t=1+1",
                SupplierVatNumber = "\r=1"
            }));

        var row = BatchCsvExporter.ToCsv(result).Split("\r\n")[1];
        var columns = row.Split(';');

        Assert.Equal("'-2+3+cmd|' /C calc'!A0", columns[1]);
        // Numero fattura e P.IVA escono come testo (="..."), così Excel non li
        // trasforma in date o numeri: il valore non può uscire dalle virgolette.
        Assert.Equal("\"=\"\"-12,50\"\"\"", columns[5]);
        Assert.Equal("-12,50", columns[9]);   // importo negativo: resta numero
        Assert.Equal("'=1+1", columns[6]);                  // tipo ripulito e neutralizzato
        Assert.Equal("\"=\"\"=1\"\"\"", columns[2]);         // a capo tolto, resta testo
    }

    [Fact]
    public void Csv_SuggestedFileNameContainsTheDate()
    {
        Assert.Equal("elenco-fatture-2026-09-23.csv",
            BatchCsvExporter.SuggestFileName(new DateTime(2026, 9, 23)));
    }

    // --- Nomi riservati di Windows --------------------------------------

    [Fact]
    public void Naming_EscapesReservedNamesWithExtraExtensions()
    {
        Assert.Equal("_nul.backup.pdf", InvoiceFileNaming.BuildPdfFileName(null, "nul.backup.pdf"));
        Assert.Equal("_CON.x.pdf", InvoiceFileNaming.BuildPdfFileName(null, "CON.x.pdf"));
        Assert.Equal("_COM0.pdf", InvoiceFileNaming.BuildPdfFileName(null, "COM0.xml"));
        Assert.Equal("_lpt0.pdf", InvoiceFileNaming.FromOriginalName("lpt0.pdf"));
        Assert.Equal("_COM\u00B9.pdf", InvoiceFileNaming.FromOriginalName("COM\u00B9.xml"));
        Assert.Equal("_LPT\u00B3.dati.pdf", InvoiceFileNaming.FromOriginalName("LPT\u00B3.dati.pdf"));

        // Nomi che contengono un nome riservato ma non lo sono.
        Assert.Equal("console.pdf", InvoiceFileNaming.FromOriginalName("console.pdf"));
        Assert.Equal("null.backup.pdf", InvoiceFileNaming.FromOriginalName("null.backup.pdf"));
    }

    // ------------------------------------------------------------------
    // Helper
    // ------------------------------------------------------------------

    private static readonly byte[] MinimalPdf = Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF");

    private string NewFolder(string name)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Scrive uno ZIP con le entry indicate (nome, testo) e ne restituisce il percorso.</summary>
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

    private static string[] Files(string folder, params string[] names)
        => names.Select(n => Path.Combine(folder, n)).ToArray();

    private static Task<BatchConversionResult> Run(
        string destination,
        IEnumerable<string> paths,
        BatchNamingScheme scheme = BatchNamingScheme.InvoiceMetadata,
        FileConflictPolicy onExists = FileConflictPolicy.RenameUnique,
        Func<string, bool>? isAlreadyConverted = null,
        string? pattern = null)
        => new BatchConverter().ConvertAsync(paths, new BatchConversionOptions
        {
            DestinationFolder = destination,
            NamingScheme = scheme,
            NamingPattern = pattern,
            OnFileExists = onExists,
            // Qui c'è una sola cartella dei PDF: la storia non guarda la cartella.
            IsAlreadyConverted = isAlreadyConverted is null ? null : (_, key) => isAlreadyConverted(key)
        });

    /// <summary>
    /// Raccoglitore sincrono di avanzamenti: a differenza di
    /// <see cref="Progress{T}"/> non rimanda la consegna al contesto di
    /// sincronizzazione, quindi il test non dipende dai tempi.
    /// </summary>
    private sealed class ProgressCollector : IProgress<BatchProgress>
    {
        public List<BatchProgress> Updates { get; } = new();

        public void Report(BatchProgress value) => Updates.Add(value);
    }

    private static BatchConversionResult ResultWith(params BatchItemResult[] items)
        => new() { Items = items };

    private static void WriteInvoice(
        string folder, string fileName, string date, string supplier, string number, string total,
        string vat = DefaultVat)
        => File.WriteAllText(Path.Combine(folder, fileName), Invoice(date, supplier, number, total, vat), Encoding.UTF8);

    private const string DefaultVat = "01234567890";
    private const string OtherVat = "09876543210";

    /// <summary>
    /// Fattura FatturaPA sintetica minima, con i campi che ci servono.
    /// Stessa P.IVA, data e numero sono la stessa fattura (vedi InvoiceIdentity):
    /// per avere due fatture diverse con lo stesso nome di PDF si cambia la P.IVA.
    /// </summary>
    private static string Invoice(string date, string supplier, string number, string total,
        string vat = DefaultVat) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <p:FatturaElettronica versione="FPR12" xmlns:p="http://ivaservizi.agenziaentrate.gov.it/docs/xsd/fatture/v1.2">
          <FatturaElettronicaHeader>
            <CedentePrestatore>
              <DatiAnagrafici>
                <IdFiscaleIVA><IdPaese>IT</IdPaese><IdCodice>{vat}</IdCodice></IdFiscaleIVA>
                <Anagrafica><Denominazione>{supplier}</Denominazione></Anagrafica>
              </DatiAnagrafici>
              <Sede><Indirizzo>Via Roma</Indirizzo><NumeroCivico>1</NumeroCivico><CAP>20100</CAP><Comune>Milano</Comune><Provincia>MI</Provincia></Sede>
            </CedentePrestatore>
            <CessionarioCommittente>
              <DatiAnagrafici>
                <CodiceFiscale>RSSMRA80A01F205X</CodiceFiscale>
                <Anagrafica><Nome>Mario</Nome><Cognome>Rossi</Cognome></Anagrafica>
              </DatiAnagrafici>
              <Sede><Indirizzo>Via Verdi</Indirizzo><CAP>00100</CAP><Comune>Roma</Comune></Sede>
            </CessionarioCommittente>
          </FatturaElettronicaHeader>
          <FatturaElettronicaBody>
            <DatiGenerali>
              <DatiGeneraliDocumento>
                <TipoDocumento>TD01</TipoDocumento>
                <Divisa>EUR</Divisa>
                <Data>{date}</Data>
                <Numero>{number}</Numero>
                <ImportoTotaleDocumento>{total}</ImportoTotaleDocumento>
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
        </p:FatturaElettronica>
        """;
}
