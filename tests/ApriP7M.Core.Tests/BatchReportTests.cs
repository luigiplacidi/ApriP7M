using System.IO.Compression;
using System.Text;
using ApriP7M.Core.Batch;
using ApriP7M.Core.Pdf;
using ApriP7M.Core.Signatures;
using Xunit;

namespace ApriP7M.Core.Tests;

[Collection(nameof(PdfSerialCollection))]
public class BatchReportTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 9, 5, 0, DateTimeKind.Local);

    private static SignatureInfo Sig(string? name, DateTime? time, SignatureIntegrity integrity, int level = 1)
        => new(level, name, null, null, null, null, time, integrity, true, true);

    private static BatchConversionResult Result(params BatchItemResult[] items) => new() { Items = items };

    private static readonly DateTime SignedUtc = new(2026, 3, 5, 10, 0, 0, DateTimeKind.Utc);

    // ---- Costruzione del rapporto -------------------------------------------------

    [Fact]
    public void From_MapsConvertedRow_WithOnlyFileNames()
    {
        var result = Result(BatchItemResult.Converted(
            @"C:\Clienti\Rossi\fattura.xml.p7m", @"C:\Out\fattura.pdf", null, null,
            signatures: [Sig("ROSSI MARIO", SignedUtc, SignatureIntegrity.Intact)]));

        var report = BatchReportBuilder.From(result, @"C:\Clienti\Rossi", Now);

        var row = Assert.Single(report.Rows);
        Assert.Equal("Convertito", row.Outcome);
        Assert.Equal("fattura.xml.p7m", row.SourceFile);
        Assert.Equal("fattura.pdf", row.CreatedFile);
        Assert.Equal("Rossi Mario", row.SignedBy);
        Assert.Equal("05/03/2026", row.SigningDate);
        Assert.Equal("Sì", row.SignatureMatches);
        Assert.Equal("Rossi", report.SourceLabel);
        Assert.Equal(Now, report.CreatedLocal);
        Assert.DoesNotContain(@"C:\", string.Concat(row.SourceFile, row.CreatedFile));
    }

    [Fact]
    public void From_JoinsSignersAndUsesOutermostDate()
    {
        var inner = Sig("BIANCHI LUCA", new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc), SignatureIntegrity.Intact, level: 2);
        var outer = Sig("Verdi Anna", SignedUtc, SignatureIntegrity.Intact, level: 1);
        var result = Result(BatchItemResult.Converted("a.p7m", "a.pdf", null, null, signatures: [inner, outer]));

        var row = BatchReportBuilder.From(result, "x", Now).Rows[0];

        Assert.Equal("Bianchi Luca, Verdi Anna", row.SignedBy);
        Assert.Equal("05/03/2026", row.SigningDate);
    }

    [Fact]
    public void From_SignatureMatches_YesNoNotVerifiableAndEmpty()
    {
        var items = new[]
        {
            BatchItemResult.Converted("1.p7m", "1.pdf", null, null,
                signatures: [Sig("A", null, SignatureIntegrity.Intact), Sig("B", null, SignatureIntegrity.Broken)]),
            BatchItemResult.Converted("2.p7m", "2.pdf", null, null,
                signatures: [Sig("A", null, SignatureIntegrity.Intact), Sig("B", null, SignatureIntegrity.NotCheckable)]),
            BatchItemResult.Converted("3.p7m", "3.pdf", null, null,
                signatures: [Sig("A", null, SignatureIntegrity.NotCheckable)]),
            BatchItemResult.Converted("4.pdf", "4.pdf", null, null)
        };

        var rows = BatchReportBuilder.From(Result(items), "x", Now).Rows;

        Assert.Equal("No", rows[0].SignatureMatches);
        Assert.Equal("Non verificabile", rows[1].SignatureMatches);
        Assert.Equal("Non verificabile", rows[2].SignatureMatches);
        Assert.Equal("", rows[3].SignatureMatches);
        Assert.Equal("", rows[3].SignedBy);
        Assert.Equal("", rows[3].SigningDate);
    }

    [Fact]
    public void From_SignatureMatches_IntactButNotQualified_SaysTheCertificateIsNotQualified()
    {
        // Una firma intatta con un certificato fatto in casa non è "Sì" e basta:
        // chi legge il rapporto lo prenderebbe per una verifica.
        static SignatureInfo Q(bool? qualified, SignatureIntegrity integrity = SignatureIntegrity.Intact)
            => new(1, "A", null, null, null, null, null, integrity, qualified, true);

        var items = new[]
        {
            BatchItemResult.Converted("1.p7m", "1.pdf", null, null, signatures: [Q(false)]),
            BatchItemResult.Converted("2.p7m", "2.pdf", null, null, signatures: [Q(null)]),
            BatchItemResult.Converted("3.p7m", "3.pdf", null, null, signatures: [Q(true), Q(false)]),
            BatchItemResult.Converted("4.p7m", "4.pdf", null, null, signatures: [Q(true), Q(true)]),
            BatchItemResult.Converted("5.p7m", "5.pdf", null, null, signatures: [Q(false, SignatureIntegrity.Broken)]),
            BatchItemResult.Converted("6.p7m", "6.pdf", null, null, signatures: [Q(false, SignatureIntegrity.NotCheckable)])
        };

        var rows = BatchReportBuilder.From(Result(items), "x", Now).Rows;

        Assert.Equal("Sì (certificato non qualificato)", rows[0].SignatureMatches);
        Assert.Equal("Sì (certificato non qualificato)", rows[1].SignatureMatches);
        Assert.Equal("Sì (certificato non qualificato)", rows[2].SignatureMatches);
        Assert.Equal("Sì", rows[3].SignatureMatches);
        Assert.Equal("No", rows[4].SignatureMatches);
        Assert.Equal("Non verificabile", rows[5].SignatureMatches);
    }

    [Fact]
    public void From_FailedSkippedAlreadyAndDuplicateRows()
    {
        var result = Result(
            BatchItemResult.Failed("rotto.p7m", "Il file è rovinato."),
            BatchItemResult.Skipped("x.txt", "Formato non gestito."),
            BatchItemResult.AlreadyConverted("old.p7m", "key"),
            BatchItemResult.Duplicate("dup.xml", "Stessa fattura di un altro file.", null, null, "k", []));

        var rows = BatchReportBuilder.From(result, "x", Now).Rows;

        Assert.Equal("Non convertito", rows[0].Outcome);
        Assert.Equal("Il file è rovinato.", rows[0].Note);
        Assert.Null(rows[0].CreatedFile);
        Assert.Equal("Saltato", rows[1].Outcome);
        Assert.Equal("Già convertito", rows[2].Outcome);
        Assert.Equal("Doppione", rows[3].Outcome);
        Assert.Equal("Stessa fattura di un altro file.", rows[3].Note);
    }

    [Fact]
    public void From_CountsLine_UsesTheSameWordsAsThePage()
    {
        var result = Result(
            BatchItemResult.Converted("a.p7m", "a.pdf", null, null),
            BatchItemResult.Failed("b.p7m", "No."));

        var report = BatchReportBuilder.From(result, "x", Now);

        Assert.Equal(string.Join(" · ", BatchOutcome.For(result).CountParts), report.CountsLine);
        Assert.Contains("1 convertito", report.CountsLine);
    }

    [Fact]
    public void From_OriginalNotSaved_IsOneRowWithTheNote()
    {
        var result = Result(BatchItemResult.Converted("a.p7m", "a.pdf", null, null,
            originalFailure: "disco pieno"));

        var row = Assert.Single(BatchReportBuilder.From(result, "x", Now).Rows);

        Assert.Equal("Convertito", row.Outcome);
        Assert.Contains("disco pieno", row.Note);
    }

    [Fact]
    public void From_SavedAsIs_ShowsTheSavedFileAndNote()
    {
        var result = Result(BatchItemResult.Converted("a.docx.p7m", @"C:\Out\a.docx", null, null, savedAsIs: true));

        var row = Assert.Single(BatchReportBuilder.From(result, "x", Now).Rows);

        Assert.Equal("a.docx", row.CreatedFile);
        Assert.Equal(BatchItemResult.SavedAsIsMessage, row.Note);
    }

    [Fact]
    public void From_NoCell_ContainsFolderSegments()
    {
        var result = Result(
            BatchItemResult.Failed(@"C:\Clienti\x.zip", @"Non si legge sotto\cartella\interna\doc.xml: rovinato."),
            BatchItemResult.Skipped("/home/u/y.zip", "Voce a/b/c/inner.xml saltata, vale e/o altro.", "dir/sub/inner.xml"),
            BatchItemResult.Converted(@"C:\In\z.zip", @"C:\Out\z.pdf", "a/b/z.xml", null));

        var rows = BatchReportBuilder.From(result, @"C:\In", Now).Rows;

        foreach (var row in rows)
        {
            foreach (var cell in new[] { row.SourceFile, row.CreatedFile, row.Note })
            {
                Assert.DoesNotContain("\\", cell ?? "");
                Assert.DoesNotContain("/", (cell ?? "").Replace("e/o", ""));
            }
        }

        Assert.Equal("Non si legge doc.xml: rovinato.", rows[0].Note);
        Assert.Contains("inner.xml saltata", rows[1].Note);
        Assert.Contains("e/o", rows[1].Note);
    }

    [Theory]
    [InlineData("Fattura del 23/06/2026", "Fattura del 23/06/2026")]
    [InlineData("Serve il consenso del titolare e/o.", "Serve il consenso del titolare e/o.")]
    [InlineData("Vedi n. 12/A.", "Vedi n. 12/A.")]
    [InlineData("Periodo 06/2026.", "Periodo 06/2026.")]
    [InlineData(@"Non si apre C:\Clienti\2026\x.pdf perché rovinato", "Non si apre x.pdf perché rovinato")]
    [InlineData(@"Non si apre \\server\share\x.xml.", "Non si apre x.xml.")]
    [InlineData("La voce fatture/2026/a.xml non si legge.", "La voce a.xml non si legge.")]
    [InlineData("Voce fatture/2026/a.xml.p7m: rovinata", "Voce a.xml.p7m: rovinata")]
    public void From_Note_KeepsNormalTextAndStripsOnlyPaths(string note, string expected)
    {
        var result = Result(BatchItemResult.Failed("a.p7m", note));

        Assert.Equal(expected, BatchReportBuilder.From(result, "x", Now).Rows[0].Note);
    }

    // ---- CSV ----------------------------------------------------------------------

    private static BatchReport Sample(params BatchReportRow[] rows)
        => new(Now, "Cartella", "1 convertito", rows);

    [Fact]
    public void Csv_HasHeader_Bom_Separator_AndCrLf()
    {
        var bytes = BatchReportCsv.ToBytes(Sample(
            new BatchReportRow("Convertito", "a.p7m", "a.pdf", "Rossi Mario", "05/03/2026", "Sì", null)));

        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        var lines = text.Split("\r\n");
        Assert.Equal("Esito;File di partenza;Documento creato;Firmato da;Data della firma;La firma corrisponde;Note", lines[0]);
        Assert.Equal("Convertito;a.p7m;a.pdf;Rossi Mario;05/03/2026;Sì;", lines[1]);
        // Dopo la tabella, una riga vuota e l'avvertenza sulle firme.
        Assert.Equal("", lines[2]);
        Assert.Equal("Nota: " + SignatureSummary.Disclaimer, lines[3]);
        Assert.Equal("", lines[4]);
        Assert.Equal(5, lines.Length);
    }

    [Fact]
    public void Csv_AlwaysEndsWithTheSignatureDisclaimer()
    {
        var text = Encoding.UTF8.GetString(BatchReportCsv.ToBytes(Sample()));

        Assert.Contains("Nota: Serve per leggere il documento: non è una verifica con valore legale.", text);
        Assert.EndsWith("Nota: " + SignatureSummary.Disclaimer + "\r\n", text);
    }

    [Fact]
    public void Csv_NeutralisesFormulasAndQuotes()
    {
        var bytes = BatchReportCsv.ToBytes(Sample(
            new BatchReportRow("Non convertito", "=cmd.p7m", null, "+Mario; Rossi", null, null, "dice \"no\"")));

        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("'=cmd.p7m", text);
        Assert.Contains("\"'+Mario; Rossi\"", text);
        Assert.Contains("\"dice \"\"no\"\"\"", text);
    }

    [Fact]
    public void Csv_SuggestedName()
        => Assert.Equal("rapporto-conversione-2026-12-21.csv", BatchReportCsv.SuggestFileName(Now));

    // ---- PDF ----------------------------------------------------------------------

    private static BatchReport TwoRows() => Sample(
        new BatchReportRow("Convertito", "a.p7m", "a.pdf", "Rossi Mario", "05/03/2026", "Sì", null),
        new BatchReportRow("Non convertito", "b.p7m", null, null, null, null, "Il file è rovinato."));

    [Fact]
    public void Pdf_StartsWithPdfMagic_AndHeaderTextIsInIt()
    {
        BatchReportPdfRenderer.Render(TwoRows(), null, null); // riscaldamento

        var plain = BatchReportPdfRenderer.Render(TwoRows(), null, null);
        var withHeader = BatchReportPdfRenderer.Render(TwoRows(), "Studio Rossi", null);
        var otherHeader = BatchReportPdfRenderer.Render(TwoRows(), "Studio Bianchi", null);

        Assert.Equal("%PDF", Encoding.ASCII.GetString(withHeader, 0, 4));
        // Il testo dentro il PDF è compresso e a glifi: ci si accorge che
        // l'intestazione c'è perché cambia il documento e cambia con il testo.
        Assert.NotEqual(Convert.ToBase64String(plain), Convert.ToBase64String(withHeader));
        Assert.NotEqual(Convert.ToBase64String(withHeader), Convert.ToBase64String(otherHeader));
    }

    [Fact]
    public void Pdf_CarriesTheSignatureDisclaimer()
    {
        // Il testo delle pagine è compresso e a glifi: l'avvertenza si cerca
        // dove il PDF la tiene in chiaro (l'oggetto del documento) e nelle
        // righe che il rapporto scrive sotto il titolo e nel piè di pagina.
        var pdf = BatchReportPdfRenderer.Render(TwoRows(), null, null);
        var raw = Encoding.Latin1.GetString(pdf);

        // Con la "è" l'oggetto è scritto in UTF-16 (esadecimale, con il BOM FEFF).
        var utf16Hex = "FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(SignatureSummary.Disclaimer));
        Assert.True(raw.Contains(SignatureSummary.Disclaimer) || raw.Contains(utf16Hex));
        Assert.Equal(SignatureSummary.Disclaimer, BatchReportPdfRenderer.Notice);
    }

    [Fact]
    public void Pdf_ManyRows_RendersWithoutError()
    {
        var rows = Enumerable.Range(0, 120)
            .Select(i => new BatchReportRow("Convertito", $"fattura-{i}.xml.p7m", $"fattura-{i}.pdf",
                "Rossi Mario, Bianchi Luca", "05/03/2026", "Sì", i % 7 == 0 ? "Una nota abbastanza lunga da andare a capo nella cella" : null))
            .ToArray();

        var pdf = BatchReportPdfRenderer.Render(Sample(rows), "Studio", null);

        Assert.True(pdf.Length > 1000);
    }

    [Fact]
    public void Pdf_WithValidLogo_IsBiggerThanWithout()
    {
        BatchReportPdfRenderer.Render(TwoRows(), "Studio", null); // riscaldamento
        var png = MakePng(64, 64);

        var without = BatchReportPdfRenderer.Render(TwoRows(), "Studio", null);
        var with = BatchReportPdfRenderer.Render(TwoRows(), "Studio", png);

        Assert.True(with.Length > without.Length);
    }

    [Fact]
    public void Pdf_WithRandomBytesAsLogo_DoesNotThrow()
    {
        var junk = new byte[500];
        new Random(1).NextBytes(junk);

        var pdf = BatchReportPdfRenderer.Render(TwoRows(), "Studio", junk);

        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void Pdf_WithBrokenButPngShapedLogo_DoesNotThrow()
    {
        // Intestazione PNG vera, dati rovinati: passa il controllo di forma ma non si legge.
        var png = MakePng(32, 32);
        var broken = png[..40].Concat(new byte[50]).ToArray();

        var pdf = BatchReportPdfRenderer.Render(TwoRows(), "Studio", broken);

        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }

    // ---- Logo ---------------------------------------------------------------------

    private const string NotUsable = "Questa immagine non si può usare: scegli un file PNG o JPG.";
    private const string TooBig = "L'immagine è troppo grande: scegline una sotto i 2 MB.";

    [Fact]
    public void Logo_ValidPng_IsAcceptable()
    {
        Assert.True(ReportLogo.IsAcceptable(MakePng(10, 10), out var problem));
        Assert.Null(problem);
    }

    [Fact]
    public void Logo_ValidJpeg_IsAcceptable()
    {
        Assert.True(ReportLogo.IsAcceptable(MakeJpegHeader(200, 100), out var problem));
        Assert.Null(problem);
    }

    [Fact]
    public void Logo_RandomBytes_AreNotAcceptable()
    {
        var junk = new byte[500];
        new Random(2).NextBytes(junk);
        junk[0] = 0;

        Assert.False(ReportLogo.IsAcceptable(junk, out var problem));
        Assert.Equal(NotUsable, problem);
    }

    [Fact]
    public void Logo_RenamedBmp_IsNotAcceptable()
    {
        var bmp = new byte[2000];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';

        Assert.False(ReportLogo.IsAcceptable(bmp, out var problem));
        Assert.Equal(NotUsable, problem);
    }

    [Fact]
    public void Logo_EmptyOrNull_IsNotAcceptable()
    {
        Assert.False(ReportLogo.IsAcceptable([], out var problem));
        Assert.Equal(NotUsable, problem);
        Assert.False(ReportLogo.IsAcceptable(null!, out _));
    }

    [Fact]
    public void Logo_ThreeMegabytes_IsTooBig()
    {
        var big = MakePng(10, 10).Concat(new byte[3 * 1024 * 1024]).ToArray();

        Assert.False(ReportLogo.IsAcceptable(big, out var problem));
        Assert.Equal(TooBig, problem);
    }

    [Fact]
    public void Logo_MoreThan4000PixelsPerSide_IsNotAcceptable()
    {
        Assert.False(ReportLogo.IsAcceptable(MakePngHeaderOnly(4001, 10), out var p1));
        Assert.NotNull(p1);
        Assert.False(ReportLogo.IsAcceptable(MakeJpegHeader(10, 4001), out var p2));
        Assert.NotNull(p2);
        Assert.True(ReportLogo.IsAcceptable(MakePngHeaderOnly(4000, 4000), out _));
    }

    [Fact]
    public void Logo_PngWithTruncatedHeader_IsNotAcceptable()
    {
        Assert.False(ReportLogo.IsAcceptable([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0], out var problem));
        Assert.Equal(NotUsable, problem);
    }

    // ---- Licenza ------------------------------------------------------------------

    [Fact]
    public void QuestPdfSetup_SetsCommunityLicense_AndCanBeCalledTwice()
    {
        QuestPdfSetup.Ensure();
        QuestPdfSetup.Ensure();

        Assert.Equal(QuestPDF.Infrastructure.LicenseType.Community, QuestPDF.Settings.License);
    }

    // ---- Immagini di prova --------------------------------------------------------

    private static byte[] MakePngHeaderOnly(int width, int height)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(ms, "IHDR", [.. Be(width), .. Be(height), 8, 2, 0, 0, 0]);
        return ms.ToArray();
    }

    private static byte[] MakePng(int width, int height)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(ms, "IHDR", [.. Be(width), .. Be(height), 8, 2, 0, 0, 0]);

        var raw = new byte[height * (1 + width * 3)];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var o = y * (1 + width * 3) + 1 + x * 3;
                raw[o] = (byte)(x * 255 / Math.Max(1, width));
                raw[o + 1] = (byte)(y * 255 / Math.Max(1, height));
                raw[o + 2] = 128;
            }
        }

        using var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Optimal, leaveOpen: true))
        {
            zs.Write(raw);
        }

        WriteChunk(ms, "IDAT", z.ToArray());
        WriteChunk(ms, "IEND", []);
        return ms.ToArray();
    }

    private static byte[] MakeJpegHeader(int width, int height)
        =>
        [
            0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0,
            0xFF, 0xC0, 0x00, 0x11, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width,
            3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1
        ];

    private static byte[] Be(int v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        s.Write(Be(data.Length));
        var body = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        s.Write(body);
        s.Write(Be((int)Crc32(body)));
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return ~crc;
    }
}
