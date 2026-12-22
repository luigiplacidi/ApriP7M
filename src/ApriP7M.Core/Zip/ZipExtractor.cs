using System.IO.Compression;
using ApriP7M.Core.Detection;

namespace ApriP7M.Core.Zip;

/// <summary>
/// Estrae in memoria le voci rilevanti (XML, P7M, PDF, ZIP) da un archivio ZIP.
/// Protetto contro zip-slip / path traversal: i nomi delle entry vengono
/// normalizzati a solo file, mai usati come percorso di scrittura grezzo.
/// </summary>
public static class ZipExtractor
{
    private const string Stage = "Zip.ZipExtractor";

    // Limiti difensivi contro zip-bomb.
    private const long MaxTotalUncompressedBytes = 500L * 1024 * 1024; // 500 MB
    private const int MaxEntries = 2000;

    public static IReadOnlyList<ZipEntryResult> Extract(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new ApriP7MException(ErrorCode.FileNotFound,
                "L'archivio ZIP non esiste o non è più disponibile.", Stage);
        }

        using var stream = File.OpenRead(filePath);
        return Extract(stream);
    }

    public static IReadOnlyList<ZipEntryResult> Extract(Stream zipStream)
        => Extract(zipStream, new ZipBudget());

    /// <summary>
    /// Come <see cref="Extract(Stream)"/>, ma consuma un budget condiviso: gli
    /// ZIP dentro altri ZIP decomprimono tutti dallo stesso totale, così un
    /// archivio annidato non può moltiplicare i 500 MB a ogni livello.
    /// </summary>
    public static IReadOnlyList<ZipEntryResult> Extract(Stream zipStream, ZipBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);

        ZipArchive archive;
        try
        {
            archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (Exception ex)
        {
            throw new ApriP7MException(ErrorCode.ZipCorrupted,
                "L'archivio ZIP è danneggiato o non valido.", Stage, ex);
        }

        var results = new List<ZipEntryResult>();

        using (archive)
        {
            foreach (var entry in archive.Entries)
            {
                // Salta le cartelle.
                if (string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                if (++budget.Entries > MaxEntries)
                {
                    throw new ApriP7MException(ErrorCode.ZipCorrupted,
                        "L'archivio contiene troppi file: per sicurezza non viene aperto.", Stage);
                }

                // Protezione zip-slip: usiamo SOLO il nome del file, scartando
                // qualsiasi componente di percorso (../, percorsi assoluti, ecc.).
                var safeName = Path.GetFileName(entry.FullName);
                if (string.IsNullOrEmpty(safeName) || ContainsTraversal(entry.FullName))
                {
                    throw new ApriP7MException(ErrorCode.ZipPathTraversal,
                        "L'archivio contiene un percorso non sicuro ed è stato bloccato.", Stage);
                }

                byte[] content = ReadEntry(entry, budget);
                var kind = FileTypeDetector.Detect(content, safeName);

                // Ci interessano solo i tipi gestibili da Apri P7M.
                if (kind is FileKind.P7m or FileKind.Pdf or FileKind.InvoiceXml or FileKind.Xml or FileKind.Zip
                    or FileKind.Tsd or FileKind.M7m)
                {
                    results.Add(new ZipEntryResult
                    {
                        EntryName = safeName,
                        Content = content,
                        Kind = kind
                    });
                }
            }
        }

        if (results.Count == 0)
        {
            throw new ApriP7MException(ErrorCode.ZipEmpty,
                "L'archivio non contiene file P7M, XML o PDF da aprire.", Stage);
        }

        return results;
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry, ZipBudget budget)
    {
        // Controllo rapido sulla dimensione dichiarata...
        if (budget.Bytes + entry.Length > MaxTotalUncompressedBytes)
        {
            throw TooLarge();
        }

        // ...ma l'intestazione può mentire: si conta quello che esce davvero
        // dalla decompressione e ci si ferma appena si sfora.
        using var entryStream = entry.Open();
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
        {
            budget.Bytes += read;
            if (budget.Bytes > MaxTotalUncompressedBytes)
            {
                throw TooLarge();
            }

            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }

    private static ApriP7MException TooLarge()
        => new(ErrorCode.ZipCorrupted,
            "L'archivio è troppo grande una volta decompresso: per sicurezza non viene aperto.", Stage);

    private static bool ContainsTraversal(string fullName)
    {
        var normalized = fullName.Replace('\\', '/');
        return normalized.Contains("../", StringComparison.Ordinal)
            || normalized.StartsWith('/')
            || (normalized.Length > 1 && normalized[1] == ':'); // C:\ ...
    }
}

/// <summary>
/// Quanto è già stato decompresso in una stessa apertura: condiviso fra lo ZIP
/// esterno e quelli annidati, contro gli archivi costruiti per esaurire la memoria.
/// </summary>
public sealed class ZipBudget
{
    public long Bytes { get; internal set; }
    public int Entries { get; internal set; }
}
