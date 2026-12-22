using System.IO.Compression;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using ApriP7M.Core.Batch;
using ApriP7M.Core.Detection;
using ApriP7M.Core.Signatures;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// "Converti tanti documenti" dalla 2.0: risultati accanto ai file originali,
/// anche il documento originale contenuto nei file firmati, e i documenti
/// firmati che non diventano PDF salvati com'è invece di essere saltati.
/// I file sono creati in una cartella temporanea e firmati con <see cref="TestPki"/>.
/// </summary>
public class BatchExtractOriginalTests : IDisposable
{
    private readonly string _root;

    public BatchExtractOriginalTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "aprip7m-extract-tests", Guid.NewGuid().ToString("N"));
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
    // Accanto ai file originali
    // ------------------------------------------------------------------

    [Fact]
    public async Task NextToOriginals_WritesPdfBesideEachSource_InSubfolders()
    {
        var rossi = NewFolder(@"Clienti\Rossi");
        var bianchi = NewFolder(@"Clienti\Bianchi");
        var a = WriteSigned(rossi, "IT01234567890_00001.xml.p7m", Invoice("2026-01-15", "Alfa", "1"));
        var b = WriteSigned(bianchi, "IT01234567890_00002.xml.p7m", Invoice("2026-01-16", "Beta", "2"));
        var destination = Path.Combine(_root, "Apri P7M - PDF");

        var result = await Run([a, b], OutputLocation.NextToOriginals, destination: destination);

        Assert.Equal(2, result.SucceededCount);
        var first = result.Items.Single(i => i.SourcePath == a);
        var second = result.Items.Single(i => i.SourcePath == b);
        Assert.Equal(rossi, Path.GetDirectoryName(first.OutputPath));
        Assert.Equal(bianchi, Path.GetDirectoryName(second.OutputPath));
        Assert.True(File.Exists(first.OutputPath));
        Assert.True(File.Exists(second.OutputPath));

        // Con "accanto" la cartella dei PDF di sempre non si crea nemmeno.
        Assert.False(Directory.Exists(destination));
    }

    [Fact]
    public async Task NextToOriginals_ZipDocuments_GoInFolderNextToZip()
    {
        var download = NewFolder("Download");
        var zip = WriteZip(download, "fatture.zip",
            ("a.xml", Encoding.UTF8.GetBytes(Invoice("2026-02-01", "Alfa", "10"))),
            ("b.xml", Encoding.UTF8.GetBytes(Invoice("2026-02-02", "Alfa", "11"))));

        var result = await Run([zip], OutputLocation.NextToOriginals);

        Assert.Equal(2, result.SucceededCount);
        var folder = Path.Combine(download, "fatture - documenti");
        Assert.All(result.Items, i => Assert.Equal(folder, Path.GetDirectoryName(i.OutputPath)));
        Assert.Equal(2, Directory.GetFiles(folder, "*.pdf").Length);
    }

    [Fact]
    public async Task NextToOriginals_PlainPdf_IsNotCopiedBesideItself()
    {
        var folder = NewFolder("Contratti");
        var pdf = Path.Combine(folder, "contratto.pdf");
        File.WriteAllBytes(pdf, MinimalPdf);

        var result = await Run([pdf], OutputLocation.NextToOriginals);

        // Un PDF normale è già un PDF al suo posto: niente "contratto (2).pdf".
        Assert.Empty(result.Items);
        Assert.Equal(1, result.ExcludedInDestinationCount);
        Assert.Single(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task NextToOriginals_HistoryIsPerFolder()
    {
        var first = NewFolder("A");
        var second = NewFolder("B");
        var invoice = Invoice("2026-03-01", "Alfa", "7");
        var a = WriteSigned(first, "fattura.xml.p7m", invoice);
        var b = WriteSigned(second, "altra.xml.p7m", Invoice("2026-03-02", "Beta", "8"));
        var history = new FolderHistory();

        var run1 = await Run([a, b], OutputLocation.NextToOriginals, history: history);
        var run2 = await Run([a, b], OutputLocation.NextToOriginals, history: history);

        Assert.Equal(2, run1.SucceededCount);
        Assert.Equal(2, run2.AlreadyConvertedCount);
        Assert.All(run2.Items, i => Assert.Equal(BatchItemStatus.AlreadyConverted, i.Status));
        Assert.Equal(
            new[] { first, second }.Select(f => f.ToUpperInvariant()).OrderBy(f => f),
            history.Folders.OrderBy(f => f));

        // La stessa fattura copiata in un'altra cartella lì non è ancora fatta:
        // con "accanto" ogni cartella ha il suo PDF.
        var third = NewFolder("C");
        var copy = Path.Combine(third, "fattura.xml.p7m");
        File.Copy(a, copy);
        var run3 = await Run([copy], OutputLocation.NextToOriginals, history: history);
        var converted = Assert.Single(run3.Items);
        Assert.Equal(BatchItemStatus.Converted, converted.Status);
        Assert.Equal(third, Path.GetDirectoryName(converted.OutputPath));
    }

    [Fact]
    public async Task ReadOnlyDestination_FailsThatFileOnly()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // la cartella di sola lettura si simula con i permessi di Windows
        }

        var writable = NewFolder("scrivibile");
        var locked = NewFolder("sola-lettura");
        var ok = WriteSigned(writable, "a.xml.p7m", Invoice("2026-04-01", "Alfa", "1"));
        var blocked = WriteSigned(locked, "b.xml.p7m", Invoice("2026-04-02", "Beta", "2"));
        var also = WriteSigned(writable, "c.xml.p7m", Invoice("2026-04-03", "Gamma", "3"));

        BatchConversionResult result;
        using (DenyWrite(locked))
        {
            result = await Run([ok, blocked, also], OutputLocation.NextToOriginals, alsoSaveOriginal: true);
        }

        var failed = result.Items.Single(i => i.SourcePath == blocked);
        Assert.Equal(BatchItemStatus.Failed, failed.Status);
        Assert.Equal("Non si può scrivere in questa cartella.", failed.ErrorMessage);
        Assert.Equal(BatchItemStatus.Converted, result.Items.Single(i => i.SourcePath == ok).Status);
        Assert.Equal(BatchItemStatus.Converted, result.Items.Single(i => i.SourcePath == also).Status);

        // Niente file a metà: nessun .tmp e, nella cartella bloccata, solo l'originale.
        Assert.Empty(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories));
        Assert.Equal([blocked], Directory.GetFiles(locked));
    }

    // ------------------------------------------------------------------
    // Anche il documento originale
    // ------------------------------------------------------------------

    [Fact]
    public async Task AlsoSaveOriginal_Invoice_WritesPdfAndXml()
    {
        var source = NewFolder("in");
        var xml = Invoice("2026-01-15", "Acme S.r.l.", "2026/001");
        var p7m = WriteSigned(source, "IT01234567890_00001.xml.p7m", xml);

        var result = await Run([p7m], alsoSaveOriginal: true);

        var item = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.EndsWith(".pdf", item.OutputPath);
        Assert.NotNull(item.OriginalOutputPath);
        Assert.EndsWith(".xml", item.OriginalOutputPath);
        Assert.Equal(Path.GetFileNameWithoutExtension(item.OutputPath), Path.GetFileNameWithoutExtension(item.OriginalOutputPath));
        Assert.Equal(Path.GetDirectoryName(item.OutputPath), Path.GetDirectoryName(item.OriginalOutputPath));
        Assert.Equal(Encoding.UTF8.GetBytes(xml), File.ReadAllBytes(item.OriginalOutputPath!));
    }

    [Fact]
    public async Task AlsoSaveOriginal_OffByDefault_WritesOnlyPdf()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "fattura.xml.p7m", Invoice("2026-01-15", "Acme", "1"));
        var destination = Path.Combine(_root, "out");

        var result = await new BatchConverter().ConvertAsync([p7m], new BatchConversionOptions { DestinationFolder = destination });

        var item = Assert.Single(result.Items);
        Assert.Null(item.OriginalOutputPath);
        Assert.Single(Directory.GetFiles(destination));
    }

    [Fact]
    public async Task AlsoSaveOriginal_SignedPdf_NoSecondCopy()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "contratto.pdf.p7m", MinimalPdf);
        var destination = Path.Combine(_root, "out");

        var result = await Run([p7m], destination: destination, alsoSaveOriginal: true);

        // Il PDF scritto È il documento originale: una seconda copia non serve.
        var item = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.Null(item.OriginalOutputPath);
        Assert.Single(Directory.GetFiles(destination));
    }

    [Fact]
    public async Task AlsoSaveOriginal_PlainXml_NothingExtra()
    {
        var source = NewFolder("in");
        var path = Path.Combine(source, "fattura.xml");
        File.WriteAllText(path, Invoice("2026-01-15", "Acme", "1"), Encoding.UTF8);
        var destination = Path.Combine(_root, "out");

        var result = await Run([path], destination: destination, alsoSaveOriginal: true);

        // Non è un file firmato: l'XML c'è già, è il file di partenza.
        Assert.Null(Assert.Single(result.Items).OriginalOutputPath);
        Assert.Single(Directory.GetFiles(destination));
    }

    [Fact]
    public async Task AlsoSaveOriginal_DifferentFileWithSameName_IsNotOverwritten()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "fattura.xml.p7m", Invoice("2026-01-15", "Acme", "1"));
        var destination = NewFolder("out");

        var probe = await Run([p7m], destination: NewFolder("probe"), alsoSaveOriginal: true);
        var xmlName = Path.GetFileName(Assert.Single(probe.Items).OriginalOutputPath)!;
        var other = Path.Combine(destination, xmlName);
        File.WriteAllText(other, "un altro file dell'utente");

        var result = await Run([p7m], destination: destination, alsoSaveOriginal: true,
            onExists: FileConflictPolicy.Overwrite);

        var item = Assert.Single(result.Items);
        Assert.Equal("un altro file dell'utente", File.ReadAllText(other));
        Assert.NotEqual(other, item.OriginalOutputPath);
        Assert.True(File.Exists(item.OriginalOutputPath));
    }

    [Fact]
    public async Task AlsoSaveOriginal_SameOriginalAlreadyThere_IsReused()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "fattura.xml.p7m", Invoice("2026-01-15", "Acme", "1"));
        var destination = Path.Combine(_root, "out");

        var first = await Run([p7m], destination: destination, alsoSaveOriginal: true);
        var second = await Run([p7m], destination: destination, alsoSaveOriginal: true,
            onExists: FileConflictPolicy.Overwrite);

        // Lo stesso XML di prima non diventa "fattura (2).xml".
        Assert.Equal(Single(first).OriginalOutputPath, Single(second).OriginalOutputPath);
        Assert.Equal(2, Directory.GetFiles(destination).Length);
    }

    // ------------------------------------------------------------------
    // Documenti che non diventano PDF: salvati com'è
    // ------------------------------------------------------------------

    [Fact]
    public async Task SignedWordDocument_IsSavedAsIs_NotSkipped()
    {
        var source = NewFolder("in");
        var content = Encoding.ASCII.GetBytes("documento Word finto, non un PDF");
        var p7m = WriteSigned(source, "contratto.docx.p7m", content);
        var destination = Path.Combine(_root, "out");

        var result = await Run([p7m], destination: destination);

        var item = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.True(item.SavedAsIs);
        Assert.Equal(".docx", Path.GetExtension(item.OutputPath));
        Assert.Equal("Salvato com'è: non è un PDF", item.ErrorMessage);
        Assert.Equal(content, File.ReadAllBytes(item.OutputPath!));
        Assert.True(item.IsSenderContent);
        Assert.False(BatchOutcome.IsProblem(item));
    }

    [Fact]
    public async Task SignedRealDocx_ZipBytes_IsSavedAsIs_NotOpenedAsArchive()
    {
        // Un .docx vero è uno ZIP: non va aperto come archivio di fatture.
        var source = NewFolder("in");
        using var docx = new MemoryStream();
        using (var archive = new ZipArchive(docx, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in new[] { "[Content_Types].xml", "word/document.xml" })
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write("<?xml version=\"1.0\"?><w:document/>"u8);
            }
        }
        var p7m = WriteSigned(source, "contratto.docx.p7m", docx.ToArray());

        var result = await Run([p7m], destination: Path.Combine(_root, "out"));

        var item = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.True(item.SavedAsIs);
        Assert.Equal(".docx", Path.GetExtension(item.OutputPath));
        Assert.Equal(docx.ToArray(), File.ReadAllBytes(item.OutputPath!));
    }

    [Theory]
    [InlineData("tavola.dwg")]
    [InlineData("mappa.kmz")]
    [InlineData("progetto.ifc")]
    public async Task SignedTechnicalDrawing_IsSavedAsIs(string inner)
    {
        var source = NewFolder("in");
        var content = Encoding.ASCII.GetBytes("disegno tecnico finto");
        var p7m = WriteSigned(source, inner + ".p7m", content);

        var item = Single(await Run([p7m], destination: Path.Combine(_root, "out")));

        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.True(item.SavedAsIs);
        Assert.Equal(Path.GetExtension(inner), Path.GetExtension(item.OutputPath));
        Assert.Equal(content, File.ReadAllBytes(item.OutputPath!));
    }

    [Fact]
    public async Task SignedExecutable_IsNotSaved_AndIsAProblem()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "fattura.exe.p7m", "MZ programma"u8.ToArray());
        var destination = Path.Combine(_root, "out");

        var result = await Run([p7m], destination: destination);

        var item = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Skipped, item.Status);
        Assert.Equal(SavedAsIsPolicy.NotAllowedMessage("exe"), item.ErrorMessage);
        Assert.Contains("aprilo da solo con Apri P7M", item.ErrorMessage);
        Assert.True(BatchOutcome.IsProblem(item));
        Assert.False(Directory.Exists(destination) && Directory.GetFiles(destination).Length > 0);
    }

    [Theory]
    [InlineData("pagina.html")]
    [InlineData("pagina.htm")]
    [InlineData("disegno.svg")]
    [InlineData("archivio.mht")]
    [InlineData("componente.xll")]
    [InlineData("scorciatoia.appref-ms")]
    [InlineData("impostazioni.settingcontent-ms")]
    [InlineData("dati.bin")]
    public async Task SignedDocument_OfATypeNotAllowed_IsNotSaved(string inner)
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, inner + ".p7m", "contenuto qualsiasi"u8.ToArray());
        var destination = Path.Combine(_root, "out");

        var item = Single(await Run([p7m], destination: destination));

        Assert.Equal(BatchItemStatus.Skipped, item.Status);
        Assert.Equal(SavedAsIsPolicy.NotAllowedMessage(Path.GetExtension(inner)), item.ErrorMessage);
        Assert.True(BatchOutcome.IsProblem(item));
        Assert.False(Directory.Exists(destination) && Directory.GetFiles(destination).Length > 0);
    }

    [Theory]
    [InlineData("pdf")]
    [InlineData(".docx")]
    [InlineData("XLSX")]
    [InlineData("odt")]
    [InlineData("txt")]
    [InlineData("rtf")]
    [InlineData("csv")]
    [InlineData("jpg")]
    [InlineData("jpeg")]
    [InlineData("png")]
    [InlineData("tiff")]
    [InlineData("heic")]
    [InlineData("eml")]
    [InlineData("msg")]
    [InlineData("zip")]
    [InlineData("p7s")]
    [InlineData("xml")]
    // Disegni, mappe, presentazioni e archivi che arrivano firmati (Comuni, tecnici).
    [InlineData("dwg")]
    [InlineData("DXF")]
    [InlineData("dwf")]
    [InlineData("dgn")]
    [InlineData("odg")]
    [InlineData("ppsx")]
    [InlineData("webp")]
    [InlineData("7z")]
    [InlineData("rar")]
    [InlineData("kml")]
    [InlineData("kmz")]
    [InlineData("shp")]
    [InlineData(".ifc")]
    public void SavedAsIsPolicy_AllowsCommonDocuments(string extension)
        => Assert.True(SavedAsIsPolicy.IsAllowed(extension));

    [Theory]
    [InlineData("exe")]
    [InlineData("html")]
    [InlineData("htm")]
    [InlineData("svg")]
    [InlineData("mht")]
    [InlineData("mhtml")]
    [InlineData("docm")]
    [InlineData("xlsm")]
    [InlineData("xll")]
    [InlineData("xla")]
    [InlineData("ps1xml")]
    [InlineData("msc")]
    [InlineData("website")]
    [InlineData("library-ms")]
    [InlineData("search-ms")]
    [InlineData("lnk")]
    [InlineData("bin")]
    [InlineData("bat")]
    [InlineData("cmd")]
    [InlineData("com")]
    [InlineData("scr")]
    [InlineData("msi")]
    [InlineData("js")]
    [InlineData("vbs")]
    [InlineData("ps1")]
    [InlineData("hta")]
    [InlineData("jar")]
    [InlineData("pptm")]
    [InlineData("ppsm")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData(null)]
    public void SavedAsIsPolicy_RefusesEverythingElse(string? extension)
        => Assert.False(SavedAsIsPolicy.IsAllowed(extension));

    [Theory]
    [InlineData("exe")]
    [InlineData(".exe")]
    [InlineData("EXE")]
    public void SavedAsIsPolicy_Message_NamesTheTypeAndSaysWhatToDo(string extension)
        => Assert.Equal(
            "Questo tipo di file (.exe) non si salva insieme agli altri. Il file firmato è intatto: aprilo da solo con Apri P7M per salvarlo.",
            SavedAsIsPolicy.NotAllowedMessage(extension));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("estensione-lunghissima-strana")]
    [InlineData("a b")]
    [InlineData("x\"y")]
    [InlineData("bin")] // il ripiego per un tipo che non si riconosce
    public void SavedAsIsPolicy_Message_WithoutAReadableType_LeavesItOut(string? extension)
        => Assert.Equal(
            "Questo tipo di file non si salva insieme agli altri. Il file firmato è intatto: aprilo da solo con Apri P7M per salvarlo.",
            SavedAsIsPolicy.NotAllowedMessage(extension));

    [Fact]
    public async Task SignedPdfNamedLikeWord_IsAPdf_NotSavedAsDocx()
    {
        // "contratto.docx.p7m" che dentro è un PDF: diventa il PDF, non un .docx
        // che Word non aprirebbe.
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "contratto.docx.p7m", MinimalPdf);

        var item = Single(await Run([p7m], destination: Path.Combine(_root, "out")));

        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.False(item.SavedAsIs);
        Assert.Equal(".pdf", Path.GetExtension(item.OutputPath));
        Assert.Equal(MinimalPdf, File.ReadAllBytes(item.OutputPath!));
    }

    [Fact]
    public async Task FilesFromSender_AreReportedAsSoonAsEachIsWritten()
    {
        // Il segno "da Internet" si mette subito dopo ogni file, da OnConverted:
        // se la finestra si chiude a metà, i file già scritti lo hanno.
        var source = NewFolder("in");
        var pdf = WriteSigned(source, "contratto.pdf.p7m", MinimalPdf);
        var docx = WriteSigned(source, "lettera.docx.p7m", "documento Word finto"u8.ToArray());
        var invoice = WriteSigned(source, "fattura.xml.p7m", Invoice("2026-01-15", "Acme", "1"));
        var seen = new List<(string Source, IReadOnlyList<string> Files, bool AllExist)>();

        await new BatchConverter().ConvertAsync([pdf, docx, invoice], new BatchConversionOptions
        {
            DestinationFolder = Path.Combine(_root, "out"),
            AlsoSaveOriginal = true,
            OnConverted = item => seen.Add((item.SourcePath, item.FilesFromSender, item.FilesFromSender.All(File.Exists)))
        });

        Assert.Equal(3, seen.Count);
        Assert.All(seen, s => Assert.True(s.AllExist));
        var pdfFiles = seen.Single(s => s.Source == pdf).Files;
        Assert.Equal(".pdf", Path.GetExtension(Assert.Single(pdfFiles)));
        var docxFiles = seen.Single(s => s.Source == docx).Files;
        Assert.Equal(".docx", Path.GetExtension(Assert.Single(docxFiles)));
        // Fattura: il PDF di cortesia lo disegna l'app, l'XML arriva dal mittente.
        var invoiceFiles = seen.Single(s => s.Source == invoice).Files;
        Assert.Equal(".xml", Path.GetExtension(Assert.Single(invoiceFiles)));
    }

    [Fact]
    public void FilesFromSender_EmptyForRowsThatWroteNothing()
    {
        Assert.Empty(BatchItemResult.Failed("a.p7m", "rotto").FilesFromSender);
        Assert.Empty(BatchItemResult.Skipped("a.p7m", "no").FilesFromSender);
        Assert.Empty(BatchItemResult.Converted("a.xml", "a.pdf", null, null).FilesFromSender);
    }

    [Fact]
    public async Task PlainNonInvoiceXml_IsStillSkipped()
    {
        var source = NewFolder("in");
        var path = Path.Combine(source, "dati.xml");
        File.WriteAllText(path, "<?xml version=\"1.0\"?><dati/>");

        var result = await Run([path], destination: Path.Combine(_root, "out"));

        // Non è un documento firmato: niente copia di un file che c'è già.
        Assert.Equal(BatchItemStatus.Skipped, Assert.Single(result.Items).Status);
    }

    // ------------------------------------------------------------------
    // Revisione, giro 1
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NextToOriginals_ZipNextToExtractedFolder_SecondRunWritesNothing(bool zipFirst)
    {
        // Lo ZIP dell'Agenzia accanto alla cartella in cui è stato estratto:
        // la seconda volta nessuna fattura deve diventare un PDF nuovo (e una
        // riga in più nell'elenco per Excel, con i totali raddoppiati).
        var download = NewFolder("Download");
        var a = Invoice("2026-05-01", "Alfa", "1");
        var b = Invoice("2026-05-02", "Alfa", "2");
        var zip = WriteZip(download, "fatture.zip", ("a.xml", Encoding.UTF8.GetBytes(a)), ("b.xml", Encoding.UTF8.GetBytes(b)));
        var extracted = NewFolder(@"Download\fatture");
        var ea = Path.Combine(extracted, "a.xml");
        var eb = Path.Combine(extracted, "b.xml");
        File.WriteAllText(ea, a, Encoding.UTF8);
        File.WriteAllText(eb, b, Encoding.UTF8);
        string[] paths = zipFirst ? [zip, ea, eb] : [ea, eb, zip];
        var history = new FolderHistory();

        var first = await Run(paths, OutputLocation.NextToOriginals, history: history);
        var filesAfterFirst = Directory.GetFiles(download, "*", SearchOption.AllDirectories).Length;
        var second = await Run(paths, OutputLocation.NextToOriginals, history: history);

        Assert.Equal(2, first.SucceededCount);
        Assert.Equal(2, first.Items.Count(i => i.IsDuplicate));
        Assert.Equal(0, second.SucceededCount);
        Assert.Equal(2, second.AlreadyConvertedCount);
        Assert.Equal(2, second.Items.Count(i => i.IsDuplicate));
        Assert.False(BatchCsvPolicy.ShouldWrite(second));
        Assert.Equal(filesAfterFirst, Directory.GetFiles(download, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task SignedDocx_NameWithoutExtension_IsSavedAsDocx()
    {
        var source = NewFolder("in");
        var docx = Ooxml("word/document.xml");
        var p7m = WriteSigned(source, "contratto.p7m", docx);

        var item = Single(await Run([p7m], destination: Path.Combine(_root, "out")));

        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.True(item.SavedAsIs);
        Assert.Equal(".docx", Path.GetExtension(item.OutputPath));
        Assert.Equal(docx, File.ReadAllBytes(item.OutputPath!));
    }

    [Fact]
    public async Task SignedDocx_NameWithCopySuffix_IsSavedAsDocx()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "contratto.docx (1).p7m", Ooxml("word/document.xml"));
        var destination = Path.Combine(_root, "out");

        var item = Single(await Run([p7m], destination: destination));

        Assert.True(item.SavedAsIs);
        Assert.Equal(".docx", Path.GetExtension(item.OutputPath));
        Assert.Single(Directory.GetFiles(destination));
    }

    [Fact]
    public async Task SignedOdt_ExtensionFromMimetype()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "lettera.p7m", Odf("application/vnd.oasis.opendocument.text"));

        var item = Single(await Run([p7m], destination: Path.Combine(_root, "out")));

        Assert.True(item.SavedAsIs);
        Assert.Equal(".odt", Path.GetExtension(item.OutputPath));
    }

    [Fact]
    public async Task SignedAdeLikeZip_WithoutZipName_IsStillExpanded()
    {
        var source = NewFolder("in");
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in new[]
            {
                ("IT01234567890_00001.xml", Invoice("2026-06-01", "Alfa", "1")),
                ("IT01234567890_00001_MT_001.xml", "<?xml version=\"1.0\"?><FileMetadati/>")
            })
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }
        var p7m = WriteSigned(source, "pacchetto.p7m", zip.ToArray());

        var item = Single(await Run([p7m], destination: Path.Combine(_root, "out")));

        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.False(item.SavedAsIs);
        Assert.Equal(".pdf", Path.GetExtension(item.OutputPath));
    }

    [Fact]
    public void OfficeDetector_RecognisesContentNotNames()
    {
        Assert.True(OfficeDocumentDetector.TryGetExtension(Ooxml("word/document.xml"), out var docx));
        Assert.Equal("docx", docx);
        Assert.True(OfficeDocumentDetector.TryGetExtension(Ooxml("xl/workbook.xml"), out var xlsx));
        Assert.Equal("xlsx", xlsx);
        Assert.True(OfficeDocumentDetector.TryGetExtension(Ooxml("ppt/presentation.xml"), out var pptx));
        Assert.Equal("pptx", pptx);
        Assert.True(OfficeDocumentDetector.TryGetExtension(Odf("application/vnd.oasis.opendocument.spreadsheet"), out var ods));
        Assert.Equal("ods", ods);

        // Un archivio di fatture non è un documento da ufficio.
        Assert.False(OfficeDocumentDetector.TryGetExtension(
            ZipBytes(("IT01234567890_00001.xml.p7m", "x"u8.ToArray())), out _));
        Assert.False(OfficeDocumentDetector.TryGetExtension("non è uno zip"u8.ToArray(), out _));
    }

    [Fact]
    public async Task AlsoSaveOriginal_OriginalCannotBeSaved_OneConvertedRowWithNote()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "fattura.xml.p7m", Invoice("2026-01-15", "Acme", "1"));
        var destination = NewFolder("out");
        var probe = await Run([p7m], destination: NewFolder("probe"), alsoSaveOriginal: true);
        var xmlName = Path.GetFileName(Single(probe).OriginalOutputPath)!;

        // Una cartella con il nome dell'XML: il PDF si scrive, l'XML no.
        Directory.CreateDirectory(Path.Combine(destination, xmlName));

        var result = await Run([p7m], destination: destination, alsoSaveOriginal: true);

        var item = Single(result); // una sola riga per documento
        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.True(File.Exists(item.OutputPath));
        Assert.Null(item.OriginalOutputPath);
        Assert.True(item.OriginalNotSaved);
        Assert.StartsWith("PDF pronto, ma il documento originale non si è potuto salvare: ", item.ErrorMessage);
        Assert.True(BatchOutcome.IsProblem(item));
        // Il PDF c'è: l'esito è riuscito, la riga resta da guardare.
        Assert.Equal(BatchOutcomeSeverity.Success, BatchOutcome.For(result).Severity);
        Assert.True(BatchOutcome.For(result).HasRowsToReview);
        Assert.Empty(Directory.GetFiles(destination, "*.tmp"));
    }

    [Fact]
    public async Task PdfThatCannotBeWritten_IsADestinationFailure_WithItsOwnAdvice()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "fattura.xml.p7m", Invoice("2026-01-15", "Acme", "1"));
        var probe = await Run([p7m], destination: NewFolder("probe"));
        var pdfName = Path.GetFileName(Single(probe).OutputPath)!;

        // Una cartella con il nome del PDF e "Sostituisci": il PDF non si scrive.
        var destination = NewFolder("out");
        Directory.CreateDirectory(Path.Combine(destination, pdfName));
        var result = await new BatchConverter().ConvertAsync([p7m], new BatchConversionOptions
        {
            DestinationFolder = destination,
            OnFileExists = FileConflictPolicy.Overwrite
        });

        var item = Single(result);
        Assert.Equal(BatchItemStatus.Failed, item.Status);
        Assert.Equal(BatchFailureKind.Destination, item.FailureKind);
        Assert.Equal("Controlla che la cartella dei PDF si possa usare e che ci sia spazio, poi riprova.",
            BatchOutcome.For(result).ProblemAdvice);
    }

    [Fact]
    public void WriteFailure_DiskFull_IsSaidPlainly()
    {
        Assert.Equal("Non si può scrivere in questa cartella: il disco o la chiavetta sono pieni.",
            BatchConverter.WriteFailureMessage(new IOException("pieno", unchecked((int)0x80070070)), "x.pdf"));
        Assert.Equal("Non si può scrivere in questa cartella: il disco o la chiavetta sono pieni.",
            BatchConverter.WriteFailureMessage(new IOException("pieno", unchecked((int)0x80070027)), "x.pdf"));
        Assert.Equal("Non si può scrivere in questa cartella.",
            BatchConverter.WriteFailureMessage(new UnauthorizedAccessException(), "x.pdf"));
        Assert.Equal("Non si può scrivere in questa cartella.",
            BatchConverter.WriteFailureMessage(new IOException("protetta", unchecked((int)0x80070013)), "x.pdf"));
    }

    [Fact]
    public async Task NextToOriginals_ArchiveFolderCannotBeCreated_OthersContinue()
    {
        var download = NewFolder("Download");
        var zip = WriteZip(download, "fatture.zip", ("a.xml", Encoding.UTF8.GetBytes(Invoice("2026-07-01", "Alfa", "1"))));
        File.WriteAllText(Path.Combine(download, "fatture - documenti"), "un file, non una cartella");
        var other = WriteSigned(download, "altra.xml.p7m", Invoice("2026-07-02", "Beta", "2"));

        var result = await Run([zip, other], OutputLocation.NextToOriginals);

        var failed = result.Items.Single(i => i.SourcePath == zip);
        Assert.Equal(BatchItemStatus.Failed, failed.Status);
        Assert.Contains("fatture - documenti", failed.ErrorMessage);
        Assert.Equal(BatchItemStatus.Converted, result.Items.Single(i => i.SourcePath == other).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NextToOriginals_Overwrite_NeverReplacesUsersOwnPdf(bool withHistory)
    {
        var folder = NewFolder("Contratti");
        var p7m = WriteSigned(folder, "contratto.pdf.p7m", MinimalPdf);
        var users = Path.Combine(folder, "contratto.pdf");
        File.WriteAllText(users, "%PDF-1.4 il PDF dell'utente");

        var result = await new BatchConverter().ConvertAsync([p7m], new BatchConversionOptions
        {
            DestinationFolder = Path.Combine(_root, "out"),
            Location = OutputLocation.NextToOriginals,
            NamingScheme = BatchNamingScheme.OriginalName,
            OnFileExists = FileConflictPolicy.Overwrite,
            // Come la pagina: la storia non conosce il PDF dell'utente.
            WasWrittenFor = withHistory ? (_, _, _) => false : null
        });

        var item = Single(result);
        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.Equal("contratto (2).pdf", Path.GetFileName(item.OutputPath));
        Assert.Equal("%PDF-1.4 il PDF dell'utente", File.ReadAllText(users));
    }

    // ------------------------------------------------------------------
    // Revisione, giro 2
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NextToOriginals_DayTwoParentFolder_NoNewPdfsWhateverTheOrder(bool zipFirst)
    {
        // Giorno 1: solo la cartella estratta. Giorno 2: tasto destro su
        // Download, con lo ZIP e la cartella. "fatture.zip" viene prima di
        // "fatture\": senza il controllo preliminare le copie dello ZIP
        // diventavano PDF nuovi e righe nuove nell'elenco per Excel.
        var download = NewFolder("Download");
        var a = Invoice("2026-05-01", "Alfa", "1");
        var b = Invoice("2026-05-02", "Alfa", "2");
        var zip = WriteZip(download, "fatture.zip", ("a.xml", Encoding.UTF8.GetBytes(a)), ("b.xml", Encoding.UTF8.GetBytes(b)));
        var extracted = NewFolder(@"Download\fatture");
        var ea = Path.Combine(extracted, "a.xml");
        var eb = Path.Combine(extracted, "b.xml");
        File.WriteAllText(ea, a, Encoding.UTF8);
        File.WriteAllText(eb, b, Encoding.UTF8);
        var history = new FolderHistory();

        var dayOne = await Run([ea, eb], OutputLocation.NextToOriginals, history: history);
        var filesAfterDayOne = Directory.GetFiles(download, "*", SearchOption.AllDirectories).Length;
        string[] dayTwoPaths = zipFirst ? [zip, ea, eb] : [ea, eb, zip];
        var dayTwo = await Run(dayTwoPaths, OutputLocation.NextToOriginals, history: history);

        Assert.Equal(2, dayOne.SucceededCount);
        Assert.Equal(0, dayTwo.SucceededCount);
        Assert.Equal(2, dayTwo.AlreadyConvertedCount);
        Assert.Equal(2, dayTwo.Items.Count(i => i.IsDuplicate));
        Assert.False(BatchCsvPolicy.ShouldWrite(dayTwo));
        Assert.Equal(filesAfterDayOne, Directory.GetFiles(download, "*", SearchOption.AllDirectories).Length);
        Assert.False(Directory.Exists(Path.Combine(download, "fatture - documenti")));
    }

    [Fact]
    public async Task MixedLot_OneInvoiceNewNowOneConvertedBefore_IsDuplicate()
    {
        // Con "accanto": un lotto (in un'altra cartella) con due fatture, una
        // convertita ora da un altro file, l'altra già fatta in una volta
        // precedente. Convertirlo le raddoppierebbe tutte e due.
        var source = NewFolder("Fatture");
        var lots = NewFolder("Lotti");
        var a = Path.Combine(source, "a.xml");
        var b = Path.Combine(source, "b.xml");
        var lot = Path.Combine(lots, "lotto.xml");
        File.WriteAllText(a, Invoice("2026-08-01", "Alfa", "1"), Encoding.UTF8);
        File.WriteAllText(b, Invoice("2026-08-02", "Alfa", "2"), Encoding.UTF8);
        File.WriteAllText(lot, Lot(("2026-08-01", "1"), ("2026-08-02", "2")), Encoding.UTF8);
        var history = new FolderHistory();

        await Run([b], OutputLocation.NextToOriginals, history: history);
        var result = await Run([a, b, lot], OutputLocation.NextToOriginals, history: history);

        Assert.Equal(BatchItemStatus.Converted, result.Items.Single(i => i.SourcePath == a).Status);
        Assert.Equal(BatchItemStatus.AlreadyConverted, result.Items.Single(i => i.SourcePath == b).Status);
        var lotItem = result.Items.Single(i => i.SourcePath == lot);
        Assert.True(lotItem.IsDuplicate);
        Assert.Equal(1, result.SucceededCount);
    }

    [Fact]
    public void OfficeDetector_ZipWithThousandsOfEntries_IsNotOffice()
    {
        // Oltre ~2000 voci non è un documento da ufficio: si esce subito,
        // senza leggere tutto l'elenco (come il budget degli ZIP).
        var entries = new List<(string, byte[])>
        {
            ("[Content_Types].xml", "<Types/>"u8.ToArray()),
            ("word/document.xml", "<documento/>"u8.ToArray())
        };
        for (var i = 0; i < 3000; i++)
        {
            entries.Add(($"parti/{i}.xml", "x"u8.ToArray()));
        }

        Assert.False(OfficeDocumentDetector.TryGetExtension(ZipBytes([.. entries]), out _));
    }

    // ------------------------------------------------------------------
    // Revisione, giro 3: avanzamento del controllo preliminare
    // ------------------------------------------------------------------

    [Fact]
    public async Task NextToOriginals_Progress_ChecksFirstThenConverts()
    {
        var folder = NewFolder("Fatture");
        var a = WriteSigned(folder, "a.xml.p7m", Invoice("2026-09-01", "Alfa", "1"));
        var b = WriteSigned(folder, "b.xml.p7m", Invoice("2026-09-02", "Alfa", "2"));
        var progress = new ProgressCollector();

        var result = await new BatchConverter().ConvertAsync([a, b], new BatchConversionOptions
        {
            DestinationFolder = Path.Combine(_root, "out"),
            Location = OutputLocation.NextToOriginals,
            IsAlreadyConverted = (_, _) => false
        }, progress);

        Assert.Equal(2, result.SucceededCount);
        var expected = new[]
        {
            (BatchPhase.Checking, 1, 2), (BatchPhase.Checking, 2, 2),
            (BatchPhase.Converting, 1, 2), (BatchPhase.Converting, 2, 2)
        };
        Assert.Equal(expected, progress.Updates.Select(p => (p.Phase, p.Processed, p.Total)));
    }

    [Fact]
    public async Task Progress_WithoutCheck_IsOnlyConverting()
    {
        // "In una cartella": nessun controllo preliminare, come sempre.
        var folder = NewFolder("Fatture");
        var a = WriteSigned(folder, "a.xml.p7m", Invoice("2026-09-01", "Alfa", "1"));
        var progress = new ProgressCollector();

        await new BatchConverter().ConvertAsync([a], new BatchConversionOptions
        {
            DestinationFolder = Path.Combine(_root, "out"),
            IsAlreadyConverted = (_, _) => false
        }, progress);

        Assert.All(progress.Updates, p => Assert.Equal(BatchPhase.Converting, p.Phase));
    }

    [Fact]
    public async Task NextToOriginals_CancelDuringCheck_IsCanceled_NothingWritten()
    {
        var folder = NewFolder("Fatture");
        var a = WriteSigned(folder, "a.xml.p7m", Invoice("2026-09-01", "Alfa", "1"));
        var b = WriteSigned(folder, "b.xml.p7m", Invoice("2026-09-02", "Alfa", "2"));
        using var cts = new CancellationTokenSource();
        var progress = new ProgressCollector(p =>
        {
            if (p.Phase == BatchPhase.Checking)
            {
                cts.Cancel(); // "Interrompi" durante il controllo preliminare
            }
        });

        var result = await new BatchConverter().ConvertAsync([a, b], new BatchConversionOptions
        {
            DestinationFolder = Path.Combine(_root, "out"),
            Location = OutputLocation.NextToOriginals,
            IsAlreadyConverted = (_, _) => false
        }, progress, cts.Token);

        Assert.True(result.Canceled);
        Assert.Empty(result.Items);
        Assert.Single(progress.Updates); // il controllo si è fermato dopo il primo file
        Assert.Equal(new[] { a, b }.Order(), Directory.GetFiles(folder).Order());
        Assert.StartsWith("Conversione interrotta", BatchOutcome.For(result).Title);
    }

    /// <summary>Raccoglitore sincrono di avanzamenti, con un'azione facoltativa a ogni avanzamento.</summary>
    private sealed class ProgressCollector(Action<BatchProgress>? onReport = null) : IProgress<BatchProgress>
    {
        public List<BatchProgress> Updates { get; } = new();

        public void Report(BatchProgress value)
        {
            Updates.Add(value);
            onReport?.Invoke(value);
        }
    }

    // ------------------------------------------------------------------
    // Firme nel risultato ed esito
    // ------------------------------------------------------------------

    [Fact]
    public async Task SignaturesAreCopiedToResult()
    {
        var source = NewFolder("in");
        var p7m = WriteSigned(source, "fattura.xml.p7m", Invoice("2026-01-15", "Acme", "1"));

        var result = await Run([p7m], destination: Path.Combine(_root, "out"));

        var item = Assert.Single(result.Items);
        var signature = Assert.Single(item.Signatures);
        Assert.Equal(SignatureIntegrity.Intact, signature.Integrity);
    }

    [Fact]
    public async Task BrokenSignature_IsConverted_ButToCheck()
    {
        var source = NewFolder("in");
        var signer = TestPki.CreateCert(cn: "ROSSI MARIO");
        var path = Path.Combine(source, "contratto.pdf.p7m");
        File.WriteAllBytes(path, TestPki.Tamper(TestPki.CreateSignedCms(MinimalPdf, [signer], null)));

        var result = await Run([path], destination: Path.Combine(_root, "out"));

        var item = Assert.Single(result.Items);
        Assert.Equal(BatchItemStatus.Converted, item.Status);
        Assert.True(BatchOutcome.IsProblem(item));

        var outcome = BatchOutcome.For(result);
        Assert.Equal(BatchOutcomeSeverity.Warning, outcome.Severity);
        Assert.Contains("1 firma da controllare: non corrisponde al documento", outcome.CountParts);
        Assert.Equal(1, outcome.BrokenSignatureCount);
        Assert.Contains("non corrisponde", BatchOutcome.ProblemMessage(item));
    }

    [Fact]
    public void Outcome_BrokenSignatures_PluralLine()
    {
        var broken = new SignatureInfo(1, "ROSSI MARIO", null, null, null, null, null, SignatureIntegrity.Broken, null, null);
        var result = new BatchConversionResult
        {
            Items =
            [
                new BatchItemResult { SourcePath = "a.p7m", OutputPath = "a.pdf", Status = BatchItemStatus.Converted, Signatures = [broken] },
                new BatchItemResult { SourcePath = "b.p7m", OutputPath = "b.pdf", Status = BatchItemStatus.Converted, Signatures = [broken] }
            ]
        };

        var outcome = BatchOutcome.For(result);

        Assert.Contains("2 firme da controllare: non corrispondono al documento", outcome.CountParts);
        Assert.Equal(BatchOutcomeSeverity.Warning, outcome.Severity);
    }

    [Fact]
    public void Outcome_SavedAsIs_IsOnlyCounted()
    {
        var result = new BatchConversionResult
        {
            Items =
            [
                new BatchItemResult { SourcePath = "a.xml.p7m", OutputPath = "a.pdf", Status = BatchItemStatus.Converted },
                new BatchItemResult { SourcePath = "b.docx.p7m", OutputPath = "b.docx", Status = BatchItemStatus.Converted, SavedAsIs = true, ErrorMessage = "Salvato com'è: non è un PDF" },
                new BatchItemResult { SourcePath = "c.txt.p7m", OutputPath = "c.txt", Status = BatchItemStatus.Converted, SavedAsIs = true, ErrorMessage = "Salvato com'è: non è un PDF" }
            ]
        };

        var outcome = BatchOutcome.For(result);

        Assert.Equal(BatchOutcomeSeverity.Success, outcome.Severity);
        Assert.Contains("1 convertito", outcome.CountParts);
        Assert.Contains("2 salvati com'è (non sono PDF)", outcome.CountParts);
        Assert.Equal("Finito: 3 documenti pronti", outcome.Title);
        Assert.DoesNotContain(result.Items, BatchOutcome.IsProblem);
    }

    // ------------------------------------------------------------------
    // Helper
    // ------------------------------------------------------------------

    [Fact]
    public async Task SignerAndDatePreset_NamesPdf_SavedAsIsDocument_AndExtractedOriginalConsistently()
    {
        var source = NewFolder("in");
        var pdf = WriteSigned(source, "contratto.pdf.p7m", MinimalPdf);
        var docx = WriteSigned(source, "lettera.docx.p7m", Encoding.ASCII.GetBytes("documento Word finto"));
        var invoice = WriteSigned(source, "IT01234567890_00001.xml.p7m", Invoice("2026-01-15", "Acme S.r.l.", "2026/001"));

        var result = await new BatchConverter().ConvertAsync([pdf, docx, invoice], new BatchConversionOptions
        {
            DestinationFolder = Path.Combine(_root, "out"),
            NamingScheme = BatchNamingScheme.Custom,
            NamingPattern = "{nome} - {firmatario} - {data-firma}",
            AlsoSaveOriginal = true
        });

        var pdfItem = result.Items.Single(i => i.SourcePath == pdf);
        var docxItem = result.Items.Single(i => i.SourcePath == docx);
        var invoiceItem = result.Items.Single(i => i.SourcePath == invoice);
        Assert.Equal("contratto - Rossi Mario - 2026-01-15.pdf", Path.GetFileName(pdfItem.OutputPath));
        Assert.Equal("lettera - Rossi Mario - 2026-01-15.docx", Path.GetFileName(docxItem.OutputPath));
        Assert.True(docxItem.SavedAsIs);
        Assert.Null(docxItem.OriginalOutputPath);
        Assert.EndsWith(".pdf", invoiceItem.OutputPath);
        Assert.Equal("IT01234567890_00001 - Rossi Mario - 2026-01-15.pdf", Path.GetFileName(invoiceItem.OutputPath));
        Assert.Equal("IT01234567890_00001 - Rossi Mario - 2026-01-15.xml", Path.GetFileName(invoiceItem.OriginalOutputPath));
    }

    private static readonly byte[] MinimalPdf = Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF");

    private static readonly Lazy<(Org.BouncyCastle.X509.X509Certificate, Org.BouncyCastle.Crypto.AsymmetricKeyParameter)> Signer =
        new(() => TestPki.CreateCert(cn: "ROSSI MARIO", given: "MARIO", surname: "ROSSI"));

    private string NewFolder(string name)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private static string WriteSigned(string folder, string fileName, string xml)
        => WriteSigned(folder, fileName, Encoding.UTF8.GetBytes(xml));

    private static string WriteSigned(string folder, string fileName, byte[] content)
    {
        var path = Path.Combine(folder, fileName);
        File.WriteAllBytes(path, TestPki.CreateSignedCms(content, [Signer.Value], new DateTime(2026, 1, 15, 9, 0, 0, DateTimeKind.Utc)));
        return path;
    }

    private static string WriteZip(string folder, string fileName, params (string Name, byte[] Content)[] entries)
    {
        var path = Path.Combine(folder, fileName);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (name, content) in entries)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(content);
            }
        }
        return path;
    }

    private static BatchItemResult Single(BatchConversionResult result) => Assert.Single(result.Items);

    private static byte[] ZipBytes(params (string Name, byte[] Content)[] entries)
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(content);
            }
        }
        return zip.ToArray();
    }

    /// <summary>
    /// Documento Office Open XML minimo: "[Content_Types].xml" non per primo,
    /// così il riconoscimento non può contare sull'ordine delle voci.
    /// </summary>
    private static byte[] Ooxml(string mainPart) => ZipBytes(
        ("_rels/.rels", "<Relationships/>"u8.ToArray()),
        ("[Content_Types].xml", "<Types/>"u8.ToArray()),
        (mainPart, "<?xml version=\"1.0\"?><documento/>"u8.ToArray()));

    /// <summary>Documento OpenDocument minimo: prima voce "mimetype", poi il contenuto.</summary>
    private static byte[] Odf(string mimetype) => ZipBytes(
        ("mimetype", Encoding.ASCII.GetBytes(mimetype)),
        ("content.xml", "<office:document-content/>"u8.ToArray()));

    private Task<BatchConversionResult> Run(
        IEnumerable<string> paths,
        OutputLocation location = OutputLocation.Folder,
        string? destination = null,
        bool alsoSaveOriginal = false,
        FileConflictPolicy onExists = FileConflictPolicy.RenameUnique,
        FolderHistory? history = null)
        => new BatchConverter().ConvertAsync(paths, new BatchConversionOptions
        {
            DestinationFolder = destination ?? Path.Combine(_root, "Apri P7M - PDF"),
            Location = location,
            AlsoSaveOriginal = alsoSaveOriginal,
            OnFileExists = onExists,
            IsAlreadyConverted = history is null ? null : history.IsConverted,
            OnConverted = history is null ? null : history.Remember
        });

    /// <summary>
    /// Storia delle conversioni come la tiene l'app (BatchHistory): le chiavi
    /// valgono per la cartella in cui è stato scritto il PDF.
    /// </summary>
    private sealed class FolderHistory
    {
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

        public HashSet<string> Folders { get; } = new(StringComparer.Ordinal);

        public void Remember(BatchItemResult item)
        {
            var folder = Path.GetDirectoryName(item.OutputPath!)!.ToUpperInvariant();
            Folders.Add(folder);
            _keys.Add(folder + "|" + item.DocumentKey);
            foreach (var key in item.InvoiceKeys)
            {
                _keys.Add(folder + "|" + key);
            }
        }

        public bool IsConverted(string folder, string key) => _keys.Contains(folder.ToUpperInvariant() + "|" + key);
    }

    /// <summary>
    /// Toglie all'utente corrente il permesso di creare file nella cartella
    /// (come una cartella di sola lettura o di rete senza permessi); lo
    /// restituisce alla fine, così la pulizia funziona.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static IDisposable DenyWrite(string folder)
    {
        var info = new DirectoryInfo(folder);
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories,
            InheritanceFlags.None,
            PropagationFlags.None,
            AccessControlType.Deny);

        var security = info.GetAccessControl();
        security.AddAccessRule(rule);
        info.SetAccessControl(security);

        return new Restore(() =>
        {
            var current = info.GetAccessControl();
            current.RemoveAccessRuleSpecific(rule);
            info.SetAccessControl(current);
        });
    }

    private sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    /// <summary>Lotto: più fatture dello stesso fornitore in un solo file (un corpo ciascuna).</summary>
    private static string Lot(params (string Date, string Number)[] invoices)
    {
        const string open = "<FatturaElettronicaBody>";
        const string close = "</FatturaElettronicaBody>";
        var others = invoices.Skip(1).Select(i =>
        {
            var xml = Invoice(i.Date, "Alfa", i.Number);
            return xml[xml.IndexOf(open, StringComparison.Ordinal)..(xml.IndexOf(close, StringComparison.Ordinal) + close.Length)];
        });

        return Invoice(invoices[0].Date, "Alfa", invoices[0].Number)
            .Replace("</p:FatturaElettronica>", string.Concat(others) + "</p:FatturaElettronica>");
    }

    private static string Invoice(string date, string supplier, string number) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <p:FatturaElettronica versione="FPR12" xmlns:p="http://ivaservizi.agenziaentrate.gov.it/docs/xsd/fatture/v1.2">
          <FatturaElettronicaHeader>
            <CedentePrestatore>
              <DatiAnagrafici>
                <IdFiscaleIVA><IdPaese>IT</IdPaese><IdCodice>01234567890</IdCodice></IdFiscaleIVA>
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
                <ImportoTotaleDocumento>122.00</ImportoTotaleDocumento>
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
