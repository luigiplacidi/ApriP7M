using System.IO.Compression;
using System.Text;
using ApriP7M.Core.Containers;
using ApriP7M.Core.Detection;
using ApriP7M.Core.Signatures;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// File con marca temporale: .tsd (RFC 5544) e .m7m (MIME con .p7m e .tsr),
/// tutti generati al volo con una TSA di prova.
/// </summary>
public class TimestampTests
{
    private const string CorruptMessage = "Questo file con marca temporale non si legge: potrebbe essere danneggiato.";
    private static readonly DateTime StampTime = new(2026, 6, 23, 8, 36, 0, DateTimeKind.Utc);

    // Una TSA e un .p7m per tutta la classe: generare chiavi RSA costa.
    private static readonly Lazy<(Org.BouncyCastle.X509.X509Certificate Cert, Org.BouncyCastle.Crypto.AsymmetricKeyParameter Key)> Tsa =
        new(() => TestPki.CreateTsa("TSA di Prova"));
    private static readonly Lazy<byte[]> P7m =
        new(() => TestPki.CreateSignedCms("doc"u8.ToArray(), [TestPki.CreateCert(cn: "ROSSI MARIO")], null));

    [Fact]
    public void Tsd_ExtractsContentAndTimestamp()
    {
        var p7m = TestPki.CreateSignedCms("doc"u8.ToArray(), [TestPki.CreateCert(cn: "ROSSI MARIO")], null);
        var tsa = TestPki.CreateTsa("TSA di Prova");
        var tsd = TestPki.CreateTsd(p7m, TestPki.CreateTimeStampToken(tsa, p7m, new DateTime(2026, 6, 23, 8, 36, 0, DateTimeKind.Utc)));
        var r = TsdExtractor.Extract(tsd, "contratto.pdf.p7m.tsd");
        Assert.Equal(p7m, r.Content);
        Assert.Equal("contratto.pdf.p7m", r.InnerFileName);
        var t = Assert.Single(r.Timestamps);
        Assert.Equal(new DateTime(2026, 6, 23, 8, 36, 0, DateTimeKind.Utc), t.Time);
        Assert.Equal(DateTimeKind.Utc, t.Time!.Value.Kind);
        Assert.Equal("TSA di Prova", t.Authority);
        Assert.True(t.MatchesContent);
    }

    [Fact]
    public void M7m_ExtractsP7mAndTimestamp()
    {
        var m7m = TestPki.CreateM7m(P7m.Value, TestPki.CreateTimeStampReply(Tsa.Value, P7m.Value, StampTime));
        var r = M7mExtractor.Extract(m7m, "contratto.pdf.p7m.m7m");
        Assert.Equal(P7m.Value, r.Content);
        Assert.Equal("contratto.pdf.p7m", r.InnerFileName);
        var t = Assert.Single(r.Timestamps);
        Assert.Equal(StampTime, t.Time);
        Assert.Equal("TSA di Prova", t.Authority);
        Assert.True(t.MatchesContent);
    }

    [Fact]
    public void M7m_WithBareTokenInsteadOfReply_IsReadToo()
    {
        // Alcuni programmi mettono nel .m7m la sola marca invece della risposta intera.
        var m7m = TestPki.CreateM7m(P7m.Value, TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime));
        var t = Assert.Single(M7mExtractor.Extract(m7m, "atto.m7m").Timestamps);
        Assert.Equal(StampTime, t.Time);
        Assert.True(t.MatchesContent);
    }

    [Fact]
    public void M7m_WithLfOnlyLinesAndLeadingBlankLine_IsRead()
    {
        var crlf = TestPki.CreateM7m(P7m.Value, TestPki.CreateTimeStampReply(Tsa.Value, P7m.Value, StampTime));
        var lf = Encoding.ASCII.GetBytes("\n" + Encoding.ASCII.GetString(crlf).Replace("\r\n", "\n"));
        var r = M7mExtractor.Extract(lf, "atto.m7m");
        Assert.Equal(P7m.Value, r.Content);
        Assert.True(Assert.Single(r.Timestamps).MatchesContent);
    }

    [Fact]
    public void Timestamp_OnOtherContent_DoesNotMatch()
    {
        var token = TestPki.CreateTimeStampToken(Tsa.Value, "altro documento"u8.ToArray(), StampTime);
        var t = TimestampReader.Read(token, P7m.Value);
        Assert.False(t.MatchesContent);
        Assert.Equal(StampTime, t.Time);

        var tsd = TestPki.CreateTsd(P7m.Value, token);
        Assert.False(Assert.Single(TsdExtractor.Extract(tsd, "a.p7m.tsd").Timestamps).MatchesContent);
    }

    [Fact]
    public void Timestamp_WithAlteredSignature_DoesNotMatch()
    {
        // L'impronta è giusta ma la firma della TSA è stata toccata: la marca non vale.
        var token = TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime);
        var signature = new Org.BouncyCastle.Cms.CmsSignedData(token).GetSignerInfos().GetSigners().First().GetSignature();
        var altered = TestPki.FlipLastByteOf(token, signature);
        Assert.False(TimestampReader.Read(altered, P7m.Value).MatchesContent);
    }

    [Fact]
    public void Timestamp_WithoutTsaCertificate_IsNotCheckable_UnlessTheImprintDiffers()
    {
        // Senza il certificato della TSA la firma della marca non si controlla:
        // l'impronta giusta da sola non basta a dire "corrisponde".
        var token = TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime, includeCertificate: false);
        var t = TimestampReader.Read(token, P7m.Value);
        Assert.Equal(StampTime, t.Time);
        Assert.Null(t.Authority);
        Assert.Null(t.MatchesContent);
        Assert.False(TimestampReader.Read(token, "altro"u8.ToArray()).MatchesContent);
    }

    [Fact]
    public void Tsd_WithRenewedTimestamp_ChecksEachOnThePreviousOne()
    {
        // RFC 5544: la seconda marca copre la codifica DER del primo TimeStampAndCRL.
        var first = TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime);
        var firstElement = new Org.BouncyCastle.Asn1.DerSequence(Org.BouncyCastle.Asn1.Asn1Object.FromByteArray(first))
            .GetEncoded(Org.BouncyCastle.Asn1.Asn1Encodable.Der);
        var renewal = TestPki.CreateTimeStampToken(Tsa.Value, firstElement, StampTime.AddYears(5));
        var r = TsdExtractor.Extract(TestPki.CreateTsd(P7m.Value, first, renewal), "a.p7m.tsd");
        Assert.Equal([true, true], r.Timestamps.Select(t => t.MatchesContent));
        Assert.Equal([StampTime, StampTime.AddYears(5)], r.Timestamps.Select(t => t.Time!.Value));
    }

    [Fact]
    public void Tsd_InBase64_IsRead()
    {
        var tsd = TestPki.CreateTsd(P7m.Value, TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime));
        var base64 = Encoding.ASCII.GetBytes(Convert.ToBase64String(tsd, Base64FormattingOptions.InsertLineBreaks));
        var r = TsdExtractor.Extract(base64, "a.p7m.tsd");
        Assert.Equal(P7m.Value, r.Content);
        Assert.True(Assert.Single(r.Timestamps).MatchesContent);
    }

    [Fact]
    public void M7m_WithGenericPartHeaders_IsRecognisedFromTheBytes()
    {
        var m7m = Encoding.ASCII.GetString(
                TestPki.CreateM7m(P7m.Value, TestPki.CreateTimeStampReply(Tsa.Value, P7m.Value, StampTime)))
            .Replace("application/pkcs7-mime; smime-type=signed-data; name=\"x.p7m\"", "application/octet-stream")
            .Replace("application/timestamp-reply; name=\"x.tsr\"", "application/octet-stream")
            .Replace("filename=\"x.p7m\"", "filename=\"parte1\"")
            .Replace("filename=\"x.tsr\"", "filename=\"parte2\"");
        var r = M7mExtractor.Extract(Encoding.ASCII.GetBytes(m7m), "atto.m7m");
        Assert.Equal(P7m.Value, r.Content);
        Assert.True(Assert.Single(r.Timestamps).MatchesContent);
    }

    [Fact]
    public void TimestampReader_NeverThrows_OnGarbage()
    {
        var t = TimestampReader.Read([1, 2, 3, 4], P7m.Value);
        Assert.Equal(new TimestampInfo(null, null, null), t);
        Assert.Equal(new TimestampInfo(null, null, null), TimestampReader.Read([], []));
    }

    [Fact]
    public void Detector_RecognisesTsdByBytes_AndM7mByExtensionOnly()
    {
        var tsd = TestPki.CreateTsd(P7m.Value, TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime));
        Assert.Equal(FileKind.Tsd, FileTypeDetector.Detect(tsd, "x.bin"));
        Assert.Equal(FileKind.Tsd, FileTypeDetector.Detect(tsd, "x.tsd"));
        Assert.Equal(FileKind.Tsd, FileTypeDetector.Detect([1, 2, 3], "x.TSD"));

        Assert.Equal(FileKind.M7m, FileTypeDetector.Detect("MIME-Version: 1.0\r\n"u8, "x.m7m"));
        Assert.Equal(FileKind.M7m, FileTypeDetector.Detect([1, 2, 3], "atto.M7M"));
        // Un messaggio MIME qualsiasi (un'email) non è un .m7m.
        Assert.Equal(FileKind.Unknown, FileTypeDetector.Detect("MIME-Version: 1.0\r\n"u8, "x.bin"));
        Assert.Equal(FileKind.Unknown, FileTypeDetector.Detect("Content-Type: multipart/mixed\r\n"u8, "posta.eml"));
    }

    [Fact]
    public void Detector_NeverMixesP7mAndTsd()
    {
        var tsd = TestPki.CreateTsd(P7m.Value, TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime));
        // Il .tsd contiene un .p7m: l'OID della firma compare nei primi byte, ma è un .tsd.
        Assert.Equal(FileKind.Tsd, FileTypeDetector.Detect(tsd, "x.p7m"));
        // Un .p7m resta un .p7m, anche con il nome sbagliato.
        Assert.Equal(FileKind.P7m, FileTypeDetector.Detect(P7m.Value, "x.tsd"));
        Assert.Equal(FileKind.P7m, FileTypeDetector.Detect(P7m.Value, "x.m7m"));
        Assert.Equal(FileKind.P7m, FileTypeDetector.Detect(P7m.Value, "x.bin"));
    }

    [Fact]
    public void DocumentService_OpensTsd_WithSignaturesAndTimestamps()
    {
        var tsd = TestPki.CreateTsd(P7m.Value, TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime));
        var doc = Assert.Single(new DocumentService().Open(tsd, "contratto.pdf.p7m.tsd"));
        Assert.Equal("contratto.pdf", doc.DisplayName);
        Assert.Equal("doc"u8.ToArray(), doc.OriginalContent);
        Assert.Equal("ROSSI MARIO", Assert.Single(doc.Signatures).SignerName);
        var t = Assert.Single(doc.Timestamps);
        Assert.Equal(StampTime, t.Time);
        Assert.True(t.MatchesContent);
    }

    [Fact]
    public void DocumentService_OpensM7mFromDisk_WithSignaturesAndTimestamps()
    {
        var m7m = TestPki.CreateM7m(P7m.Value, TestPki.CreateTimeStampReply(Tsa.Value, P7m.Value, StampTime));
        var path = Path.Combine(Path.GetTempPath(), "aprip7m-test-" + Guid.NewGuid().ToString("N") + ".pdf.p7m.m7m");
        File.WriteAllBytes(path, m7m);
        try
        {
            var doc = Assert.Single(new DocumentService().Open(path));
            Assert.Single(doc.Signatures);
            Assert.True(Assert.Single(doc.Timestamps).MatchesContent);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void DocumentService_TsdOfPlainPdf_HasTimestampButNoSignatures()
    {
        var pdf = "%PDF-1.4 prova"u8.ToArray();
        var tsd = TestPki.CreateTsd(pdf, TestPki.CreateTimeStampToken(Tsa.Value, pdf, StampTime));
        var doc = Assert.Single(new DocumentService().Open(tsd, "verbale.pdf.tsd"));
        Assert.Equal(FileKind.Pdf, doc.Kind);
        Assert.Equal("verbale.pdf", doc.DisplayName);
        Assert.Empty(doc.Signatures);
        Assert.True(Assert.Single(doc.Timestamps).MatchesContent);
    }

    [Fact]
    public void DocumentService_TsdInsideZip_IsOpened()
    {
        var tsd = TestPki.CreateTsd(P7m.Value, TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime));
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        using (var s = zip.CreateEntry("contratto.pdf.p7m.tsd").Open())
        {
            s.Write(tsd);
        }

        var doc = Assert.Single(new DocumentService().Open(ms.ToArray(), "archivio.zip"));
        Assert.Single(doc.Signatures);
        Assert.Single(doc.Timestamps);
    }

    [Fact]
    public void PlainP7m_HasNoTimestamps()
        => Assert.Empty(Assert.Single(new DocumentService().Open(P7m.Value, "a.pdf.p7m")).Timestamps);

    [Fact]
    public void CorruptTsd_GivesClearError()
    {
        var random = new byte[512];
        new Random(42).NextBytes(random);
        random[0] = 0x01; // mai una SEQUENCE DER: non deve sembrare un .p7m
        var ex = Assert.Throws<ApriP7MException>(() => new DocumentService().Open(random, "contratto.pdf.p7m.tsd"));
        Assert.Equal(CorruptMessage, ex.Message);
        Assert.Equal(ErrorCode.TimestampedFileUnreadable, ex.Code);
    }

    [Fact]
    public void CorruptM7m_GivesClearError()
    {
        var ex = Assert.Throws<ApriP7MException>(() =>
            new DocumentService().Open("MIME-Version: 1.0\r\nContent-Type: text/plain\r\n\r\nciao"u8.ToArray(), "atto.m7m"));
        Assert.Equal(CorruptMessage, ex.Message);
        Assert.Equal(ErrorCode.TimestampedFileUnreadable, ex.Code);

        // Boundary dichiarato ma mai presente: nessuna parte da leggere.
        var noParts = "MIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=abc\r\n\r\nniente"u8.ToArray();
        Assert.Equal(CorruptMessage,
            Assert.Throws<ApriP7MException>(() => M7mExtractor.Extract(noParts, "atto.m7m")).Message);

        // Una nota di testo e la marca, senza il documento firmato.
        var onlyStamp = Encoding.ASCII.GetString(
                TestPki.CreateM7m("solo una nota"u8.ToArray(), TestPki.CreateTimeStampReply(Tsa.Value, P7m.Value, StampTime)))
            .Replace("application/pkcs7-mime; smime-type=signed-data; name=\"x.p7m\"", "text/plain")
            .Replace("filename=\"x.p7m\"", "filename=\"nota.txt\"");
        Assert.Equal(CorruptMessage,
            Assert.Throws<ApriP7MException>(() => M7mExtractor.Extract(Encoding.ASCII.GetBytes(onlyStamp), "atto.m7m")).Message);
    }

    // --- Fix round 1 -------------------------------------------------------

    [Fact]
    public void SignedEmail_P7mWithMimeContent_OpensAsBefore()
    {
        // smime.p7m / messaggio.eml.p7m: dentro c'è un messaggio MIME, non un .m7m.
        var mail = "Content-Type: text/plain; charset=utf-8\r\n\r\nciao"u8.ToArray();
        var p7m = TestPki.CreateSignedCms(mail, [TestPki.CreateCert(cn: "ROSSI MARIO")], null);
        foreach (var name in new[] { "smime.p7m", "messaggio.eml.p7m" })
        {
            var doc = Assert.Single(new DocumentService().Open(p7m, name));
            Assert.Equal(mail, doc.OriginalContent);
            Assert.Equal("ROSSI MARIO", Assert.Single(doc.Signatures).SignerName);
            Assert.Empty(doc.Timestamps);
        }
    }

    [Fact]
    public void PlainEml_IsUnsupportedAsBefore()
    {
        var ex = Assert.Throws<ApriP7MException>(() =>
            new DocumentService().Open("MIME-Version: 1.0\r\nContent-Type: text/plain\r\n\r\nciao"u8.ToArray(), "posta.eml"));
        Assert.Equal(ErrorCode.UnsupportedFormat, ex.Code);
    }

    [Fact]
    public void M7m_PartNamedP7mButHoldingTheStamp_IsTheStamp()
    {
        // Intestazioni sbagliate: la marca dichiarata come pkcs7-mime "x.p7m"
        // e il documento come generico. Conta cosa c'è dentro.
        var m7m = Encoding.ASCII.GetString(
                TestPki.CreateM7m(TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime), P7m.Value))
            .Replace("application/timestamp-reply; name=\"x.tsr\"", "application/octet-stream")
            .Replace("filename=\"x.tsr\"", "filename=\"documento\"");
        var r = M7mExtractor.Extract(Encoding.ASCII.GetBytes(m7m), "atto.m7m");
        Assert.Equal(P7m.Value, r.Content);
        Assert.True(Assert.Single(r.Timestamps).MatchesContent);
    }

    [Fact]
    public void M7m_MediaTypeDecides_NotTheNameParameter()
    {
        // Il nome "timestamp.p7m" contiene "timestamp" ma il tipo è pkcs7-mime: è il documento.
        var m7m = Encoding.ASCII.GetString(
                TestPki.CreateM7m(P7m.Value, TestPki.CreateTimeStampReply(Tsa.Value, P7m.Value, StampTime)))
            .Replace("name=\"x.p7m\"", "name=\"timestamp.p7m\"");
        var r = M7mExtractor.Extract(Encoding.ASCII.GetBytes(m7m), "atto.m7m");
        Assert.Equal(P7m.Value, r.Content);
        Assert.Single(r.Timestamps);
    }

    [Fact]
    public void M7m_DelimiterMustBeWholeLine_AndLastPartMayEndAtEof()
    {
        const string boundary = "----=_Part_0_123456.789";
        var text = Encoding.ASCII.GetString(
            TestPki.CreateM7m(P7m.Value, TestPki.CreateTimeStampReply(Tsa.Value, P7m.Value, StampTime), boundary));
        // Una riga che comincia con il delimitatore ma continua non divide le parti.
        text = text.Replace("This is a multi-part message in MIME format.", "--" + boundary + "XYZ falso");
        // Manca il delimitatore finale: l'ultima parte arriva fino alla fine del file.
        text = text.Replace("--" + boundary + "--\r\n", "");
        var r = M7mExtractor.Extract(Encoding.ASCII.GetBytes(text), "atto.m7m");
        Assert.Equal(P7m.Value, r.Content);
        Assert.True(Assert.Single(r.Timestamps).MatchesContent);
    }

    [Fact]
    public void M7m_HugeHeaders_AreRejectedQuickly()
    {
        var sb = new StringBuilder("MIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=abc\r\nX-Lungo: a");
        for (var i = 0; i < 200_000; i++)
        {
            sb.Append("\r\n a");
        }

        var ex = Assert.Throws<ApriP7MException>(() => M7mExtractor.Extract(Encoding.ASCII.GetBytes(sb.ToString()), "atto.m7m"));
        Assert.Equal(CorruptMessage, ex.Message);
    }

    [Fact]
    public void Tsd_HashProtectedMetaData_IsCoveredByTheStamp()
    {
        var metaData = new Org.BouncyCastle.Asn1.DerSequence(
            Org.BouncyCastle.Asn1.DerBoolean.True, new Org.BouncyCastle.Asn1.DerUtf8String("contratto.pdf.p7m"));
        byte[] stamped = [.. metaData.GetEncoded(Org.BouncyCastle.Asn1.Asn1Encodable.Der), .. P7m.Value];
        var good = TestPki.CreateTsdWith(P7m.Value, [TestPki.CreateTimeStampToken(Tsa.Value, stamped, StampTime)], metaData);
        Assert.True(Assert.Single(TsdExtractor.Extract(good, "a.tsd").Timestamps).MatchesContent);

        // Marca solo sul documento ma metadati protetti: non corrisponde.
        var bad = TestPki.CreateTsdWith(P7m.Value, [TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime)], metaData);
        Assert.False(Assert.Single(TsdExtractor.Extract(bad, "a.tsd").Timestamps).MatchesContent);

        // hashProtected FALSE: conta solo il documento.
        var unprotected = new Org.BouncyCastle.Asn1.DerSequence(Org.BouncyCastle.Asn1.DerBoolean.False);
        var plain = TestPki.CreateTsdWith(P7m.Value, [TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime)], unprotected);
        Assert.True(Assert.Single(TsdExtractor.Extract(plain, "a.tsd").Timestamps).MatchesContent);
    }

    [Fact]
    public void Tsd_ExplicitEvidenceTag_IsReadToo()
    {
        var tsd = TestPki.CreateTsdWith(P7m.Value, [TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime)],
            explicitEvidence: true);
        var t = Assert.Single(TsdExtractor.Extract(tsd, "a.tsd").Timestamps);
        Assert.Equal(StampTime, t.Time);
        Assert.True(t.MatchesContent);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Tsd_WithOtherEvidence_OpensAndSaysTheStampCannotBeChecked(int evidenceTag)
    {
        var tsd = TestPki.CreateTsdWith(P7m.Value, [], evidenceTag: evidenceTag);
        var doc = Assert.Single(new DocumentService().Open(tsd, "contratto.pdf.p7m.tsd"));
        Assert.Equal(new TimestampInfo(null, null, null), Assert.Single(doc.Timestamps));
        var s = SignatureSummary.Describe(doc.Signatures, doc.Timestamps)!;
        Assert.EndsWith("La marca temporale non si può controllare.", s.Text);
        Assert.Equal(SignatureTone.Info, s.Tone);
    }

    [Fact]
    public void TsdAndP7mLoop_StopsAtTheNestingLimit()
    {
        var signer = TestPki.CreateCert(cn: "ROSSI MARIO");
        var token = TestPki.CreateTimeStampToken(Tsa.Value, "x"u8.ToArray(), StampTime);
        var bytes = "%PDF-1.4"u8.ToArray();
        for (var i = 0; i < 10; i++)
        {
            bytes = TestPki.CreateTsd(TestPki.CreateSignedCms(bytes, [signer], null), token);
        }

        var ex = Assert.Throws<ApriP7MException>(() => new DocumentService().Open(bytes, "a.pdf.p7m.tsd"));
        Assert.Contains("troppe volte", ex.Message);
    }

    [Fact]
    public void CadesT_SignatureTimestamp_IsShown()
    {
        var cades = TestPki.AddSignatureTimeStamp(P7m.Value, Tsa.Value, StampTime);
        var doc = Assert.Single(new DocumentService().Open(cades, "contratto.pdf.p7m"));
        Assert.Equal("ROSSI MARIO", Assert.Single(doc.Signatures).SignerName);
        var t = Assert.Single(doc.Timestamps);
        Assert.Equal(StampTime, t.Time);
        Assert.Equal("TSA di Prova", t.Authority);
        Assert.True(t.MatchesContent);
        Assert.Equal(SignatureIntegrity.Intact, doc.Signatures[0].Integrity);
    }

    [Fact]
    public void CadesT_StampOnOtherBytes_DoesNotMatch()
    {
        var cades = TestPki.AddSignatureTimeStamp(P7m.Value, Tsa.Value, StampTime, stampedOverride: "altro"u8.ToArray());
        Assert.False(Assert.Single(Assert.Single(new DocumentService().Open(cades, "a.pdf.p7m")).Timestamps).MatchesContent);
    }

    [Fact]
    public void CadesT_InsideTsd_KeepsBothStamps_OuterFirst()
    {
        var cades = TestPki.AddSignatureTimeStamp(P7m.Value, Tsa.Value, StampTime);
        var later = StampTime.AddDays(1);
        var tsd = TestPki.CreateTsd(cades, TestPki.CreateTimeStampToken(Tsa.Value, cades, later));
        var doc = Assert.Single(new DocumentService().Open(tsd, "a.pdf.p7m.tsd"));
        Assert.Equal([later, StampTime], doc.Timestamps.Select(t => t.Time!.Value));
    }

    [Fact]
    public void CadesT_GarbageAttribute_NeverBreaksOpening()
    {
        var signedData = new Org.BouncyCastle.Cms.CmsSignedData(P7m.Value);
        var signer = signedData.GetSignerInfos().GetSigners().First();
        var attribute = new Org.BouncyCastle.Asn1.Cms.Attribute(
            Org.BouncyCastle.Asn1.Pkcs.PkcsObjectIdentifiers.IdAASignatureTimeStampToken,
            new Org.BouncyCastle.Asn1.DerSet(new Org.BouncyCastle.Asn1.DerOctetString([1, 2, 3])));
        var replaced = Org.BouncyCastle.Cms.SignerInformation.ReplaceUnsignedAttributes(signer,
            new Org.BouncyCastle.Asn1.Cms.AttributeTable(new Org.BouncyCastle.Asn1.Asn1EncodableVector(attribute)));
        var cms = Org.BouncyCastle.Cms.CmsSignedData.ReplaceSigners(signedData,
            new Org.BouncyCastle.Cms.SignerInformationStore([replaced])).GetEncoded();
        var doc = Assert.Single(new DocumentService().Open(cms, "a.pdf.p7m"));
        Assert.Single(doc.Signatures);
        Assert.Equal(new TimestampInfo(null, null, null), Assert.Single(doc.Timestamps));
    }

    // --- Fix round 2 -------------------------------------------------------

    [Fact]
    public void Summary_DatedButNotCheckableStamp_IsInfo()
    {
        var notCheckable = new TimestampInfo(StampTime, null, null);
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI")], [notCheckable])!;
        Assert.Equal("Firmato da Mario Rossi. La firma corrisponde al documento. " +
            "Con marca temporale del 23/06/2026, ma non si può controllare se corrisponde al documento.", s.Text);
        Assert.Equal(SignatureTone.Info, s.Tone);

        var alone = SignatureSummary.Describe([], [notCheckable])!;
        Assert.Equal("Il documento ha una marca temporale del 23/06/2026, ma non si può controllare se corrisponde al documento.", alone.Text);
        Assert.Equal(SignatureTone.Info, alone.Tone);
    }

    [Fact]
    public void Summary_CheckedStampWins_OverADatedNotCheckableOne()
    {
        // La data detta è quella della marca controllata, anche se un'altra è più vecchia.
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI")],
            [new TimestampInfo(StampTime.AddDays(-30), null, null), new TimestampInfo(StampTime, "TSA di Prova", true)])!;
        Assert.EndsWith("Con data certa (marca temporale) del 23/06/2026.", s.Text);
        Assert.Equal(SignatureTone.Ok, s.Tone);
    }

    [Fact]
    public void DocumentService_StampWithoutTsaCertificate_IsInfo()
    {
        var token = TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime, includeCertificate: false);
        var doc = Assert.Single(new DocumentService().Open(TestPki.CreateTsd(P7m.Value, token), "a.pdf.p7m.tsd"));
        Assert.Null(Assert.Single(doc.Timestamps).MatchesContent);
        // Senza firme per isolare la frase della marca (il certificato di prova non è qualificato).
        var s = SignatureSummary.Describe([], doc.Timestamps)!;
        Assert.EndsWith("ma non si può controllare se corrisponde al documento.", s.Text);
        Assert.Equal(SignatureTone.Info, s.Tone);
    }

    [Fact]
    public void CadesT_ManyStampValues_AreCapped()
    {
        var token = Org.BouncyCastle.Asn1.Asn1Object.FromByteArray(
            TestPki.CreateTimeStampToken(Tsa.Value, "x"u8.ToArray(), StampTime));
        var values = new Org.BouncyCastle.Asn1.Asn1EncodableVector();
        for (var i = 0; i < 200; i++)
        {
            values.Add(token);
        }

        var signedData = new Org.BouncyCastle.Cms.CmsSignedData(P7m.Value);
        var signer = signedData.GetSignerInfos().GetSigners().First();
        var attribute = new Org.BouncyCastle.Asn1.Cms.Attribute(
            Org.BouncyCastle.Asn1.Pkcs.PkcsObjectIdentifiers.IdAASignatureTimeStampToken,
            new Org.BouncyCastle.Asn1.DerSet(values));
        var replaced = Org.BouncyCastle.Cms.SignerInformation.ReplaceUnsignedAttributes(signer,
            new Org.BouncyCastle.Asn1.Cms.AttributeTable(new Org.BouncyCastle.Asn1.Asn1EncodableVector(attribute)));
        var cms = Org.BouncyCastle.Cms.CmsSignedData.ReplaceSigners(signedData,
            new Org.BouncyCastle.Cms.SignerInformationStore([replaced]));

        Assert.Equal(SignatureReader.MaxTimestamps, SignatureReader.ReadTimestamps(cms).Count);
        Assert.Equal(20, SignatureReader.MaxTimestamps);
    }

    [Fact]
    public void Summary_AllStampsUnreadable_SaysSoWithInfo()
    {
        var withSigner = SignatureSummary.Describe([Sig("MARIO ROSSI")], [new TimestampInfo(null, null, null)])!;
        Assert.Equal("Firmato da Mario Rossi. La firma corrisponde al documento. La marca temporale non si può controllare.", withSigner.Text);
        Assert.Equal(SignatureTone.Info, withSigner.Tone);

        var alone = SignatureSummary.Describe([], [new TimestampInfo(null, null, null)])!;
        Assert.Equal("La marca temporale non si può controllare.", alone.Text);
        Assert.Equal(SignatureTone.Info, alone.Tone);
    }

    private static SignatureInfo Sig(string name, DateTime? time = null) =>
        new(1, name, null, "Firma Sicura Esempio S.p.A.",
            new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            time, SignatureIntegrity.Intact, true, time is null ? null : true);

    [Fact]
    public void Summary_AddsTimestampDate()
    {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI", StampTime)], [new TimestampInfo(StampTime, "TSA di Prova", true)])!;
        Assert.Equal("Firmato da Mario Rossi il 23/06/2026. La firma corrisponde al documento. Con data certa (marca temporale) del 23/06/2026.", s.Text);
        Assert.Equal(SignatureTone.Ok, s.Tone);
    }

    [Fact]
    public void Summary_TimestampDate_IsItalianDay()
        => Assert.EndsWith("Con data certa (marca temporale) del 24/06/2026.",
            SignatureSummary.Describe([Sig("MARIO ROSSI")],
                [new TimestampInfo(new DateTime(2026, 6, 23, 23, 30, 0, DateTimeKind.Utc), null, true)])!.Text);

    [Fact]
    public void Summary_TimestampNotMatching_IsError()
    {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI")], [new TimestampInfo(StampTime, "TSA di Prova", false)])!;
        Assert.Equal("Firmato da Mario Rossi. La firma corrisponde al documento. Attenzione: la marca temporale non corrisponde al documento. Non dipende da te né dal tuo PC: se è importante, chiedi a chi te l'ha mandato di inviartelo di nuovo.", s.Text);
        Assert.Equal(SignatureTone.Error, s.Tone);
    }

    [Fact]
    public void Summary_TimestampWithoutSignatures()
    {
        var ok = SignatureSummary.Describe([], [new TimestampInfo(StampTime, "TSA di Prova", true)])!;
        Assert.Equal("Il documento ha una data certa (marca temporale) del 23/06/2026.", ok.Text);
        Assert.Equal(SignatureTone.Ok, ok.Tone);

        var bad = SignatureSummary.Describe([], [new TimestampInfo(StampTime, null, false)])!;
        Assert.Equal("Attenzione: la marca temporale non corrisponde al documento. Non dipende da te né dal tuo PC: se è importante, chiedi a chi te l'ha mandato di inviartelo di nuovo.", bad.Text);
        Assert.Equal(SignatureTone.Error, bad.Tone);
    }

    [Fact]
    public void Summary_OneReadableStamp_WinsOverAnUnreadableOne()
        => Assert.EndsWith("Con data certa (marca temporale) del 23/06/2026.",
            SignatureSummary.Describe([Sig("MARIO ROSSI")],
                [new TimestampInfo(null, null, null), new TimestampInfo(StampTime, null, true)])!.Text);

    [Fact]
    public void Details_HaveTimestampBlock()
    {
        var blocks = SignatureSummary.Details([Sig("MARIO ROSSI")], [new TimestampInfo(StampTime, "TSA di Prova", true)]);
        Assert.Equal(["Firma", "Marca temporale"], blocks.Select(b => b.Title));
        Assert.Equal(
            [new DetailLine("Data e ora", "23/06/2026 10:36"), new DetailLine("Rilasciata da", "TSA di Prova"),
             new DetailLine("Corrisponde al documento", "Sì", DetailMark.Ok)],
            blocks[1].Lines);
    }

    [Fact]
    public void Details_TimestampValues_NoAndUnknown()
    {
        var blocks = SignatureSummary.Details([],
            [new TimestampInfo(StampTime, null, false), new TimestampInfo(null, null, null)]);
        Assert.Equal(["Marca temporale 1", "Marca temporale 2"], blocks.Select(b => b.Title));
        Assert.Equal([new DetailLine("Data e ora", "23/06/2026 10:36"), new DetailLine("Corrisponde al documento", "No", DetailMark.Error)], blocks[0].Lines);
        Assert.Equal([new DetailLine("Corrisponde al documento", "Non verificabile", DetailMark.Info)], blocks[1].Lines);
    }

    [Fact]
    public void TruncatedTsd_GivesClearError()
    {
        var tsd = TestPki.CreateTsd(P7m.Value, TestPki.CreateTimeStampToken(Tsa.Value, P7m.Value, StampTime));
        var ex = Assert.Throws<ApriP7MException>(() => TsdExtractor.Extract(tsd[..(tsd.Length / 2)], "a.tsd"));
        Assert.Equal(CorruptMessage, ex.Message);
    }

    [Theory]
    [InlineData("contratto.pdf.p7m.tsd")]
    [InlineData("contratto.pdf.p7m.m7m")]
    [InlineData("contratto.pdf.m7m")]
    public void BatchPdfName_DropsTimestampExtensions(string original)
        => Assert.Equal("contratto.pdf", ApriP7M.Core.Batch.InvoiceFileNaming.FromOriginalName(original));

    [Fact]
    public void GenericLabel_ForDiagnostics()
    {
        Assert.Equal("TSD", FileTypeDetector.ToGenericLabel(FileKind.Tsd));
        Assert.Equal("M7M", FileTypeDetector.ToGenericLabel(FileKind.M7m));
    }
}
