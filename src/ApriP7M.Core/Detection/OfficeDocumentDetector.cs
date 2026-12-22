using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace ApriP7M.Core.Detection;

/// <summary>
/// Riconosce dai byte i documenti da ufficio che dentro sono ZIP: Word, Excel,
/// PowerPoint (Office Open XML: c'è la voce "[Content_Types].xml") e
/// LibreOffice (OpenDocument: la prima voce è "mimetype"). Non sono archivi di
/// fatture da aprire voce per voce: un "contratto.p7m" firmato con dentro un
/// Word va salvato com'è, con l'estensione giusta, anche se il nome non la dice.
/// Legge solo l'elenco delle voci (e i pochi byte di "mimetype"), senza
/// decomprimere altro; niente eccezioni verso il chiamante.
/// </summary>
public static class OfficeDocumentDetector
{
    private static readonly byte[] ZipMagic = { 0x50, 0x4B, 0x03, 0x04 };

    // "mimetype" di OpenDocument è una riga corta: oltre questo non è lui.
    private const int MaxMimetypeLength = 128;

    // Un documento da ufficio ha qualche decina o centinaio di voci: oltre
    // questo numero non lo è, e non si legge nemmeno l'elenco (come il budget
    // degli ZIP: niente lavoro sproporzionato su archivi enormi o costruiti ad arte).
    private const int MaxEntries = 2000;

    // Fine dell'archivio (End Of Central Directory): firma e dimensione minima.
    private const uint EndOfCentralDirectorySignature = 0x06054B50;
    private const int EndOfCentralDirectoryLength = 22;
    private const int MaxCommentLength = 0xFFFF;

    private const string OpenDocumentPrefix = "application/vnd.oasis.opendocument.";

    // Tipo OpenDocument → estensione.
    private static readonly Dictionary<string, string> OpenDocumentExtensions = new(StringComparer.Ordinal)
    {
        ["text"] = "odt",
        ["text-template"] = "ott",
        ["spreadsheet"] = "ods",
        ["spreadsheet-template"] = "ots",
        ["presentation"] = "odp",
        ["presentation-template"] = "otp",
        ["graphics"] = "odg",
        ["graphics-template"] = "otg",
        ["formula"] = "odf",
        ["chart"] = "odc",
        ["database"] = "odb",
        ["image"] = "odi"
    };

    // Cartella della parte principale di Office Open XML → estensione.
    private static readonly (string Folder, string Extension)[] OoxmlFolders =
    [
        ("word/", "docx"),
        ("xl/", "xlsx"),
        ("ppt/", "pptx"),
        ("visio/", "vsdx")
    ];

    /// <summary>
    /// true se <paramref name="content"/> è un documento da ufficio (anche di
    /// tipo non riconosciuto: allora <paramref name="extension"/> è vuota e
    /// l'estensione la dice il nome). Serve il contenuto intero: l'elenco delle
    /// voci di uno ZIP sta in fondo.
    /// </summary>
    public static bool TryGetExtension(byte[] content, out string extension)
    {
        ArgumentNullException.ThrowIfNull(content);

        extension = string.Empty;
        if (!LooksLikeSmallZip(content))
        {
            return false;
        }

        // Nessuna copia: lo ZIP si legge direttamente dai byte del chiamante.
        return TryRead(new MemoryStream(content, writable: false), out extension);
    }

    /// <summary>
    /// Come <see cref="TryGetExtension(byte[], out string)"/> per un pezzo di
    /// byte (per esempio l'intestazione di un file): qui una copia serve.
    /// </summary>
    public static bool TryGetExtension(ReadOnlySpan<byte> content, out string extension)
    {
        extension = string.Empty;
        return LooksLikeSmallZip(content) && TryRead(new MemoryStream(content.ToArray(), writable: false), out extension);
    }

    /// <summary>
    /// Inizia come uno ZIP e dichiara al massimo <see cref="MaxEntries"/>
    /// voci: il numero si legge in fondo all'archivio, prima di aprirlo.
    /// </summary>
    private static bool LooksLikeSmallZip(ReadOnlySpan<byte> content)
    {
        if (content.Length < ZipMagic.Length + EndOfCentralDirectoryLength
            || !content[..ZipMagic.Length].SequenceEqual(ZipMagic))
        {
            return false;
        }

        // La fine dell'archivio sta negli ultimi 22 byte, più l'eventuale commento.
        var lowest = Math.Max(0, content.Length - EndOfCentralDirectoryLength - MaxCommentLength);
        for (var at = content.Length - EndOfCentralDirectoryLength; at >= lowest; at--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(content.Slice(at, 4)) == EndOfCentralDirectorySignature)
            {
                // Voci in totale (2 byte, little endian); 0xFFFF = formato ZIP64, enorme.
                var total = content[at + 10] | (content[at + 11] << 8);
                return total <= MaxEntries;
            }
        }

        return false;
    }

    private static bool TryRead(Stream stream, out string extension)
    {
        extension = string.Empty;
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            var entries = archive.Entries;

            // OpenDocument: la prima voce è "mimetype", con il tipo del documento.
            if (entries.Count > 0 && entries[0].FullName == "mimetype" && entries[0].Length is > 0 and <= MaxMimetypeLength)
            {
                var mimetype = ReadSmallText(entries[0]);
                if (mimetype.StartsWith(OpenDocumentPrefix, StringComparison.Ordinal))
                {
                    extension = OpenDocumentExtensions.GetValueOrDefault(mimetype[OpenDocumentPrefix.Length..], string.Empty);
                    return true;
                }
            }

            // Office Open XML: c'è sempre "[Content_Types].xml"; la cartella
            // della parte principale dice se è Word, Excel o PowerPoint.
            if (entries.Any(e => e.FullName == "[Content_Types].xml"))
            {
                foreach (var (folder, ext) in OoxmlFolders)
                {
                    if (entries.Any(e => e.FullName.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
                    {
                        extension = ext;
                        break;
                    }
                }

                return true;
            }
        }
        catch (Exception)
        {
            // Non è uno ZIP leggibile: lo decide chi lo apre, come sempre.
        }

        return false;
    }

    private static string ReadSmallText(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        var buffer = new byte[MaxMimetypeLength];
        var read = 0;
        int n;
        while (read < buffer.Length && (n = stream.Read(buffer, read, buffer.Length - read)) > 0)
        {
            read += n;
        }

        return Encoding.ASCII.GetString(buffer, 0, read).Trim();
    }
}
