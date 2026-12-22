using System.Text;
using ApriP7M.Core.Detection;
using Xunit;

namespace ApriP7M.Core.Tests;

public class FileTypeDetectorTests
{
    [Fact]
    public void Detect_P7mByExtension_ReturnsP7m()
    {
        var header = "anything"u8.ToArray();
        Assert.Equal(FileKind.P7m, FileTypeDetector.Detect(header, "documento.pdf.p7m"));
        Assert.Equal(FileKind.P7m, FileTypeDetector.Detect(header, "fattura.xml.p7m"));
        Assert.Equal(FileKind.P7m, FileTypeDetector.Detect(header, "file.p7m"));
    }

    [Fact]
    public void Detect_PdfByMagic_ReturnsPdf()
    {
        var header = "%PDF-1.7 ..."u8.ToArray();
        Assert.Equal(FileKind.Pdf, FileTypeDetector.Detect(header, "senza-estensione"));
    }

    [Fact]
    public void Detect_ZipByMagic_ReturnsZip()
    {
        byte[] header = { 0x50, 0x4B, 0x03, 0x04, 0x00 };
        Assert.Equal(FileKind.Zip, FileTypeDetector.Detect(header, "archivio"));
    }

    [Fact]
    public void Detect_InvoiceXml_ReturnsInvoiceXml()
    {
        var xml = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><p:FatturaElettronica xmlns:p=\"x\"><a/></p:FatturaElettronica>");
        Assert.Equal(FileKind.InvoiceXml, FileTypeDetector.Detect(xml, "fattura.xml"));
    }

    [Fact]
    public void Detect_GenericXml_ReturnsXml()
    {
        var xml = "<?xml version=\"1.0\"?><root/>"u8.ToArray();
        Assert.Equal(FileKind.Xml, FileTypeDetector.Detect(xml, "dati.xml"));
    }

    [Theory]
    [InlineData("contratto.docx")]
    [InlineData("bilancio.xlsx")]
    [InlineData("lettera.odt")]
    public void Detect_RealPdfOrXmlBytes_WinOverAnOfficeName(string name)
    {
        // "contratto.docx.p7m" che dentro è un PDF: si vede come PDF, non si
        // salva com'è con un nome da Word che non si aprirebbe.
        Assert.Equal(FileKind.Pdf, FileTypeDetector.Detect("%PDF-1.7 ..."u8.ToArray(), name));
        Assert.Equal(FileKind.Xml, FileTypeDetector.Detect("<?xml version=\"1.0\"?><root/>"u8.ToArray(), name));
        var invoice = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><p:FatturaElettronica xmlns:p=\"x\"><a/></p:FatturaElettronica>");
        Assert.Equal(FileKind.InvoiceXml, FileTypeDetector.Detect(invoice, name));
    }

    [Fact]
    public void Detect_OfficeName_CountsOnlyWhenTheContentIsAZip()
    {
        // Intestazione ZIP parziale (i byte non bastano a dire che è Word): vale il nome.
        byte[] zipStart = { 0x50, 0x4B, 0x03, 0x04, 0x00 };
        Assert.Equal(FileKind.Unknown, FileTypeDetector.Detect(zipStart, "contratto.docx"));
        Assert.Equal(FileKind.Zip, FileTypeDetector.Detect(zipStart, "fatture.zip"));

        // Né ZIP né PDF né XML: resta un documento sconosciuto, salvato com'è.
        Assert.Equal(FileKind.Unknown, FileTypeDetector.Detect("testo qualsiasi"u8.ToArray(), "contratto.docx"));
    }

    [Fact]
    public void ToGenericLabel_NeverLeaksFileName()
    {
        Assert.Equal("P7M", FileTypeDetector.ToGenericLabel(FileKind.P7m));
        Assert.Equal("XML_FATTURA", FileTypeDetector.ToGenericLabel(FileKind.InvoiceXml));
        Assert.Equal("SCONOSCIUTO", FileTypeDetector.ToGenericLabel(FileKind.Unknown));
    }
}
