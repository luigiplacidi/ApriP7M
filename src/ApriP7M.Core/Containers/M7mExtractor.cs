using System.Text;
using ApriP7M.Core.Detection;
using ApriP7M.Core.P7m;
using ApriP7M.Core.Signatures;
using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Tsp;

namespace ApriP7M.Core.Containers;

/// <summary>
/// Apre un file .m7m: un messaggio MIME "multipart/mixed" con due parti, il
/// documento firmato (.p7m) e la risposta della TSA (.tsr) che marca i byte
/// di quel .p7m. Parser minimo: intestazioni, boundary, parti in base64 (o
/// binarie); niente rete, niente allegati annidati.
/// </summary>
public static class M7mExtractor
{
    private const string TstInfoOid = "1.2.840.113549.1.9.16.1.4";

    // Un .m7m vero ha due parti: oltre questo numero il file non è un .m7m.
    private const int MaxParts = 50;

    public static StampedContent Extract(byte[] m7m, string fileName)
    {
        if (m7m is null || m7m.Length == 0)
        {
            throw StampedContent.Empty();
        }

        try
        {
            return Read(m7m, fileName);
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

    private static StampedContent Read(byte[] m7m, string fileName)
    {
        byte[]? document = null;
        var stamps = new List<byte[]>();
        var unclassified = new List<byte[]>();

        foreach (var part in Parts(m7m))
        {
            switch (Classify(part))
            {
                // Una marca è anch'essa una busta firmata: qualche programma la
                // dichiara come pkcs7-mime. Conta cosa c'è dentro.
                case PartKind.Document when document is null && !IsTimestamp(part.Body):
                    document = part.Body;
                    break;
                case PartKind.Timestamp:
                    stamps.Add(part.Body);
                    break;
                default:
                    unclassified.Add(part.Body);
                    break;
            }
        }

        // Intestazioni poco chiare (es. application/octet-stream senza nome):
        // si guarda dentro. Una marca è anch'essa una busta firmata, ma con
        // dentro le informazioni della marca (TSTInfo).
        foreach (var body in unclassified)
        {
            if (IsTimestamp(body))
            {
                stamps.Add(body);
            }
            else if (document is null && FileTypeDetector.Detect(body, "") == FileKind.P7m)
            {
                document = body;
            }
        }

        if (document is null)
        {
            throw StampedContent.Unreadable();
        }

        var timestamps = stamps.Select(stamp => TokenOf(stamp) is { } token
                ? TimestampReader.Read(token, document)
                : new TimestampInfo(null, null, null))
            .ToList();
        return new StampedContent(document, StampedContent.StripExtension(fileName, ".m7m"), timestamps);
    }

    private enum PartKind { Unknown, Document, Timestamp }

    private sealed record MimePart(IReadOnlyDictionary<string, string> Headers, byte[] Body)
    {
        public string Header(string name) => Headers.TryGetValue(name, out var value) ? value : "";
    }

    /// <summary>
    /// Prima il tipo (solo "tipo/sottotipo", senza i parametri come name=),
    /// poi l'estensione del nome della parte.
    /// </summary>
    private static PartKind Classify(MimePart part)
    {
        var contentType = part.Header("content-type");
        var semicolon = contentType.IndexOf(';');
        var mediaType = (semicolon < 0 ? contentType : contentType[..semicolon]).Trim().ToLowerInvariant();
        if (mediaType.Contains("timestamp"))
        {
            return PartKind.Timestamp;
        }

        if (mediaType.Contains("pkcs7-mime"))
        {
            return PartKind.Document;
        }

        var name = (Parameter(part.Header("content-disposition"), "filename")
                    ?? Parameter(contentType, "name")
                    ?? "").Trim().ToLowerInvariant();
        if (name.EndsWith(".tsr") || name.EndsWith(".tst"))
        {
            return PartKind.Timestamp;
        }

        return name.EndsWith(".p7m") ? PartKind.Document : PartKind.Unknown;
    }

    /// <summary>
    /// La marca dentro la parte: una risposta della TSA (TimeStampResp, il
    /// solito .tsr) o, in qualche programma, la sola marca (TimeStampToken).
    /// Null se la TSA ha rifiutato la richiesta e la risposta non ha marca.
    /// </summary>
    private static byte[]? TokenOf(byte[] stamp)
    {
        try
        {
            var sequence = Asn1Sequence.GetInstance(Asn1Object.FromByteArray(CmsExtractor.NormalizeToDer(stamp)));
            if (sequence.Count > 0 && sequence[0] is Asn1Sequence)
            {
                // TimeStampResp { status PKIStatusInfo, timeStampToken? }.
                return new TimeStampResponse(sequence.GetEncoded()).TimeStampToken?.GetEncoded();
            }

            return sequence.GetEncoded();
        }
        catch (Exception)
        {
            // Illeggibile: TimestampReader dirà "non verificabile".
            return stamp;
        }
    }

    private static bool IsTimestamp(byte[] body)
    {
        try
        {
            var token = TokenOf(body);
            return token is not null
                && new Org.BouncyCastle.Cms.CmsSignedData(token).SignedContentType.Id == TstInfoOid;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // --- MIME minimo ---------------------------------------------------------

    private static IEnumerable<MimePart> Parts(byte[] message)
    {
        var (headers, bodyStart) = ReadHeaders(message, skipLeadingBlankLines: true);
        var contentType = headers.TryGetValue("content-type", out var ct) ? ct : "";
        var boundary = Parameter(contentType, "boundary");
        if (!contentType.Contains("multipart", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(boundary))
        {
            throw StampedContent.Unreadable();
        }

        var delimiter = Encoding.ASCII.GetBytes("--" + boundary);
        var span = message.AsSpan();
        var positions = new List<int>();
        var from = bodyStart;
        while (from < span.Length && positions.Count <= MaxParts)
        {
            var found = span[from..].IndexOf(delimiter);
            if (found < 0)
            {
                break;
            }

            var at = from + found;
            from = at + delimiter.Length;
            if (IsDelimiterLine(span, at, delimiter.Length))
            {
                positions.Add(at);
            }
        }

        var parts = new List<MimePart>();
        for (var i = 0; i < positions.Count; i++)
        {
            var afterDelimiter = positions[i] + delimiter.Length;
            if (span[afterDelimiter..].StartsWith("--"u8))
            {
                break; // delimitatore finale
            }

            var lineEnd = span[afterDelimiter..].IndexOf((byte)'\n');
            if (lineEnd < 0)
            {
                break;
            }

            var partStart = afterDelimiter + lineEnd + 1;
            // La parte finisce prima dell'a capo che precede il delimitatore
            // successivo; se il delimitatore finale manca, alla fine del file.
            var partEnd = i + 1 < positions.Count ? positions[i + 1] : span.Length;
            if (partEnd > partStart && span[partEnd - 1] == (byte)'\n')
            {
                partEnd--;
            }

            if (partEnd > partStart && span[partEnd - 1] == (byte)'\r')
            {
                partEnd--;
            }

            if (partEnd <= partStart)
            {
                continue;
            }

            var part = message[partStart..partEnd];
            var (partHeaders, partBodyStart) = ReadHeaders(part, skipLeadingBlankLines: false);
            parts.Add(new MimePart(partHeaders, Decode(partHeaders, part[partBodyStart..])));
        }

        return parts;
    }

    /// <summary>
    /// "--boundary" vale come delimitatore solo se occupa l'inizio di una riga
    /// ed è seguito da "--", da spazi o dalla fine della riga (o del file).
    /// </summary>
    private static bool IsDelimiterLine(ReadOnlySpan<byte> data, int at, int length)
    {
        if (at > 0 && data[at - 1] != (byte)'\n')
        {
            return false;
        }

        var next = at + length;
        return next >= data.Length
            || data[next] is (byte)'\r' or (byte)'\n' or (byte)' ' or (byte)'\t'
            || data[next..].StartsWith("--"u8);
    }

    // Intestazioni più lunghe di così non sono di un .m7m: file rovinato.
    private const int MaxHeaderBytes = 64 * 1024;

    /// <summary>
    /// Intestazioni "Nome: valore" fino alla prima riga vuota (le righe che
    /// iniziano con uno spazio continuano quella prima). Nomi in minuscolo.
    /// Per il messaggio intero si saltano le righe vuote iniziali; in una parte
    /// invece una riga vuota iniziale vuol dire "nessuna intestazione".
    /// </summary>
    private static (Dictionary<string, string> Headers, int BodyStart) ReadHeaders(byte[] data, bool skipLeadingBlankLines)
    {
        var headers = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        StringBuilder? last = null;
        var position = 0;
        while (position < data.Length)
        {
            if (position > MaxHeaderBytes)
            {
                throw StampedContent.Unreadable();
            }

            var newline = Array.IndexOf(data, (byte)'\n', position, Math.Min(data.Length - position, MaxHeaderBytes + 1));
            var end = newline < 0 ? Math.Min(data.Length, position + MaxHeaderBytes + 1) : newline;
            var line = Encoding.Latin1.GetString(data, position, end - position).TrimEnd('\r');
            position = newline < 0 ? end : newline + 1;

            if (line.Length == 0)
            {
                if (skipLeadingBlankLines && last is null)
                {
                    continue;
                }

                return (Finish(headers), position);
            }

            if (line[0] is ' ' or '\t')
            {
                last?.Append(' ').Append(line.Trim());
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                // Non è un'intestazione: niente intestazioni, solo contenuto.
                return ([], 0);
            }

            last = new StringBuilder(line[(colon + 1)..].Trim());
            headers[line[..colon].Trim().ToLowerInvariant()] = last;
        }

        return (Finish(headers), position);

        static Dictionary<string, string> Finish(Dictionary<string, StringBuilder> raw)
            => raw.ToDictionary(pair => pair.Key, pair => pair.Value.ToString(), StringComparer.Ordinal);
    }

    private static byte[] Decode(IReadOnlyDictionary<string, string> headers, byte[] body)
    {
        var encoding = headers.TryGetValue("content-transfer-encoding", out var value) ? value.Trim() : "";
        return encoding.Equals("base64", StringComparison.OrdinalIgnoreCase)
            ? Convert.FromBase64String(Encoding.Latin1.GetString(body)) // ignora spazi e a capo
            : body;
    }

    /// <summary>Valore di un parametro "nome=valore" o "nome="valore"" in un'intestazione.</summary>
    private static string? Parameter(string header, string name)
    {
        foreach (var piece in header.Split(';'))
        {
            var trimmed = piece.Trim();
            var equals = trimmed.IndexOf('=');
            if (equals <= 0 || !trimmed[..equals].Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = trimmed[(equals + 1)..].Trim();
            return value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
        }

        return null;
    }
}
