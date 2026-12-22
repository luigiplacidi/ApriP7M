using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.Cms;
using Org.BouncyCastle.Asn1.Nist;
using Org.BouncyCastle.Asn1.Pkcs;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Asn1.X509.Qualified;
using Org.BouncyCastle.Cms;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Operators;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Tsp;
using Org.BouncyCastle.Utilities.Collections;
using Org.BouncyCastle.X509;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Piccola "infrastruttura di firma" per i test: certificati e buste CMS creati
/// al volo con BouncyCastle, così nessun test dipende da file reali con dati
/// personali né da file ignorati da git (test-corpus/generated).
/// </summary>
internal static class TestPki
{
    // Numeri di serie crescenti: due certificati creati nello stesso test hanno
    // un ordine prevedibile anche dentro un SET DER (che si ordina per byte).
    private static long _serial = 1000;

    /// <summary>
    /// Certificato firmato con la sua stessa chiave (RSA 2048, SHA-256) con il
    /// soggetto di un firmatario italiano tipico. <paramref name="qualified"/>:
    /// null = nessuna estensione QCStatements; true = con QcCompliance;
    /// false = estensione presente ma senza QcCompliance.
    /// </summary>
    public static (X509Certificate Cert, AsymmetricKeyParameter Key) CreateCert(
        string cn,
        string? given = null,
        string? surname = null,
        string? serial = null,
        string issuerOrg = "Ente di prova",
        DateTime? from = null,
        DateTime? to = null,
        bool? qualified = null,
        bool timeStamping = false)
    {
        var keyGen = new RsaKeyPairGenerator();
        keyGen.Init(new KeyGenerationParameters(new SecureRandom(), 2048));
        var keyPair = keyGen.GenerateKeyPair();

        // Liste ordinate invece di una stringa "CN=…, O=…": i nomi con
        // apostrofi o virgole non vanno interpretati.
        var subjectOids = new List<DerObjectIdentifier> { X509Name.C };
        var subjectValues = new List<string> { "IT" };
        if (given is not null) { subjectOids.Add(X509Name.GivenName); subjectValues.Add(given); }
        if (surname is not null) { subjectOids.Add(X509Name.Surname); subjectValues.Add(surname); }
        if (serial is not null) { subjectOids.Add(X509Name.SerialNumber); subjectValues.Add(serial); }
        subjectOids.Add(X509Name.CN);
        subjectValues.Add(cn);

        var issuer = new X509Name(
            new List<DerObjectIdentifier> { X509Name.C, X509Name.O, X509Name.CN },
            new List<string> { "IT", issuerOrg, issuerOrg + " CA" });

        var certGen = new X509V3CertificateGenerator();
        certGen.SetSerialNumber(BigInteger.ValueOf(Interlocked.Increment(ref _serial)));
        certGen.SetIssuerDN(issuer);
        certGen.SetSubjectDN(new X509Name(subjectOids, subjectValues));
        certGen.SetNotBefore(from ?? DateTime.UtcNow.AddDays(-1));
        certGen.SetNotAfter(to ?? DateTime.UtcNow.AddYears(1));
        certGen.SetPublicKey(keyPair.Public);

        if (qualified is not null)
        {
            var statement = qualified.Value
                ? new QCStatement(EtsiQCObjectIdentifiers.IdEtsiQcsQcCompliance)
                : new QCStatement(EtsiQCObjectIdentifiers.IdEtsiQcsQcSscd);
            certGen.AddExtension(X509Extensions.QCStatements, false, new DerSequence(statement));
        }

        if (timeStamping)
        {
            // Una TSA deve avere solo l'uso esteso timeStamping, critico (RFC 3161).
            certGen.AddExtension(X509Extensions.ExtendedKeyUsage, true,
                new ExtendedKeyUsage(KeyPurposeID.id_kp_timeStamping));
        }

        var cert = certGen.Generate(new Asn1SignatureFactory("SHA256WITHRSA", keyPair.Private));
        return (cert, keyPair.Private);
    }

    /// <summary>
    /// Busta CMS (come un .p7m) che contiene <paramref name="content"/>, firmata
    /// da tutti i <paramref name="signers"/> nell'ordine dato. Con
    /// <paramref name="signingTime"/> null la busta NON ha l'attributo
    /// signingTime (BouncyCastle lo metterebbe da solo con l'ora attuale).
    /// </summary>
    public static byte[] CreateSignedCms(
        byte[] content,
        (X509Certificate Cert, AsymmetricKeyParameter Key)[] signers,
        DateTime? signingTime,
        bool encapsulate = true)
    {
        var generator = new CmsSignedDataGenerator();
        var certificates = new List<X509Certificate>();
        foreach (var (cert, key) in signers)
        {
            generator.AddSignerInfoGenerator(
                new SignerInfoGeneratorBuilder()
                    .WithSignedAttributeGenerator(new SigningTimeAttributes(signingTime))
                    .Build(new Asn1SignatureFactory("SHA256WITHRSA", key), cert));
            certificates.Add(cert);
        }

        generator.AddCertificates(CollectionUtilities.CreateStore(certificates));
        // encapsulate: false = firma "separata" (detached): il documento non è nella busta.
        return generator.Generate(new CmsProcessableByteArray(content), encapsulate).GetEncoded();
    }

    /// <summary>
    /// Cambia un byte del documento dentro la busta lasciando il DER valido:
    /// il file si apre ancora, ma la firma non corrisponde più al contenuto.
    /// </summary>
    public static byte[] Tamper(byte[] cms)
    {
        using var ms = new MemoryStream();
        new CmsSignedData(cms).SignedContent.Write(ms);
        return FlipLastByteOf(cms, ms.ToArray());
    }

    /// <summary>
    /// Copia di <paramref name="cms"/> con l'ultimo byte della prima occorrenza
    /// di <paramref name="part"/> cambiato di un bit (per alterare, per esempio,
    /// il valore della firma o la data firmata senza rompere il DER).
    /// </summary>
    public static byte[] FlipLastByteOf(byte[] cms, byte[] part)
    {
        var copy = (byte[])cms.Clone();
        var at = copy.AsSpan().IndexOf(part);
        if (at < 0 || part.Length == 0)
        {
            throw new InvalidOperationException("Parte non trovata nella busta.");
        }

        copy[at + part.Length - 1] ^= 0x01;
        return copy;
    }

    /// <summary>
    /// Autorità di marcatura temporale di prova: certificato autofirmato con
    /// l'uso esteso timeStamping (critico), come chiede RFC 3161.
    /// </summary>
    public static (X509Certificate Cert, AsymmetricKeyParameter Key) CreateTsa(string cn = "TSA di Prova")
        => CreateCert(cn, issuerOrg: "Ente di prova", timeStamping: true);

    /// <summary>
    /// Risposta RFC 3161 (TimeStampResp, il file .tsr) della TSA per
    /// <paramref name="content"/> (impronta SHA-256), con la data indicata.
    /// </summary>
    public static byte[] CreateTimeStampReply(
        (X509Certificate Cert, AsymmetricKeyParameter Key) tsa, byte[] content, DateTime genTime,
        bool includeCertificate = true)
    {
        var digest = DigestUtilities.CalculateDigest("SHA-256", content);
        // certReq: la TSA mette il suo certificato nella marca (così fanno i programmi di firma).
        var requestGenerator = new TimeStampRequestGenerator();
        requestGenerator.SetCertReq(includeCertificate);
        var request = requestGenerator.Generate(TspAlgorithms.Sha256, digest);

        var signerInfo = new SignerInfoGeneratorBuilder()
            .Build(new Asn1SignatureFactory("SHA256WITHRSA", tsa.Key), tsa.Cert);
        var tokenGenerator = new TimeStampTokenGenerator(
            signerInfo, Asn1DigestFactory.Get(NistObjectIdentifiers.IdSha256),
            new DerObjectIdentifier("1.2.3.4.1"), isIssuerSerialIncluded: true);
        tokenGenerator.SetCertificates(CollectionUtilities.CreateStore(new List<X509Certificate> { tsa.Cert }));

        var serial = BigInteger.ValueOf(Interlocked.Increment(ref _serial));
        var response = new TimeStampResponseGenerator(tokenGenerator, TspAlgorithms.Allowed)
            .Generate(request, serial, DateTime.SpecifyKind(genTime, DateTimeKind.Utc));
        return response.GetEncoded();
    }

    /// <summary>La sola marca (TimeStampToken, un ContentInfo firmato dalla TSA).</summary>
    public static byte[] CreateTimeStampToken(
        (X509Certificate Cert, AsymmetricKeyParameter Key) tsa, byte[] content, DateTime genTime,
        bool includeCertificate = true)
        => new TimeStampResponse(CreateTimeStampReply(tsa, content, genTime, includeCertificate)).TimeStampToken.GetEncoded();

    /// <summary>
    /// File .tsd (RFC 5544): ContentInfo{ id-ct-timestampedData, TimeStampedData{
    /// version 1, content, temporalEvidence [0] { TimeStampAndCRL{ token } } } }.
    /// Il modulo ASN.1 di RFC 5544 usa tag impliciti.
    /// </summary>
    public static byte[] CreateTsd(byte[] content, params byte[][] tokens)
        => CreateTsdWith(content, tokens);

    /// <summary>
    /// Come <see cref="CreateTsd"/>, con le varianti che si trovano in giro:
    /// <paramref name="metaData"/> (MetaData, va prima del contenuto),
    /// <paramref name="explicitEvidence"/> ([0] EXPLICIT invece che implicito),
    /// <paramref name="evidenceTag"/> 1 o 2 (EvidenceRecord / altra evidenza, non RFC 3161).
    /// </summary>
    public static byte[] CreateTsdWith(
        byte[] content, byte[][] tokens, Asn1Sequence? metaData = null,
        bool explicitEvidence = false, int evidenceTag = 0)
    {
        var evidence = new Asn1EncodableVector();
        foreach (var token in tokens)
        {
            evidence.Add(new DerSequence(Asn1Object.FromByteArray(token)));
        }

        var fields = new Asn1EncodableVector(new DerInteger(1));
        if (metaData is not null)
        {
            fields.Add(metaData);
        }

        fields.Add(new DerOctetString(content));
        fields.Add(evidenceTag == 0
            ? new DerTaggedObject(explicitEvidence, 0, new DerSequence(evidence))
            : new DerTaggedObject(false, evidenceTag, new DerSequence(new DerInteger(1))));
        return new DerSequence(
            new DerObjectIdentifier("1.2.840.113549.1.9.16.1.31"),
            new DerTaggedObject(true, 0, new DerSequence(fields))).GetEncoded();
    }

    /// <summary>
    /// CAdES-T: aggiunge alla prima firma della busta l'attributo non firmato
    /// signatureTimeStampToken (1.2.840.113549.1.9.16.2.14), una marca sui byte
    /// del valore della firma (o su <paramref name="stampedOverride"/>, per
    /// provare una marca che non corrisponde).
    /// </summary>
    public static byte[] AddSignatureTimeStamp(
        byte[] cms, (X509Certificate Cert, AsymmetricKeyParameter Key) tsa, DateTime genTime,
        byte[]? stampedOverride = null)
    {
        var signedData = new CmsSignedData(cms);
        var signers = signedData.GetSignerInfos().GetSigners().ToList();
        var first = signers[0];
        var token = CreateTimeStampToken(tsa, stampedOverride ?? first.GetSignature(), genTime);
        var attribute = new Org.BouncyCastle.Asn1.Cms.Attribute(
            PkcsObjectIdentifiers.IdAASignatureTimeStampToken, new DerSet(Asn1Object.FromByteArray(token)));
        signers[0] = SignerInformation.ReplaceUnsignedAttributes(
            first, new Org.BouncyCastle.Asn1.Cms.AttributeTable(new Asn1EncodableVector(attribute)));
        return CmsSignedData.ReplaceSigners(signedData, new SignerInformationStore(signers)).GetEncoded();
    }

    /// <summary>
    /// File .m7m: messaggio MIME multipart/mixed con il .p7m e la risposta
    /// della TSA (.tsr), entrambi in base64.
    /// </summary>
    public static byte[] CreateM7m(byte[] p7m, byte[] tsr, string boundary = "----=_Part_0_123456.789")
    {
        static string B64(byte[] data) => Convert.ToBase64String(data, Base64FormattingOptions.InsertLineBreaks);
        var text =
            "MIME-Version: 1.0\r\n" +
            "Content-Type: multipart/mixed;\r\n\tboundary=\"" + boundary + "\"\r\n" +
            "\r\n" +
            "This is a multi-part message in MIME format.\r\n" +
            "--" + boundary + "\r\n" +
            "Content-Type: application/pkcs7-mime; smime-type=signed-data; name=\"x.p7m\"\r\n" +
            "Content-Transfer-Encoding: base64\r\n" +
            "Content-Disposition: attachment; filename=\"x.p7m\"\r\n" +
            "\r\n" +
            B64(p7m) + "\r\n" +
            "--" + boundary + "\r\n" +
            "Content-Type: application/timestamp-reply; name=\"x.tsr\"\r\n" +
            "Content-Transfer-Encoding: base64\r\n" +
            "Content-Disposition: attachment; filename=\"x.tsr\"\r\n" +
            "\r\n" +
            B64(tsr) + "\r\n" +
            "--" + boundary + "--\r\n";
        return System.Text.Encoding.ASCII.GetBytes(text);
    }

    /// <summary>
    /// Attributi firmati standard (tipo di contenuto, impronta) più, solo se
    /// richiesto, la data della firma.
    /// </summary>
    private sealed class SigningTimeAttributes(DateTime? signingTime) : CmsAttributeTableGenerator
    {
        public Org.BouncyCastle.Asn1.Cms.AttributeTable GetAttributes(IDictionary<CmsAttributeTableParameter, object> parameters)
        {
            var initial = signingTime is null
                ? null
                : new Org.BouncyCastle.Asn1.Cms.AttributeTable(new Asn1EncodableVector(
                    new Org.BouncyCastle.Asn1.Cms.Attribute(CmsAttributes.SigningTime,
                        new DerSet(new Org.BouncyCastle.Asn1.Cms.Time(signingTime.Value)))));
            var table = new DefaultSignedAttributeTableGenerator(initial).GetAttributes(parameters);
            return signingTime is null ? table.Remove(CmsAttributes.SigningTime) : table;
        }
    }
}
