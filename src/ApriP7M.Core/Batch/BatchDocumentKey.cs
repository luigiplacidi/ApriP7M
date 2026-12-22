using System.Globalization;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Chiave stabile di un documento della conversione in blocco, per ricordare
/// quali documenti sono già stati convertiti e passare ai successivi.
///
/// <para>
/// Forma: chiave del file + "#" + posizione del documento nel file (0 per i
/// file semplici, la posizione della voce per i documenti di uno ZIP, "k/j"
/// per gli ZIP annidati). La chiave del file unisce
/// percorso completo normalizzato, dimensione e data di ultima modifica: se il
/// file viene sostituito o modificato la chiave cambia e il documento torna da
/// convertire.
/// </para>
///
/// <para>
/// Funzione pura e indipendente dall'OS: i separatori "/" e "\" vengono
/// uniformati a mano e il confronto ignora le maiuscole, come i percorsi di
/// Windows. La Core non salva le chiavi: lo fa il chiamante.
/// </para>
/// </summary>
public static class BatchDocumentKey
{
    /// <summary>Chiave di un file.</summary>
    /// <param name="fullPath">Percorso completo del file.</param>
    /// <param name="length">Dimensione in byte.</param>
    /// <param name="lastWriteTimeUtc">Data di ultima modifica (UTC).</param>
    public static string ForFile(string fullPath, long length, DateTime lastWriteTimeUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

        var path = fullPath.Trim().Replace('/', '\\').ToLowerInvariant();
        var utc = lastWriteTimeUtc.Kind == DateTimeKind.Local
            ? lastWriteTimeUtc.ToUniversalTime()
            : lastWriteTimeUtc;

        return path
            + "|" + length.ToString(CultureInfo.InvariantCulture)
            + "|" + utc.Ticks.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Chiave del documento in posizione <paramref name="index"/> (da 0) nel file.</summary>
    public static string ForDocument(string fileKey, int index)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileKey);
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        return fileKey + "#" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Chiave del documento alla posizione <paramref name="entryPath"/> nel file
    /// ("0" per un file semplice, "k" per la voce k di uno ZIP, "k/j" per uno
    /// ZIP dentro uno ZIP). La posizione conta tutte le voci utili
    /// dell'archivio, anche quelle che non si aprono: un documento non eredita
    /// mai la chiave di un altro se cambia quali voci sono leggibili.
    /// </summary>
    internal static string ForDocument(string fileKey, string entryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPath);

        return fileKey + "#" + entryPath;
    }

    /// <summary>
    /// Chiave del file letta dal disco; null se il file non è accessibile (in
    /// quel caso l'apertura fallirà comunque e lo segnalerà).
    /// </summary>
    internal static string? TryForFile(string path)
    {
        try
        {
            var info = new FileInfo(Path.GetFullPath(path));
            if (!info.Exists)
            {
                return null;
            }

            return ForFile(info.FullName, info.Length, info.LastWriteTimeUtc);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
