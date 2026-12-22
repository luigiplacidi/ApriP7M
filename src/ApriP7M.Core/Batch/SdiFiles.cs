using System.Text;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Riconosce i file che accompagnano le fatture ma non sono documenti da
/// convertire, in particolare i "metadati" del Sistema di Interscambio: chi
/// scarica le fatture dal portale dell'Agenzia li trova accanto a ogni fattura
/// (nomi come <c>IT01234567890_abcde_MT_001.xml</c>). Non devono contare tra i
/// documenti convertiti né comparire come errori.
/// </summary>
public static class SdiFiles
{
    // Quanti byte leggere per riconoscere il tipo di un XML: la radice sta
    // sempre all'inizio del file.
    private const int PeekBytes = 4096;

    /// <summary>true se il nome è quello di un file di metadati dello SdI.</summary>
    public static bool IsMetadataName(string? fileName)
        => !string.IsNullOrEmpty(fileName)
           && Path.GetFileName(fileName).Contains("_MT_", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// true se il contenuto è un XML che NON è una fattura elettronica (metadati,
    /// ricevute, altri XML): non produce un PDF, quindi non è un documento.
    /// </summary>
    public static bool IsNonInvoiceXml(ReadOnlySpan<byte> start)
    {
        var text = Encoding.UTF8.GetString(start.Length > PeekBytes ? start[..PeekBytes] : start);
        if (!text.TrimStart((char)0xFEFF, ' ', '\r', '\n', '\t').StartsWith('<'))
        {
            return false; // non è XML: se ne occupa chi apre il file
        }

        return !text.Contains("FatturaElettronica", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Come <see cref="IsNonInvoiceXml(ReadOnlySpan{byte})"/>, leggendo l'inizio del file.</summary>
    public static bool IsNonInvoiceXmlFile(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var buffer = new byte[PeekBytes];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            return IsNonInvoiceXml(buffer.AsSpan(0, read));
        }
        catch (Exception)
        {
            return false; // nel dubbio si conta: meglio per eccesso che per difetto
        }
    }

    /// <summary>
    /// true se un file va ignorato del tutto nella conversione in blocco:
    /// metadati dello SdI o XML che non sono fatture.
    /// </summary>
    public static bool IsIgnorableFile(string path)
        => IsMetadataName(path)
           || (path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && IsNonInvoiceXmlFile(path));
}
