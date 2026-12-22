using ApriP7M.Core.Batch;
using ApriP7M.Core.Invoice;
using Xunit;

namespace ApriP7M.Core.Tests;

public class FileNamePatternTests
{
    private static readonly DateTime Oggi = new(2026, 9, 23);

    private static InvoiceSummary Fattura() => new()
    {
        Date = "2026-01-15",
        SupplierName = "Acme S.r.l.",
        SupplierVatNumber = "IT01234567890",
        Number = "2026/001",
        DocumentType = "TD01"
    };

    [Fact]
    public void Invoice_DataFornitoreNumero()
    {
        var name = FileNamePattern.Build("{data}_{fornitore}_{numero}", Fattura(), "fattura.xml.p7m", 1, Oggi);
        Assert.Equal("2026-01-15_Acme-Srl_2026-001.pdf", name);
    }

    [Fact]
    public void Invoice_CustomOrderWithVatNumber()
    {
        var name = FileNamePattern.Build("{fornitore} {piva} {data}", Fattura(), "x.xml", 1, Oggi);
        Assert.Equal("Acme-Srl IT01234567890 2026-01-15.pdf", name);
    }

    [Fact]
    public void Supplier_PunctuationBecomesDashesKeepingCase()
    {
        var summary = new InvoiceSummary { SupplierName = "ROSSI MARIO & FIGLI S.N.C." };
        var name = FileNamePattern.Build("{fornitore}", summary, "x.xml", 1, Oggi);
        Assert.Equal("ROSSI-MARIO-FIGLI-SNC.pdf", name);
    }

    [Fact]
    public void Number_WithSpaceAndSlash_BecomesDashes()
    {
        var summary = new InvoiceSummary { Number = "FPR 12/26" };
        var name = FileNamePattern.Build("{numero}", summary, "x.xml", 1, Oggi);
        Assert.Equal("FPR-12-26.pdf", name);
    }

    [Fact]
    public void CreditNote_DefaultPattern_StartsWithNC()
    {
        var creditNote = new InvoiceSummary
        {
            Date = "2026-01-15",
            SupplierName = "Acme S.r.l.",
            Number = "2026/001",
            DocumentType = "TD04"
        };

        var name = FileNamePattern.Build("{data}_{fornitore}_{numero}", creditNote, "fattura.xml.p7m", 1, Oggi);
        Assert.Equal("NC_2026-01-15_Acme-Srl_2026-001.pdf", name);
    }

    [Fact]
    public void CreditNote_PatternWithTipo_DoesNotDuplicatePrefix()
    {
        // Lo schema mostra già "TD04": non serve ripetere l'informazione con NC_.
        var creditNote = new InvoiceSummary { DocumentType = "TD04", Number = "2026/001" };

        var name = FileNamePattern.Build("{tipo}_{numero}", creditNote, "x.xml", 1, Oggi);
        Assert.Equal("TD04_2026-001.pdf", name);
    }

    [Fact]
    public void Lot_AppendsRemainingCountToNumber()
    {
        var summary = new InvoiceSummary { FirstNumber = "123", DocumentCount = 3 };

        var name = FileNamePattern.Build("{numero}", summary, "x.xml", 1, Oggi);
        Assert.Equal("123+2.pdf", name);
    }

    [Fact]
    public void NonInvoice_OriginalNameAndToday()
    {
        // Un contratto firmato: nessun dato di fattura, ma lo schema funziona lo stesso.
        var name = FileNamePattern.Build("{nome}_{oggi}", null, @"C:\Contratti\contratto-rossi.pdf.p7m", 1, Oggi);
        Assert.Equal("contratto-rossi_2026-09-23.pdf", name);
    }

    [Fact]
    public void NonInvoice_InvoiceFieldsVanishWithoutLeavingDoubleSeparators()
    {
        var name = FileNamePattern.Build("{data}_{fornitore}_{nome}", null, "verbale.pdf.p7m", 1, Oggi);
        Assert.Equal("verbale.pdf", name);
    }

    [Fact]
    public void NonInvoice_InvoiceOnlyPattern_FallsBackToOriginalName()
    {
        // Schema solo da fattura su un documento qualsiasi: niente nome vuoto.
        var name = FileNamePattern.Build("{fornitore}_{numero}", null, "delibera.pdf.p7m", 1, Oggi);
        Assert.Equal("delibera.pdf", name);
    }

    [Fact]
    public void Sequence_IsPaddedToThreeDigits()
    {
        Assert.Equal("007_scan.pdf", FileNamePattern.Build("{n}_{nome}", null, "scan.pdf", 7, Oggi));
    }

    [Fact]
    public void Folder_UsesLastSegmentOnly()
    {
        var name = FileNamePattern.Build("{cartella}_{n}", null, "a.pdf", 2, Oggi, @"C:\Archivio\Gennaio 2026");
        Assert.Equal("Gennaio 2026_002.pdf", name);
    }

    [Fact]
    public void FreeTextIsKept_AndInvalidCharactersReplaced()
    {
        var name = FileNamePattern.Build("Studio Bianchi - {nome}: copia?", null, "atto.pdf", 1, Oggi);
        Assert.DoesNotContain(':', name);
        Assert.DoesNotContain('?', name);
        Assert.StartsWith("Studio Bianchi - atto", name);
        Assert.EndsWith(".pdf", name);
    }

    [Fact]
    public void UnknownPlaceholder_IsDroppedFromName()
    {
        var name = FileNamePattern.Build("{nome}_{fornitor}", null, "atto.pdf", 1, Oggi);
        Assert.Equal("atto.pdf", name);
    }

    [Fact]
    public void UnknownPlaceholders_AreReported()
    {
        var unknown = FileNamePattern.UnknownPlaceholders("{data}_{fornitor}_{nome}_{boh}");
        Assert.Equal(["{fornitor}", "{boh}"], unknown);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyPattern_UsesOriginalName(string? pattern)
    {
        Assert.Equal("atto.pdf", FileNamePattern.Build(pattern, null, "atto.pdf.p7m", 1, Oggi));
    }

    [Fact]
    public void Placeholders_AreCaseInsensitive()
    {
        Assert.Equal("atto_2026-09-23.pdf", FileNamePattern.Build("{NOME}_{Oggi}", null, "atto.pdf", 1, Oggi));
    }
}
