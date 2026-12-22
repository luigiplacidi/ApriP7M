using System.Text;

namespace ApriP7M.Core.Detection;

/// <summary>
/// Riconosce il tipo logico di un file in base a estensione e firma binaria
/// (magic bytes), senza fidarsi solo del nome. Non legge mai più del necessario.
/// </summary>
public static class FileTypeDetector
{
    // Magic bytes noti
    private static readonly byte[] PdfMagic = "%PDF"u8.ToArray();
    private static readonly byte[] ZipMagic = { 0x50, 0x4B, 0x03, 0x04 }; // PK..

    // Corpo dell'OID PKCS#7 signedData (1.2.840.113549.1.7.2): identifica un
    // contenitore CMS firmato indipendentemente dal nome del file. Serve a
    // riconoscere i .p7m annidati (doppia firma) o rinominati.
    private static readonly byte[] SignedDataOid =
        { 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x07, 0x02 };

    // Corpo dell'OID id-ct-timestampedData (1.2.840.113549.1.9.16.1.31) di
    // RFC 5544: il contenitore dei file .tsd (documento + marca temporale).
    private static readonly byte[] TimeStampedDataOid =
        { 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x09, 0x10, 0x01, 0x1F };

    /// <summary>
    /// Determina il <see cref="FileKind"/> da un percorso file.
    /// Legge solo un'intestazione limitata dal disco.
    /// </summary>
    public static FileKind Detect(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var header = ReadHeader(filePath, 4096);
        return Detect(header, Path.GetFileName(filePath));
    }

    /// <summary>
    /// Determina il <see cref="FileKind"/> da un buffer in memoria e da un nome
    /// (anche solo logico, es. una entry di uno ZIP).
    /// </summary>
    public static FileKind Detect(ReadOnlySpan<byte> header, string fileName)
        => Detect(header, fileName, whole: null);

    /// <summary>
    /// Come <see cref="Detect(ReadOnlySpan{byte}, string)"/> per un contenuto
    /// intero: per riconoscere i documenti da ufficio lo si legge senza copiarlo.
    /// </summary>
    public static FileKind Detect(byte[] content, string fileName)
        => Detect(content, fileName, whole: content);

    private static FileKind Detect(ReadOnlySpan<byte> header, string fileName, byte[]? whole)
    {
        var lower = fileName.ToLowerInvariant();

        // Il tipo scritto nei byte vale più del nome: un .tsd contiene di
        // solito un .p7m, quindi l'OID della firma compare anche nei suoi primi
        // byte. Si guarda il PRIMO OID del ContentInfo, che distingue i due.
        var contentType = ContentInfoType(header);
        if (contentType.SequenceEqual(TimeStampedDataOid))
        {
            return FileKind.Tsd;
        }

        // .p7m può essere .pdf.p7m, .xml.p7m o semplicemente .p7m. Riconosciamo
        // anche il contenitore CMS firmato dai byte, così i file firmati due
        // volte o rinominati vengono comunque srotolati fino al documento.
        if (contentType.SequenceEqual(SignedDataOid)
            || lower.EndsWith(".p7m") || LooksLikeCmsSignedData(header))
        {
            return FileKind.P7m;
        }

        if (lower.EndsWith(".tsd"))
        {
            return FileKind.Tsd;
        }

        // Solo dal nome: dentro un .p7m può esserci un messaggio MIME
        // qualsiasi (un'email firmata, smime.p7m) che non è un .m7m.
        if (lower.EndsWith(".m7m"))
        {
            return FileKind.M7m;
        }

        // Word, Excel, PowerPoint e i documenti di LibreOffice sono ZIP nei
        // byte, ma sono documenti, non archivi di fatture: un "contratto.docx.p7m"
        // aperto come archivio si sbriciolava nei suoi pezzi XML interni. Si
        // riconoscono dal contenuto (anche "contratto.p7m" o "contratto.docx (1).p7m");
        // il nome vale solo quando i byte sono uno ZIP ma non bastano a dirlo
        // (intestazione parziale). Un PDF o un XML veri restano PDF e XML anche
        // se si chiamano "contratto.docx": salvati come Word non si aprirebbero.
        if (StartsWith(header, ZipMagic)
            && (IsOfficeDocument(header, whole) || IsOfficeDocumentName(lower)))
        {
            return FileKind.Unknown;
        }

        if (StartsWith(header, ZipMagic) || lower.EndsWith(".zip"))
        {
            return FileKind.Zip;
        }

        if (StartsWith(header, PdfMagic) || lower.EndsWith(".pdf"))
        {
            return FileKind.Pdf;
        }

        if (lower.EndsWith(".xml") || LooksLikeXml(header))
        {
            return LooksLikeInvoice(header) ? FileKind.InvoiceXml : FileKind.Xml;
        }

        // Un .p7m senza estensione: euristica su DER SEQUENCE (0x30) — non
        // affidabile da sola, quindi resta Unknown e lascia decidere all'estrattore.
        return FileKind.Unknown;
    }

    /// <summary>
    /// Restituisce il tipo generico da inviare nella diagnostica anonima
    /// (mai il nome reale del file).
    /// </summary>
    public static string ToGenericLabel(FileKind kind) => kind switch
    {
        FileKind.P7m => "P7M",
        FileKind.Pdf => "PDF",
        FileKind.InvoiceXml => "XML_FATTURA",
        FileKind.Xml => "XML",
        FileKind.Zip => "ZIP",
        FileKind.Tsd => "TSD",
        FileKind.M7m => "M7M",
        _ => "SCONOSCIUTO"
    };

    private static byte[] ReadHeader(string filePath, int maxBytes)
    {
        using var stream = File.OpenRead(filePath);
        var length = (int)Math.Min(maxBytes, stream.Length);
        var buffer = new byte[length];
        var read = stream.Read(buffer, 0, length);
        return read == length ? buffer : buffer[..read];
    }

    // Formati da ufficio che sono ZIP dentro (Office Open XML, OpenDocument).
    private static readonly string[] OfficeExtensions =
    [
        ".docx", ".docm", ".dotx", ".dotm", ".xlsx", ".xlsm", ".xltx", ".xltm",
        ".pptx", ".pptm", ".ppsx", ".ppsm", ".potx", ".odt", ".ods", ".odp", ".odg"
    ];

    private static bool IsOfficeDocument(ReadOnlySpan<byte> header, byte[]? whole)
        => whole is not null
            ? OfficeDocumentDetector.TryGetExtension(whole, out _)
            : OfficeDocumentDetector.TryGetExtension(header, out _);

    private static bool IsOfficeDocumentName(string lowerName)
    {
        foreach (var extension in OfficeExtensions)
        {
            if (lowerName.EndsWith(extension, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool StartsWith(ReadOnlySpan<byte> data, ReadOnlySpan<byte> prefix)
        => data.Length >= prefix.Length && data[..prefix.Length].SequenceEqual(prefix);

    /// <summary>
    /// Riconosce un contenitore CMS/PKCS#7 SignedData (.p7m) dai byte: SEQUENCE
    /// DER iniziale (0x30) e presenza dell'OID signedData nell'intestazione.
    /// Non valida la firma: serve solo a instradare l'estrazione.
    /// </summary>
    private static bool LooksLikeCmsSignedData(ReadOnlySpan<byte> header)
    {
        // Un CMS DER inizia con SEQUENCE. Escludiamo subito gli altri formati.
        if (header.Length < 2 || header[0] != 0x30)
        {
            return false;
        }

        // L'OID signedData compare all'inizio del ContentInfo. Lo cerchiamo in
        // una finestra ristretta per evitare falsi positivi su file grandi.
        var window = header.Length < 64 ? header : header[..64];
        return IndexOf(window, SignedDataOid) >= 0;
    }

    /// <summary>
    /// Corpo del primo OID di un ContentInfo DER/BER (SEQUENCE { OID, ... }),
    /// cioè il tipo del contenitore; vuoto se i byte non hanno quella forma.
    /// </summary>
    private static ReadOnlySpan<byte> ContentInfoType(ReadOnlySpan<byte> header)
    {
        if (header.Length < 4 || header[0] != 0x30)
        {
            return [];
        }

        // Lunghezza della SEQUENCE: forma breve, lunga (0x81..0x84) o
        // indefinita (0x80, BER). Il valore non serve: conta dove finisce.
        var at = 2;
        var first = header[1];
        if (first > 0x80)
        {
            var count = first & 0x7F;
            if (count > 4)
            {
                return [];
            }

            at += count;
        }

        if (header.Length < at + 2 || header[at] != 0x06)
        {
            return [];
        }

        var oidLength = header[at + 1];
        if (oidLength is 0 or > 0x7F || header.Length < at + 2 + oidLength)
        {
            return [];
        }

        return header.Slice(at + 2, oidLength);
    }

    private static int IndexOf(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle)
    {
        if (needle.Length == 0 || haystack.Length < needle.Length)
        {
            return -1;
        }

        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            if (haystack.Slice(i, needle.Length).SequenceEqual(needle))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool LooksLikeXml(ReadOnlySpan<byte> header)
    {
        var text = DecodeStart(header, 256).TrimStart('﻿', ' ', '\r', '\n', '\t');
        return text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("<", StringComparison.Ordinal);
    }

    private static bool LooksLikeInvoice(ReadOnlySpan<byte> header)
    {
        var text = DecodeStart(header, 2048);
        // Elemento radice della FatturaPA, con o senza prefisso di namespace.
        return text.Contains("FatturaElettronica", StringComparison.OrdinalIgnoreCase);
    }

    private static string DecodeStart(ReadOnlySpan<byte> header, int max)
    {
        var len = Math.Min(max, header.Length);
        return Encoding.UTF8.GetString(header[..len]);
    }
}
