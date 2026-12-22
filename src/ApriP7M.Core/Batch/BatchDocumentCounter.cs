using System.IO.Compression;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Conta, senza convertirli, quanti documenti ci sono in un elenco di file:
/// un file vale uno, uno ZIP vale quanti documenti contiene (anche in ZIP
/// annidati). Serve a dire <b>prima</b> di partire quanti documenti si
/// convertiranno, così chi converte sa cosa aspettarsi.
/// Veloce: legge solo l'indice degli archivi, non decomprime i documenti.
/// </summary>
public static class BatchDocumentCounter
{
    private static readonly string[] DocumentExtensions = [".p7m", ".xml", ".pdf", ".tsd", ".m7m"];

    // Oltre questa profondità di ZIP annidati non si scende: coerente con
    // l'apertura vera, che a quel punto rifiuta l'archivio.
    private const int MaxZipDepth = 4;

    // Un indice più lungo di così non serve contarlo tutto: basta sapere che
    // supera qualunque limite ragionevole.
    private const int StopCountingAt = 10_000;

    /// <summary>
    /// Numero di documenti nei file indicati. Un file che non si riesce a
    /// leggere conta uno: nel dubbio si conta per eccesso, mai per difetto.
    /// </summary>
    public static int Count(IEnumerable<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);

        var total = 0;
        foreach (var path in filePaths)
        {
            total += CountFile(path);
            if (total >= StopCountingAt)
            {
                return total;
            }
        }

        return total;
    }

    private static int CountFile(string path)
    {
        if (SdiFiles.IsIgnorableFile(path))
        {
            return 0;
        }

        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        try
        {
            using var stream = File.OpenRead(path);
            return Math.Max(1, CountZip(stream, depth: 0));
        }
        catch (Exception)
        {
            return 1;
        }
    }

    private static int CountZip(Stream stream, int depth)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);

        var count = 0;
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue; // cartella
            }

            // Metadati dello SdI e XML che non sono fatture non diventano PDF.
            if (SdiFiles.IsMetadataName(entry.Name) || IsNonInvoiceXmlEntry(entry))
            {
                continue;
            }

            if (entry.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                count += depth + 1 < MaxZipDepth ? CountNestedZip(entry, depth + 1) : 1;
            }
            else if (DocumentExtensions.Any(ext => entry.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
            {
                count++;
            }

            if (count >= StopCountingAt)
            {
                break;
            }
        }

        return count;
    }

    private static bool IsNonInvoiceXmlEntry(ZipArchiveEntry entry)
    {
        if (!entry.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            using var stream = entry.Open();
            var buffer = new byte[4096];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            return SdiFiles.IsNonInvoiceXml(buffer.AsSpan(0, read));
        }
        catch (Exception)
        {
            return false; // nel dubbio si conta
        }
    }

    private static int CountNestedZip(ZipArchiveEntry entry, int depth)
    {
        // Solo archivi di dimensione ragionevole: l'indice di uno ZIP interno
        // si legge solo decomprimendolo in memoria.
        const long MaxNestedBytes = 50L * 1024 * 1024;
        if (entry.Length > MaxNestedBytes)
        {
            return 1;
        }

        try
        {
            using var source = entry.Open();
            using var buffer = new MemoryStream();

            // La dimensione dichiarata può mentire: ci si ferma comunque al tetto.
            var chunk = new byte[81920];
            int read;
            while ((read = source.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + read > MaxNestedBytes)
                {
                    return 1;
                }

                buffer.Write(chunk, 0, read);
            }

            buffer.Position = 0;
            return Math.Max(1, CountZip(buffer, depth));
        }
        catch (Exception)
        {
            return 1;
        }
    }
}
