using ApriP7M.Core.Invoice;
using Xunit;

namespace ApriP7M.Core.Tests;

public class AttachmentNamingTests
{
    [Fact]
    public void KeepsNameWhenExtensionPresent()
    {
        var att = new EmbeddedAttachment { FileName = "report.xlsx", Format = "XLSX" };
        Assert.Equal("report.xlsx", AttachmentNaming.SafeFileName(att));
    }

    [Fact]
    public void AppendsExtensionFromFormatWhenMissing()
    {
        var att = new EmbeddedAttachment { FileName = "documento", Format = "PDF" };
        Assert.Equal("documento.pdf", AttachmentNaming.SafeFileName(att));
    }

    [Fact]
    public void FallsBackToGenericNameWhenEmpty()
    {
        var att = new EmbeddedAttachment { FileName = "", Format = "pdf" };
        Assert.Equal("allegato.pdf", AttachmentNaming.SafeFileName(att));
    }

    [Fact]
    public void UsesIndexInFallbackNameForMultiple()
    {
        var att = new EmbeddedAttachment { FileName = "   ", Format = "xml" };
        Assert.Equal("allegato-2.xml", AttachmentNaming.SafeFileName(att, index: 2));
    }

    [Fact]
    public void ReplacesInvalidCharacters()
    {
        var att = new EmbeddedAttachment { FileName = "fat:tura*2026?.pdf", Format = "PDF" };
        var name = AttachmentNaming.SafeFileName(att);
        Assert.DoesNotContain(':', name);
        Assert.DoesNotContain('*', name);
        Assert.DoesNotContain('?', name);
        Assert.EndsWith(".pdf", name);
    }

    [Fact]
    public void StripsPathComponents()
    {
        var att = new EmbeddedAttachment { FileName = @"..\..\segreto\dati.pdf", Format = "PDF" };
        Assert.Equal("dati.pdf", AttachmentNaming.SafeFileName(att));
    }

    [Fact]
    public void IgnoresImplausibleFormat()
    {
        // FormatoAttachment è testo libero: una descrizione non è un'estensione.
        var att = new EmbeddedAttachment { FileName = "nota", Format = "documento allegato" };
        Assert.Equal("nota", AttachmentNaming.SafeFileName(att));
    }

    [Fact]
    public void RemovesBidiOverrideThatDisguisesExtension()
    {
        // "fattura" + U+202E + "fdp.exe" a video sembra "fatturaexe.pdf": è un programma.
        var att = new EmbeddedAttachment { FileName = "fattura" + (char)0x202E + "fdp.exe", Format = "PDF" };
        var name = AttachmentNaming.SafeFileName(att);

        Assert.Equal("fatturafdp.exe", name);
        Assert.True(AttachmentNaming.IsPotentiallyDangerous(name));
    }

    [Theory]
    [InlineData("CON.pdf", "_CON.pdf")]
    [InlineData("nul", "_nul")]
    [InlineData("com1.xml", "_com1.xml")]
    [InlineData("console.pdf", "console.pdf")]
    public void EscapesWindowsReservedNames(string raw, string expected)
        => Assert.Equal(expected, AttachmentNaming.SanitizeFileName(raw));

    [Theory]
    [InlineData("programma.exe", true)]
    [InlineData("script.JS", true)]
    [InlineData("collegamento.lnk", true)]
    [InlineData("foglio.xlsm", true)]
    [InlineData("trucco.exe.", true)]
    [InlineData("fattura.pdf", false)]
    [InlineData("tabella.xlsx", false)]
    [InlineData("senza-estensione", false)]
    [InlineData(null, false)]
    public void RecognizesExecutableTypes(string? name, bool dangerous)
        => Assert.Equal(dangerous, AttachmentNaming.IsPotentiallyDangerous(name));
}
