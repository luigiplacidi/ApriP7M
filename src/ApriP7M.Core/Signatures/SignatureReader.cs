using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.Cms;
using Org.BouncyCastle.Asn1.Pkcs;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Asn1.X509.Qualified;
using Org.BouncyCastle.Cms;
using Org.BouncyCastle.X509;
using Org.BouncyCastle.X509.Extension;

namespace ApriP7M.Core.Signatures;

/// <summary>
/// Legge le firme di una busta CMS (.p7m) usando solo quello che c'è nel file:
/// chi ha firmato, il codice fiscale, chi ha rilasciato il certificato, le date
/// e se la firma corrisponde ancora al contenuto. Nessuna connessione (niente
/// elenco AgID, niente revoca): non è una verifica con valore legale.
///
/// Non lancia mai eccezioni: un file con una firma strana si deve aprire lo
/// stesso, al massimo quella firma risulta "non controllabile".
/// </summary>
public static class SignatureReader
{
    private static readonly string[] TaxCodePrefixes = ["TINIT-", "IT:"];

    /// <summary>
    /// Quante firme di una busta si controllano davvero. Ogni controllo rilegge
    /// tutto il documento (fino a 250 MB): un file costruito ad arte con
    /// centinaia di firme bloccherebbe l'apertura per minuti. I documenti veri
    /// hanno una o due firme; oltre questo numero le firme si elencano con il
    /// nome ma risultano "non controllabili".
    /// </summary>
    public const int MaxVerifiedSigners = 20;

    /// <summary>
    /// Quante marche temporali sulle firme (CAdES-T) si leggono in una busta:
    /// i file veri ne hanno una per firma; un file costruito ad arte con
    /// centinaia di marche rallenterebbe l'apertura.
    /// </summary>
    public const int MaxTimestamps = 20;

    /// <summary>
    /// Una voce per ogni firmatario della busta, nell'ordine in cui compaiono nel file.
    /// </summary>
    /// <param name="envelopeLevel">Livello della busta: 1 = la più esterna.</param>
    public static IReadOnlyList<SignatureInfo> Read(CmsSignedData cms, int envelopeLevel)
    {
        IList<SignerInformation> signers;
        try
        {
            signers = cms.GetSignerInfos().GetSigners();
        }
        catch (Exception)
        {
            // Elenco dei firmatari illeggibile: il documento si apre comunque.
            return [];
        }

        // Il controllo ha senso solo se il documento è dentro la busta: con una
        // firma separata (detached) BouncyCastle confronterebbe l'impronta con
        // un contenuto assente e la firma sembrerebbe "rotta".
        var hasContent = Safe(() => cms.SignedContent is not null);

        // I certificati si leggono una volta sola per busta, non per firma.
        var certificates = new CertificateLookup(
            Safe(() => cms.GetCertificates().EnumerateMatches(null).ToList()) ?? []);

        var result = new List<SignatureInfo>(signers.Count);
        foreach (var signer in signers)
        {
            var verify = hasContent && result.Count < MaxVerifiedSigners;
            result.Add(ReadOne(certificates, signer, envelopeLevel, verify));
        }
        return result;
    }

    /// <summary>
    /// Marche temporali apposte sulle firme della busta (CAdES-T): l'attributo
    /// non firmato signatureTimeStampToken, una marca sui byte del valore della
    /// firma (RFC 5126). Al massimo <see cref="MaxVerifiedSigners"/> firme.
    /// Mai un'eccezione: una marca illeggibile ha i campi a null.
    /// </summary>
    public static IReadOnlyList<TimestampInfo> ReadTimestamps(CmsSignedData cms)
    {
        var result = new List<TimestampInfo>();
        IList<SignerInformation> signers;
        try
        {
            signers = cms.GetSignerInfos().GetSigners();
        }
        catch (Exception)
        {
            return result;
        }

        foreach (var signer in signers.Take(MaxVerifiedSigners))
        {
            if (result.Count >= MaxTimestamps)
            {
                break;
            }

            try
            {
                var attributes = signer.UnsignedAttributes?.GetAll(PkcsObjectIdentifiers.IdAASignatureTimeStampToken);
                if (attributes is null || attributes.Count == 0)
                {
                    continue;
                }

                var signature = signer.GetSignature();
                foreach (Org.BouncyCastle.Asn1.Cms.Attribute attribute in attributes)
                {
                    foreach (var value in attribute.AttrValues)
                    {
                        if (result.Count >= MaxTimestamps)
                        {
                            return result;
                        }

                        result.Add(TimestampReader.Read(value.ToAsn1Object().GetEncoded(), signature));
                    }
                }
            }
            catch (Exception)
            {
                result.Add(new TimestampInfo(null, null, null));
            }
        }

        return result;
    }

    private static SignatureInfo ReadOne(
        CertificateLookup certificates, SignerInformation signer, int envelopeLevel, bool verify)
    {
        try
        {
            var cert = Safe(() => certificates.Find(signer.SignerID));
            var signingTime = Safe(() => SigningTimeOf(signer));
            var validFrom = cert is null ? null : Safe<DateTime?>(() => ToUtc(cert.NotBefore));
            var validTo = cert is null ? null : Safe<DateTime?>(() => ToUtc(cert.NotAfter));

            bool? validAtSigning = signingTime is { } at && validFrom is { } from && validTo is { } to
                ? at >= from && at <= to
                : null;

            return new SignatureInfo(
                envelopeLevel,
                SignerName: cert is null ? null : Safe(() => SignerNameOf(cert.SubjectDN)),
                TaxCode: cert is null ? null : Safe(() => TaxCodeOf(cert.SubjectDN)),
                Issuer: cert is null ? null : Safe(() => First(cert.IssuerDN, X509Name.O) ?? First(cert.IssuerDN, X509Name.CN)),
                CertificateValidFrom: validFrom,
                CertificateValidTo: validTo,
                SigningTime: signingTime,
                Integrity: cert is null || !verify ? SignatureIntegrity.NotCheckable : IntegrityOf(signer, cert),
                IsQualified: cert is null ? null : Safe(() => IsQualifiedOf(cert)),
                CertificateValidAtSigning: validAtSigning,
                GivenName: cert is null ? null : Safe(() => BothNames(cert.SubjectDN) ? First(cert.SubjectDN, X509Name.GivenName) : null),
                Surname: cert is null ? null : Safe(() => BothNames(cert.SubjectDN) ? First(cert.SubjectDN, X509Name.Surname) : null));
        }
        catch (Exception)
        {
            return new SignatureInfo(envelopeLevel, null, null, null, null, null, null,
                SignatureIntegrity.NotCheckable, null, null);
        }
    }

    private static SignatureIntegrity IntegrityOf(SignerInformation signer, X509Certificate cert)
    {
        try
        {
            // Con la chiave pubblica e non con il certificato: Verify(cert) di
            // BouncyCastle rifiuta (con un'eccezione) i certificati scaduti alla
            // data della firma, ma la firma può corrispondere lo stesso al
            // documento. La scadenza si segnala a parte (CertificateValidAtSigning).
            return signer.Verify(cert.GetPublicKey()) ? SignatureIntegrity.Intact : SignatureIntegrity.Broken;
        }
        catch (Exception)
        {
            // BouncyCastle segnala con un'eccezione generica (CmsException)
            // anche il caso più importante: il contenuto non corrisponde più
            // all'impronta firmata. Si riconosce confrontando l'impronta appena
            // calcolata con quella dichiarata, senza dipendere dal testo
            // dell'errore. Ogni altro problema (algoritmo sconosciuto, chiave o
            // attributi illeggibili) rende la firma non controllabile.
            return ContentDigestMismatch(signer) ? SignatureIntegrity.Broken : SignatureIntegrity.NotCheckable;
        }
    }

    internal static bool ContentDigestMismatch(SignerInformation signer)
    {
        try
        {
            var declared = signer.SignedAttributes?[CmsAttributes.MessageDigest];
            if (declared is null || declared.AttrValues.Count != 1
                || declared.AttrValues[0] is not Asn1OctetString signedDigest)
            {
                return false;
            }

            // Calcolata da Verify prima del confronto; se non c'è, Verify si è
            // fermato prima e non si può dire nulla.
            var computed = signer.GetContentDigest();
            return computed is not null && !computed.AsSpan().SequenceEqual(signedDigest.GetOctets());
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static DateTime? SigningTimeOf(SignerInformation signer)
    {
        var attribute = signer.SignedAttributes?[CmsAttributes.SigningTime];
        if (attribute is null || attribute.AttrValues.Count == 0)
        {
            return null;
        }
        // Time del CMS (UTCTime o GeneralizedTime), da non confondere con Asn1.X509.Time.
        return ToUtc(Org.BouncyCastle.Asn1.Cms.Time.GetInstance(attribute.AttrValues[0]).ToDateTime());
    }

    private static bool BothNames(X509Name subject)
        => First(subject, X509Name.GivenName) is not null && First(subject, X509Name.Surname) is not null;

    private static string? SignerNameOf(X509Name subject)
    {
        // I certificati di firma italiani riportano nome e cognome separati;
        // il CN è spesso "COGNOME NOME" o contiene il codice fiscale.
        var given = First(subject, X509Name.GivenName);
        var surname = First(subject, X509Name.Surname);
        if (given is not null && surname is not null)
        {
            return given + " " + surname;
        }
        return First(subject, X509Name.CN) ?? given ?? surname;
    }

    private static string? TaxCodeOf(X509Name subject)
    {
        var serial = First(subject, X509Name.SerialNumber);
        if (serial is null)
        {
            return null;
        }

        foreach (var prefix in TaxCodePrefixes)
        {
            if (serial.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && serial.Length > prefix.Length)
            {
                return serial[prefix.Length..].Trim();
            }
        }
        return serial;
    }

    private static bool? IsQualifiedOf(X509Certificate cert)
    {
        var extension = cert.GetExtensionValue(X509Extensions.QCStatements);
        if (extension is null)
        {
            // Il certificato non dice nulla: "non indicato", non "no".
            return null;
        }

        var statements = Asn1Sequence.GetInstance(X509ExtensionUtilities.FromExtensionValue(extension));
        foreach (var item in statements)
        {
            if (QCStatement.GetInstance(item).StatementId.Equals(EtsiQCObjectIdentifiers.IdEtsiQcsQcCompliance))
            {
                return true;
            }
        }
        return false;
    }

    // BouncyCastle decodifica già UTF8String/BMPString: accenti e apostrofi
    // arrivano giusti. I valori che non sa leggere come testo (UniversalString,
    // tipi non stringa) li restituisce come "#" + esadecimale: per l'utente
    // sarebbero incomprensibili, quindi valgono come assenti. Un "#" vero
    // all'inizio del testo arriva invece come "\#".
    private static string? First(X509Name name, DerObjectIdentifier oid)
    {
        foreach (var raw in name.GetValueList(oid))
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith('#'))
            {
                continue;
            }

            var value = raw.StartsWith(@"\#", StringComparison.Ordinal) ? raw[1..] : raw;
            return value.Trim();
        }
        return null;
    }

    /// <summary>
    /// Cerca il certificato di ogni firmatario fra quelli della busta, con un
    /// limite al lavoro totale: una busta costruita ad arte con migliaia di
    /// firme e di certificati non deve far fare milioni di confronti. Oltre il
    /// limite il certificato risulta mancante (firma "non controllabile").
    /// </summary>
    private sealed class CertificateLookup(IReadOnlyList<X509Certificate> certificates)
    {
        // Per i file veri (poche firme, pochi certificati) non si arriva mai al limite.
        private const int MaxComparisons = 100_000;

        private int _comparisons;

        public X509Certificate? Find(SignerID signerId)
        {
            foreach (var certificate in certificates)
            {
                if (++_comparisons > MaxComparisons)
                {
                    return null;
                }
                if (signerId.Match(certificate))
                {
                    return certificate;
                }
            }
            return null;
        }
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => value.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        _ => value
    };

    // Un singolo dato illeggibile non deve far perdere gli altri della stessa firma.
    private static T? Safe<T>(Func<T?> read)
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return default;
        }
    }
}
