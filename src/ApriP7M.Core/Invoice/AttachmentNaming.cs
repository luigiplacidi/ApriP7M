using System.Text;

namespace ApriP7M.Core.Invoice;

/// <summary>
/// Ricava un nome file sicuro per un allegato incorporato. La FatturaPA riporta
/// <c>NomeAttachment</c> (spesso senza estensione) e <c>FormatoAttachment</c>
/// (testo libero, es. "PDF"): qui li combiniamo in un nome valido su Windows.
/// Funzione pura e <b>indipendente dall'OS</b> (i test della Core girano anche
/// su Linux): applichiamo sempre le regole dei nomi file di Windows, perché è
/// lì che l'app salva.
/// </summary>
public static class AttachmentNaming
{
    // Caratteri non ammessi nei nomi file di Windows (fissi, non quelli dell'OS
    // che esegue il codice: così il risultato è deterministico ovunque).
    private const string InvalidChars = "<>:\"/\\|?*";

    // Nomi riservati di Windows: "CON.pdf" o "NUL.xml" non si possono creare.
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    // Tipi che Windows esegue o che possono eseguire codice all'apertura. Un
    // allegato di fattura non ha motivo di esserlo: prima di salvarlo si avvisa.
    private static readonly HashSet<string> DangerousExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe", "com", "scr", "pif", "bat", "cmd", "msi", "msp", "mst", "cpl", "dll", "sys",
        "js", "jse", "vbs", "vbe", "wsf", "wsh", "wsc", "ps1", "psm1", "psd1", "hta", "jar",
        "lnk", "url", "scf", "reg", "inf", "chm", "iso", "img", "vhd", "vhdx",
        "appx", "appxbundle", "msix", "msixbundle", "appinstaller", "application", "gadget",
        "docm", "dotm", "xlsm", "xltm", "xlam", "pptm", "potm", "ppam", "sldm"
    };

    /// <param name="index">
    /// Posizione (1-based) usata solo per dare un nome di ripiego quando
    /// l'allegato non ne ha uno. Con più allegati evita nomi identici.
    /// </param>
    public static string SafeFileName(EmbeddedAttachment attachment, int index = 0)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        var name = Sanitize(attachment.FileName);
        if (string.IsNullOrEmpty(name))
        {
            name = index > 0 ? $"allegato-{index}" : "allegato";
        }

        if (!HasExtension(name))
        {
            var ext = NormalizeFormat(attachment.Format);
            if (ext is not null)
            {
                name += "." + ext;
            }
        }

        return name;
    }

    /// <summary>
    /// Ripulisce un nome di file qualsiasi con le stesse regole degli allegati:
    /// niente percorsi, niente caratteri vietati o invisibili, niente nomi
    /// riservati. Vuoto se non resta nulla di usabile.
    /// </summary>
    public static string SanitizeFileName(string? raw) => Sanitize(raw);

    /// <summary>
    /// true se il nome ha un'estensione che Windows esegue (programmi, script,
    /// collegamenti, documenti con macro...). Chi salva un file così va avvisato:
    /// una fattura non ha motivo di contenere un programma.
    /// </summary>
    public static bool IsPotentiallyDangerous(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var name = RemoveInvisible(fileName).Trim().TrimEnd('.', ' ');
        var dot = name.LastIndexOf('.');
        if (dot < 0 || dot == name.Length - 1)
        {
            return false;
        }

        return DangerousExtensions.Contains(name[(dot + 1)..]);
    }

    private static string Sanitize(string? raw)
    {
        var name = RemoveInvisible(raw ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return string.Empty;
        }

        // Teniamo solo l'ultimo segmento del percorso, trattando sia "/" sia "\"
        // come separatori a prescindere dall'OS.
        var separator = name.LastIndexOfAny(['/', '\\']);
        if (separator >= 0)
        {
            name = name[(separator + 1)..];
        }

        var builder = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            builder.Append(c < ' ' || c == '\u007F' || InvalidChars.Contains(c) ? '_' : c);
        }

        // Windows non ammette nomi che finiscono con punto o spazio.
        name = builder.ToString().Trim().TrimEnd('.', ' ');

        // "CON", "nul.pdf", "Com1.xml": Windows li rifiuta, si aggiunge un segno.
        var stem = name.Split('.')[0].TrimEnd(' ');
        if (ReservedNames.Contains(stem))
        {
            name = "_" + name;
        }

        return name;
    }

    /// <summary>
    /// Toglie i caratteri invisibili di formattazione, in particolare quelli
    /// che invertono la direzione del testo: "fattura[U+202E]fdp.exe" a video
    /// sembra "fatturaexe.pdf" ma è un programma.
    /// </summary>
    private static string RemoveInvisible(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (IsInvisibleFormatting(c))
            {
                continue;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    // Codici numerici e non caratteri letterali: nel sorgente non devono
    // comparire caratteri invisibili.
    private static bool IsInvisibleFormatting(char c)
    {
        int code = c;
        return code is >= 0x200B and <= 0x200F   // spazi a larghezza zero, segni LRM/RLM
            or >= 0x202A and <= 0x202E           // incorporamenti e override bidirezionali
            or >= 0x2060 and <= 0x2064           // word joiner e invisibili matematici
            or >= 0x2066 and <= 0x2069           // isolamenti bidirezionali
            or 0x061C                            // segno arabo di direzione
            or 0xFEFF;                           // BOM / spazio a larghezza zero
    }

    private static bool HasExtension(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot > 0 && dot < name.Length - 1;
    }

    private static string? NormalizeFormat(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return null;
        }

        var ext = format.Trim().TrimStart('.').ToLowerInvariant();

        // FormatoAttachment è testo libero: accettiamo solo estensioni plausibili
        // (poche lettere/cifre), non descrizioni o MIME type con separatori.
        if (ext.Length is < 1 or > 5 || !ext.All(char.IsAsciiLetterOrDigit))
        {
            return null;
        }

        return ext;
    }
}
