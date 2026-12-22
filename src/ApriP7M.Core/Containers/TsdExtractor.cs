using ApriP7M.Core.P7m;
using ApriP7M.Core.Signatures;
using Org.BouncyCastle.Asn1;

namespace ApriP7M.Core.Containers;

/// <summary>
/// Apre un file .tsd (RFC 5544, TimeStampedData): il documento è scritto
/// dentro il file, seguito da una o più marche temporali.
/// <code>
/// ContentInfo { id-ct-timestampedData,
///   TimeStampedData { version, dataUri?, metaData?, content?,
///     temporalEvidence [0] { TimeStampAndCRL { timeStamp, crl? } ... } } }
/// </code>
/// La prima marca copre il documento (e i metadati se "hashProtected"); le
/// successive, se ci sono, rinnovano la precedente.
/// </summary>
public static class TsdExtractor
{
    private const string TimeStampedDataOid = "1.2.840.113549.1.9.16.1.31";

    // Un .tsd vero ha poche marche (una, più qualche rinnovo).
    private const int MaxTimestamps = 20;

    public static StampedContent Extract(byte[] tsd, string fileName)
    {
        if (tsd is null || tsd.Length == 0)
        {
            throw StampedContent.Empty();
        }

        try
        {
            return Read(CmsExtractor.NormalizeToDer(tsd), fileName);
        }
        catch (ApriP7MException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw StampedContent.Unreadable(ex);
        }
    }

    private static StampedContent Read(byte[] der, string fileName)
    {
        var contentInfo = Asn1Sequence.GetInstance(Asn1Object.FromByteArray(der));
        if (contentInfo.Count < 2
            || DerObjectIdentifier.GetInstance(contentInfo[0]).Id != TimeStampedDataOid)
        {
            throw StampedContent.Unreadable();
        }

        var timeStampedData = Asn1Sequence.GetInstance(Asn1TaggedObject.GetInstance(contentInfo[1]), true);

        // version, poi i campi facoltativi: si riconoscono dal tipo.
        DerInteger.GetInstance(timeStampedData[0]);
        Asn1Sequence? metaData = null;
        byte[]? content = null;
        Asn1TaggedObject? evidence = null;
        for (var i = 1; i < timeStampedData.Count; i++)
        {
            switch (timeStampedData[i])
            {
                case Asn1Sequence sequence:
                    metaData = sequence;
                    break;
                case Asn1OctetString octets:
                    content = octets.GetOctets();
                    break;
                case Asn1TaggedObject tagged:
                    evidence = tagged;
                    break;
            }
        }

        if (content is null || content.Length == 0)
        {
            // Il documento sta altrove (dataUri): nel file c'è solo la marca.
            throw new ApriP7MException(ErrorCode.CmsHasNoContent,
                "Questo file con marca temporale non contiene il documento: non è possibile aprirlo.",
                StampedContent.Stage);
        }

        var timestamps = new List<TimestampInfo>();
        if (evidence is { TagNo: 0 })
        {
            byte[]? previous = null;
            foreach (var (token, element) in TimeStampsOf(evidence))
            {
                if (timestamps.Count == MaxTimestamps)
                {
                    break;
                }

                var stamped = previous ?? FirstStampedBytes(content, metaData);
                timestamps.Add(TimestampReader.Read(token, stamped));
                previous = element;
            }
        }

        if (timestamps.Count == 0)
        {
            // Evidenza di altro tipo ([1] EvidenceRecord, [2] altra) o vuota:
            // la marca c'è ma non si sa leggere. Lo si dice, non la si nasconde.
            timestamps.Add(new TimestampInfo(null, null, null));
        }

        return new StampedContent(content, StampedContent.StripExtension(fileName, ".tsd"), timestamps);
    }

    /// <summary>
    /// La prima marca copre il documento; con hashProtected anche i metadati
    /// (prima la loro codifica DER, poi il documento).
    /// </summary>
    private static byte[] FirstStampedBytes(byte[] content, Asn1Sequence? metaData)
    {
        if (metaData is null || metaData.Count == 0
            || metaData[0] is not DerBoolean { IsTrue: true })
        {
            return content;
        }

        return [.. metaData.GetEncoded(Asn1Encodable.Der), .. content];
    }

    /// <summary>
    /// Le marche dell'evidenza [0], ognuna con la codifica DER del suo
    /// TimeStampAndCRL (che la marca successiva copre). Accetta sia il tag
    /// implicito di RFC 5544 sia quello esplicito, che qualche programma usa.
    /// </summary>
    private static IEnumerable<(byte[] Token, byte[] Element)> TimeStampsOf(Asn1TaggedObject evidence)
    {
        var list = Asn1Sequence.GetInstance(evidence, false);
        if (list.Count == 1 && list[0] is Asn1Sequence only && only.Count > 0
            && only[0] is Asn1Sequence inner && inner.Count > 0 && inner[0] is Asn1Sequence)
        {
            // [0] EXPLICIT SEQUENCE OF TimeStampAndCRL.
            list = only;
        }

        foreach (var item in list)
        {
            var element = Asn1Sequence.GetInstance(item);
            if (element.Count == 0)
            {
                continue;
            }

            // TimeStampAndCRL { timeStamp ContentInfo, crl? }; per tolleranza
            // anche la marca da sola, senza il contenitore.
            var token = element[0] is DerObjectIdentifier ? element : element[0];
            yield return (token.ToAsn1Object().GetEncoded(), element.GetEncoded(Asn1Encodable.Der));
        }
    }
}
