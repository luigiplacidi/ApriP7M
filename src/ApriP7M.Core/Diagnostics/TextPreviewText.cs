using System.Text;

namespace ApriP7M.Core.Diagnostics;

/// <summary>
/// Anteprima testuale sicura per documenti grandi (es. XML di molti MB):
/// mostra solo i primi byte, senza spezzare un carattere UTF-8 a metà,
/// così l'anteprima resta leggibile anche per file troppo grandi da
/// mostrare per intero senza bloccare la UI.
/// </summary>
public static class TextPreviewText
{
    // 256 KB: più che sufficiente per farsi un'idea del contenuto, senza
    // caricare in UI documenti XML da decine di MB.
    public const int MaxBytes = 262144;

    /// <summary>
    /// Decodifica <paramref name="content"/> come UTF-8, accorciandolo a
    /// non più di <paramref name="maxBytes"/> byte se necessario. Il taglio
    /// arretra fino all'inizio di un carattere, così non compaiono caratteri
    /// corrotti all'ultimo byte visibile.
    /// </summary>
    public static (string Text, bool Truncated) Truncate(byte[] content, int maxBytes)
    {
        if (content.Length <= maxBytes)
        {
            return (DecodeText(content, content.Length), false);
        }

        var length = maxBytes;
        // Un byte di continuazione UTF-8 (10xxxxxx, cioè (b & 0xC0) == 0x80)
        // sta nel mezzo di un carattere multi-byte: arretriamo finché il
        // byte al limite non è più di continuazione, cioè finché il taglio
        // non cade esattamente sull'inizio di un carattere.
        while (length > 0 && (content[length] & 0xC0) == 0x80)
        {
            length--;
        }

        return (DecodeText(content, length), true);
    }

    // Stessa logica di DecodeText in DocumentPreviewPage: UTF-8, con un
    // messaggio al posto del testo se il contenuto non è decodificabile.
    private static string DecodeText(byte[] bytes, int length)
    {
        try
        {
            return Encoding.UTF8.GetString(bytes, 0, length);
        }
        catch
        {
            return "Il testo non può essere visualizzato, ma il file può essere salvato.";
        }
    }
}
