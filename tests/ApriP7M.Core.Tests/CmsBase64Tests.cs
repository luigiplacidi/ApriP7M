using System.IO.Compression;
using System.Text;
using ApriP7M.Core;
using ApriP7M.Core.P7m;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Cms;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Operators;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Molti .p7m italiani reali sono testo base64 (con o senza righe PEM, a capo
/// ogni 64/76 caratteri): vanno letti come quelli binari.
/// </summary>
public class CmsBase64Tests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n");

    private static string Wrap(string b64, int width, string eol)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < b64.Length; i += width)
        {
            sb.Append(b64, i, Math.Min(width, b64.Length - i)).Append(eol);
        }
        return sb.ToString();
    }

    [Theory]
    [InlineData("BEGIN CMS", 64, "\n")]
    [InlineData("BEGIN PKCS7", 64, "\r\n")]
    [InlineData("BEGIN PKCS #7 SIGNED DATA", 76, "\r\n")]
    [InlineData("", 76, "\r\n")]
    [InlineData("", 64, "\n")]
    [InlineData("", 100000, "")]
    public void Extract_Base64Variants_ReturnsContent(string header, int width, string eol)
    {
        var b64 = Convert.ToBase64String(Sign(Pdf));
        var body = Wrap(b64, width, eol.Length == 0 ? "" : eol);
        var text = header.Length == 0
            ? body
            : $"-----{header}-----{eol}{body}-----{header.Replace("BEGIN", "END")}-----{eol}";

        var result = CmsExtractor.Extract(Encoding.ASCII.GetBytes(text), "documento.pdf.p7m");

        Assert.Equal(Pdf, result.Content);
        Assert.Equal("pdf", result.SuggestedExtension);
    }

    [Fact]
    public void Extract_Base64WithBomAndTrailingBlankLines_ReturnsContent()
    {
        var text = "\uFEFF" + Wrap(Convert.ToBase64String(Sign(Pdf)), 76, "\r\n") + "\r\n\r\n";
        var result = CmsExtractor.Extract(new UTF8Encoding(false).GetBytes(text), "a.pdf.p7m");
        Assert.Equal(Pdf, result.Content);
    }

    [Fact]
    public void Extract_TextNotBase64_KeepsClearError()
    {
        var ex = Assert.Throws<ApriP7MException>(
            () => CmsExtractor.Extract("Ciao, questo non è un p7m!"u8.ToArray(), "x.p7m"));
        Assert.Equal(ErrorCode.NotValidCms, ex.Code);
        Assert.Contains("non sembra un .p7m valido", ex.Message);
    }

    [Fact]
    public void Extract_ValidBase64ButNotCms_KeepsClearError()
    {
        var text = Convert.ToBase64String("ciao ciao ciao ciao"u8.ToArray());
        var ex = Assert.Throws<ApriP7MException>(
            () => CmsExtractor.Extract(Encoding.ASCII.GetBytes(text), "x.p7m"));
        Assert.Equal(ErrorCode.NotValidCms, ex.Code);
    }

    [Fact]
    public void DocumentService_Base64P7mInsideZip_IsOpened()
    {
        var b64 = Wrap(Convert.ToBase64String(Sign(Pdf)), 64, "\n");
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("firmato.pdf.p7m");
            using var s = entry.Open();
            s.Write(Encoding.ASCII.GetBytes(b64));
        }

        var docs = new DocumentService().Open(ms.ToArray(), "archivio.zip");

        Assert.Single(docs);
        Assert.Equal(Pdf, docs[0].OriginalContent);
    }

    [Fact]
    public void RealFile_PemFormat_IsOpened_WhenPresent()
    {
        // File vero, fuori dal repository: la cartella si indica con la variabile
        // d'ambiente APRIP7M_TEST_FILES. Senza, il test non controlla niente.
        var folder = Environment.GetEnvironmentVariable("APRIP7M_TEST_FILES");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        var path = Path.Combine(folder, "p7m", "09_p7m_pem_format.pdf.p7m");
        if (!File.Exists(path))
        {
            return;
        }

        var result = CmsExtractor.Extract(path, Path.GetFileName(path));
        Assert.Equal("%PDF", Encoding.ASCII.GetString(result.Content, 0, 4));
    }

    private static byte[] Sign(byte[] content)
    {
        var keyGen = new RsaKeyPairGenerator();
        keyGen.Init(new KeyGenerationParameters(new SecureRandom(), 2048));
        var keyPair = keyGen.GenerateKeyPair();
        var name = new X509Name("CN=Firmatario di test, C=IT");
        var certGen = new X509V3CertificateGenerator();
        certGen.SetSerialNumber(BigInteger.One);
        certGen.SetIssuerDN(name);
        certGen.SetSubjectDN(name);
        certGen.SetNotBefore(DateTime.UtcNow.AddDays(-1));
        certGen.SetNotAfter(DateTime.UtcNow.AddDays(1));
        certGen.SetPublicKey(keyPair.Public);
        var cert = certGen.Generate(new Asn1SignatureFactory("SHA256WITHRSA", keyPair.Private));
        var generator = new CmsSignedDataGenerator();
        generator.AddSignerInfoGenerator(
            new SignerInfoGeneratorBuilder().Build(
                new Asn1SignatureFactory("SHA256WITHRSA", keyPair.Private), cert));
        return generator.Generate(new CmsProcessableByteArray(content), encapsulate: true).GetEncoded();
    }
}
