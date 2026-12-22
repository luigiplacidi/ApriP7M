using System.IO.Compression;
using System.Text;
using ApriP7M.Core.Signatures;
using Org.BouncyCastle.Cms;
using Xunit;

namespace ApriP7M.Core.Tests;

public class SignatureReaderTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n");

    [Fact]
    public void Read_SingleSigner_ReturnsNameTaxCodeIssuerDatesAndIntact()
    {
        var signer = TestPki.CreateCert(cn: "ROSSI MARIO", given: "MARIO", surname: "ROSSI",
            serial: "TINIT-RSSMRA80A01H501U", issuerOrg: "Ente Certificatore di Prova",
            from: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), to: new DateTime(2029, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            qualified: true);
        var cms = new CmsSignedData(TestPki.CreateSignedCms("ciao"u8.ToArray(), [signer], new DateTime(2026, 6, 23, 8, 36, 0, DateTimeKind.Utc)));
        var s = Assert.Single(SignatureReader.Read(cms, 1));
        Assert.Equal("MARIO ROSSI", s.SignerName);
        Assert.Equal("MARIO", s.GivenName);
        Assert.Equal("ROSSI", s.Surname);
        Assert.Equal("RSSMRA80A01H501U", s.TaxCode);
        Assert.Equal("Ente Certificatore di Prova", s.Issuer);
        Assert.Equal(new DateTime(2026, 6, 23, 8, 36, 0, DateTimeKind.Utc), s.SigningTime);
        Assert.Equal(SignatureIntegrity.Intact, s.Integrity);
        Assert.True(s.IsQualified);
        Assert.True(s.CertificateValidAtSigning);
        Assert.Equal(1, s.EnvelopeLevel);
    }

    [Fact]
    public void Read_TamperedContent_IsBroken_NeverThrows()
    {
        var signer = TestPki.CreateCert(cn: "BIANCHI LAURA");
        var bytes = TestPki.Tamper(TestPki.CreateSignedCms("documento"u8.ToArray(), [signer], null));
        var s = Assert.Single(SignatureReader.Read(new CmsSignedData(bytes), 1));
        Assert.Equal(SignatureIntegrity.Broken, s.Integrity);
        Assert.Null(s.SigningTime);
        Assert.Null(s.CertificateValidAtSigning);
    }

    [Fact]
    public void Read_TwoSigners_ReturnsBoth()
    {
        var a = TestPki.CreateCert(cn: "ROSSI MARIO");
        var b = TestPki.CreateCert(cn: "BIANCHI LAURA");
        var cms = new CmsSignedData(TestPki.CreateSignedCms("x"u8.ToArray(), [a, b], null));
        Assert.Equal(["ROSSI MARIO", "BIANCHI LAURA"], SignatureReader.Read(cms, 1).Select(s => s.SignerName));
    }

    [Fact]
    public void Read_AccentedNameInUtf8_IsReadable()
    {
        var signer = TestPki.CreateCert(cn: "D'ANGELO MARÌA RÒSA", serial: "TINIT-DNGMRR70A41H501X");
        var s = Assert.Single(SignatureReader.Read(new CmsSignedData(TestPki.CreateSignedCms("x"u8.ToArray(), [signer], null)), 1));
        Assert.Equal("D'ANGELO MARÌA RÒSA", s.SignerName);
        Assert.Null(s.GivenName);
        Assert.Null(s.Surname);
        Assert.Equal("DNGMRR70A41H501X", s.TaxCode);
    }

    [Fact]
    public void Read_SignedAfterCertificateExpired_FlagsIt()
    {
        var signer = TestPki.CreateCert(cn: "ROSSI MARIO", from: new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), to: new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var s = Assert.Single(SignatureReader.Read(new CmsSignedData(TestPki.CreateSignedCms("x"u8.ToArray(), [signer], new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc))), 1));
        Assert.False(s.CertificateValidAtSigning);
        // La firma corrisponde lo stesso: la scadenza si segnala a parte.
        Assert.Equal(SignatureIntegrity.Intact, s.Integrity);
    }

    [Fact]
    public void Read_SignatureValueAltered_IsBroken()
    {
        var signer = TestPki.CreateCert(cn: "ROSSI MARIO");
        var bytes = TestPki.CreateSignedCms("documento"u8.ToArray(), [signer], null);
        var signatureValue = new CmsSignedData(bytes).GetSignerInfos().GetSigners().Single().GetSignature();

        var s = Assert.Single(SignatureReader.Read(new CmsSignedData(TestPki.FlipLastByteOf(bytes, signatureValue)), 1));
        Assert.Equal(SignatureIntegrity.Broken, s.Integrity);
        Assert.Equal("ROSSI MARIO", s.SignerName);
    }

    [Fact]
    public void Read_SignedSigningTimeAltered_IsBroken()
    {
        var signer = TestPki.CreateCert(cn: "ROSSI MARIO");
        var bytes = TestPki.CreateSignedCms("documento"u8.ToArray(), [signer], new DateTime(2026, 6, 23, 8, 36, 0, DateTimeKind.Utc));
        // UTCTime "260623083600Z": si cambia la prima cifra dei secondi (00 → 10),
        // la data resta valida ma non è più quella firmata.
        var altered = TestPki.FlipLastByteOf(bytes, "26062308360"u8.ToArray());

        var s = Assert.Single(SignatureReader.Read(new CmsSignedData(altered), 1));
        Assert.Equal(SignatureIntegrity.Broken, s.Integrity);
        Assert.Equal(new DateTime(2026, 6, 23, 8, 36, 10, DateTimeKind.Utc), s.SigningTime);
    }

    [Fact]
    public void Read_DetachedSignature_IsNotCheckable_NotBroken()
    {
        var a = TestPki.CreateCert(cn: "ROSSI MARIO");
        var b = TestPki.CreateCert(cn: "BIANCHI LAURA");
        var cms = new CmsSignedData(TestPki.CreateSignedCms("documento"u8.ToArray(), [a, b], null, encapsulate: false));
        Assert.Null(cms.SignedContent);

        var signatures = SignatureReader.Read(cms, 1);
        Assert.Equal(["ROSSI MARIO", "BIANCHI LAURA"], signatures.Select(s => s.SignerName));
        Assert.All(signatures, s => Assert.Equal(SignatureIntegrity.NotCheckable, s.Integrity));
    }

    [Fact]
    public void Read_ManySigners_StaysFast_AndVerifiesOnlyTheFirst20()
    {
        // Un file costruito ad arte con centinaia di firme non deve bloccare
        // l'apertura: ogni verifica rilegge tutto il documento.
        var signer = TestPki.CreateCert(cn: "ROSSI MARIO");
        var cms = new CmsSignedData(TestPki.CreateSignedCms(
            "documento"u8.ToArray(), Enumerable.Repeat(signer, 200).ToArray(), null));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var signatures = SignatureReader.Read(cms, 1);
        watch.Stop();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Lettura troppo lenta: {watch.Elapsed}");
        Assert.Equal(200, signatures.Count);
        Assert.Equal(20, SignatureReader.MaxVerifiedSigners);
        Assert.All(signatures.Take(20), s => Assert.Equal(SignatureIntegrity.Intact, s.Integrity));
        Assert.All(signatures.Skip(20), s => Assert.Equal(SignatureIntegrity.NotCheckable, s.Integrity));
        Assert.All(signatures, s => Assert.Equal("ROSSI MARIO", s.SignerName));
    }

    [Fact]
    public void Read_NonStringSubjectValue_IsTreatedAsAbsent()
    {
        // "#…" chiede a BouncyCastle di scrivere il valore così com'è: qui una
        // UniversalString ("AB"), che GetValueList restituisce come "#1c08…".
        var signer = TestPki.CreateCert(cn: "#1C080000004100000042", serial: "TINIT-RSSMRA80A01H501U");
        var s = Assert.Single(SignatureReader.Read(new CmsSignedData(TestPki.CreateSignedCms("x"u8.ToArray(), [signer], null)), 1));
        Assert.Null(s.SignerName);
        Assert.Equal("RSSMRA80A01H501U", s.TaxCode);
        Assert.Equal(SignatureIntegrity.Intact, s.Integrity);
    }

    // Il file di test-corpus/generated è ignorato da git: la doppia busta si
    // costruisce qui, con lo stesso nome, così il test gira su ogni copia del repo.
    [Fact]
    public void OpenDocument_DoubleEnvelope_CollectsSignaturesOuterFirst()
    {
        var outer = TestPki.CreateCert(cn: "ROSSI MARIO");
        var inner = TestPki.CreateCert(cn: "BIANCHI LAURA");
        var bytes = TestPki.CreateSignedCms(TestPki.CreateSignedCms(Pdf, [inner], null), [outer], null);
        var dir = Path.Combine(Path.GetTempPath(), "aprip7m-signature-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "documento-doppia-firma.pdf.p7m.p7m");
            File.WriteAllBytes(path, bytes);

            var docs = new DocumentService().Open(path);
            var doc = Assert.Single(docs);
            Assert.Equal([1, 2], doc.Signatures.Select(s => s.EnvelopeLevel));
            Assert.Equal(["ROSSI MARIO", "BIANCHI LAURA"], doc.Signatures.Select(s => s.SignerName));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    // --- Oltre il brief: casi limite che l'interfaccia dovrà mostrare. ---

    [Fact]
    public void Read_QcStatementsWithoutCompliance_IsNotQualified_AndAbsentIsUnknown()
    {
        var notQualified = TestPki.CreateCert(cn: "ROSSI MARIO", qualified: false);
        var unknown = TestPki.CreateCert(cn: "BIANCHI LAURA");
        var signatures = SignatureReader.Read(
            new CmsSignedData(TestPki.CreateSignedCms("x"u8.ToArray(), [notQualified, unknown], null)), 1);
        Assert.Equal([false, null], signatures.Select(s => s.IsQualified));
    }

    [Fact]
    public void Read_SignerCertificateMissing_IsNotCheckable_WithNullFields()
    {
        var signer = TestPki.CreateCert(cn: "ROSSI MARIO");
        var withCert = new CmsSignedData(TestPki.CreateSignedCms("x"u8.ToArray(), [signer], null));
        // Stessa firma, ma la busta non porta il certificato del firmatario.
        var withoutCert = CmsSignedData.ReplaceCertificatesAndCrls(withCert, null, null, null);

        var s = Assert.Single(SignatureReader.Read(new CmsSignedData(withoutCert.GetEncoded()), 2));
        Assert.Equal(SignatureIntegrity.NotCheckable, s.Integrity);
        Assert.Equal(2, s.EnvelopeLevel);
        Assert.Null(s.SignerName);
        Assert.Null(s.TaxCode);
        Assert.Null(s.CertificateValidTo);
    }

    [Fact]
    public void Read_OtherSerialNumberFormats_AreKeptOrStripped()
    {
        var it = TestPki.CreateCert(cn: "A", serial: "IT:RSSMRA80A01H501U");
        var other = TestPki.CreateCert(cn: "B", serial: "PASDE-123456");
        var signatures = SignatureReader.Read(
            new CmsSignedData(TestPki.CreateSignedCms("x"u8.ToArray(), [it, other], null)), 1);
        Assert.Equal(["RSSMRA80A01H501U", "PASDE-123456"], signatures.Select(s => s.TaxCode));
    }

    [Fact]
    public void Extract_FillsSignaturesWithEnvelopeLevel()
    {
        var signer = TestPki.CreateCert(cn: "ROSSI MARIO");
        var result = P7m.CmsExtractor.Extract(TestPki.CreateSignedCms(Pdf, [signer], null), "a.pdf.p7m", envelopeLevel: 3);
        var s = Assert.Single(result.Signatures);
        Assert.Equal(3, s.EnvelopeLevel);
        Assert.Equal(SignatureIntegrity.Intact, s.Integrity);
    }

    [Fact]
    public void OpenDocument_SignedZip_DocumentsInheritEnvelopeSignatures()
    {
        var outer = TestPki.CreateCert(cn: "ROSSI MARIO");
        var inner = TestPki.CreateCert(cn: "BIANCHI LAURA");
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var s = zip.CreateEntry("semplice.pdf").Open())
            {
                s.Write(Pdf);
            }
            using (var s = zip.CreateEntry("firmato.pdf.p7m").Open())
            {
                s.Write(TestPki.CreateSignedCms(Pdf, [inner], null));
            }
        }

        var docs = new DocumentService().Open(
            TestPki.CreateSignedCms(ms.ToArray(), [outer], null), "pacchetto.zip.p7m");

        Assert.Equal(2, docs.Count);
        var plain = docs.Single(d => d.DisplayName == "semplice.pdf");
        var signed = docs.Single(d => d.DisplayName == "firmato.pdf");
        Assert.Equal(["ROSSI MARIO"], plain.Signatures.Select(s => s.SignerName));
        // Il livello conta le buste, non gli archivi: lo ZIP in mezzo non è una busta.
        Assert.Equal([(1, "ROSSI MARIO"), (2, "BIANCHI LAURA")],
            signed.Signatures.Select(s => (s.EnvelopeLevel, s.SignerName)));
    }

    [Fact]
    public void OpenDocument_UnsignedFile_HasNoSignatures()
    {
        var doc = Assert.Single(new DocumentService().Open(Pdf, "a.pdf"));
        Assert.Empty(doc.Signatures);
    }
}
