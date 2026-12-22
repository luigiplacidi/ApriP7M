using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Cms;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Tsp;
using Org.BouncyCastle.X509;

namespace ApriP7M.Core.Signatures;

/// <summary>
/// Legge una marca temporale (RFC 3161) usando solo quello che c'è nel file:
/// quando è stata apposta, chi l'ha rilasciata e se corrisponde ai byte
/// marcati. Nessuna connessione e nessun controllo della catena: non è una
/// verifica con valore legale.
///
/// Non lancia mai eccezioni: una marca illeggibile ha i campi a null.
/// </summary>
public static class TimestampReader
{
    /// <param name="timeStampToken">La marca: un ContentInfo firmato dalla TSA (TimeStampToken).</param>
    /// <param name="stampedContent">I byte che la marca dovrebbe coprire.</param>
    public static TimestampInfo Read(byte[] timeStampToken, byte[] stampedContent)
    {
        CmsSignedData cms;
        TimeStampToken token;
        try
        {
            cms = new CmsSignedData(timeStampToken);
            token = new TimeStampToken(cms);
        }
        catch (Exception)
        {
            return new TimestampInfo(null, null, null);
        }

        var info = Safe(() => token.TimeStampInfo);
        var time = info is null ? null : Safe<DateTime?>(() => ToUtc(info.GenTime));
        var certificate = Safe(() => FindTsaCertificate(token));
        var authority = Safe(() => AuthorityOf(certificate, info));
        return new TimestampInfo(time, authority, Safe(() => Matches(cms, info, certificate, stampedContent)));
    }

    /// <summary>
    /// true solo se l'impronta scritta nella marca è quella dei byte marcati e
    /// la firma della TSA, controllata con il suo certificato, è integra.
    /// false se l'impronta o la firma non corrispondono. null se non si può
    /// dire: certificato della TSA assente, algoritmo sconosciuto o altro
    /// problema che non è una differenza vera.
    /// </summary>
    private static bool? Matches(
        CmsSignedData cms, TimeStampTokenInfo? info, X509Certificate? certificate, byte[] stampedContent)
    {
        if (info is null)
        {
            return null;
        }

        byte[] digest;
        try
        {
            digest = DigestUtilities.CalculateDigest(info.MessageImprintAlgOid, stampedContent);
        }
        catch (Exception)
        {
            // Algoritmo d'impronta sconosciuto: non si può dire.
            return null;
        }

        if (!digest.AsSpan().SequenceEqual(info.GetMessageImprintDigest()))
        {
            return false;
        }

        if (certificate is null)
        {
            // Impronta giusta, ma senza certificato la firma della TSA (e quindi
            // la data) non si controlla.
            return null;
        }

        SignerInformation signer;
        try
        {
            signer = cms.GetSignerInfos().GetSigners().Single();
        }
        catch (Exception)
        {
            return null;
        }

        try
        {
            // Con la chiave pubblica, come per le firme (SignatureReader).
            return signer.Verify(certificate.GetPublicKey());
        }
        catch (Exception)
        {
            // Come per le firme: solo un'impronta del contenuto che non torna è
            // una differenza vera; il resto (algoritmo, chiave) non si può dire.
            return SignatureReader.ContentDigestMismatch(signer) ? false : null;
        }
    }

    private static X509Certificate? FindTsaCertificate(TimeStampToken token)
    {
        var certificates = token.GetCertificates().EnumerateMatches(null);
        foreach (var certificate in certificates)
        {
            if (token.SignerID.Match(certificate))
            {
                return certificate;
            }
        }

        return null;
    }

    /// <summary>
    /// Nome della TSA: CN (o, se manca, O) del suo certificato; altrimenti il
    /// nome che la marca dichiara nel campo "tsa".
    /// </summary>
    private static string? AuthorityOf(X509Certificate? certificate, TimeStampTokenInfo? info)
    {
        if (certificate is not null && NameOf(certificate.SubjectDN) is { } fromCertificate)
        {
            return fromCertificate;
        }

        return info?.Tsa is { TagNo: GeneralName.DirectoryName } tsa
            ? NameOf(X509Name.GetInstance(tsa.Name))
            : null;
    }

    private static string? NameOf(X509Name name)
    {
        foreach (var oid in new[] { X509Name.CN, X509Name.O })
        {
            var value = name.GetValueList(oid).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
            if (value is not null)
            {
                return value.Trim();
            }
        }

        return null;
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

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
