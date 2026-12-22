using System.Globalization;
using System.Text;
using ApriP7M.Core.Invoice;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Dà un nome al PDF prodotto dalla conversione in blocco, nella forma
/// <c>data_fornitore_numero.pdf</c> (es. <c>2026-01-15_Acme-Srl_2026-001.pdf</c>).
/// Quando un dato manca il segmento viene semplicemente omesso; se non c'è
/// nulla di utilizzabile si ripiega sul nome del file originale. Una nota di
/// credito ha il nome che inizia con "NC_"; un lotto di più fatture segnala
/// nel numero quante altre ne contiene (es. "123+2").
/// Funzione pura e <b>indipendente dall'OS</b> (i test della Core girano anche
/// su Linux): come in <see cref="AttachmentNaming"/> applichiamo sempre le
/// regole dei nomi file di Windows, perché è lì che l'app salva.
/// </summary>
public static class InvoiceFileNaming
{
    // Caratteri non ammessi nei nomi file di Windows (set fisso, non quello
    // dell'OS che esegue il codice: così il risultato è deterministico ovunque).
    private const string InvalidChars = "<>:\"/\\|?*";

    // Nomi di dispositivo riservati su Windows: un file così chiamato non si può
    // creare, quindi lo prefissiamo. Windows li riconosce anche con
    // un'estensione qualsiasi ("nul.backup.pdf"), e con le cifre in apice
    // (COM¹, COM², COM³).
    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "LPT¹", "LPT²", "LPT³"
    ];

    // Formati di data accettati oltre all'ISO della FatturaPA: alcuni gestionali
    // esportano l'XML con la data scritta all'italiana.
    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy/MM/dd", "dd/MM/yyyy", "dd-MM-yyyy", "yyyyMMdd"
    ];

    private const int MaxSegmentLength = 48;

    // Teniamo il nome corto: il percorso completo dipende dalla cartella scelta
    // dall'utente e su Windows la lunghezza massima è facile da superare.
    private const int MaxFileNameLength = 120;

    private const string FallbackStem = "documento";

    /// <summary>
    /// Nome del PDF da produrre. Con <paramref name="summary"/> nullo o privo di
    /// dati usa il nome del file originale.
    /// </summary>
    /// <param name="originalFileName">
    /// Nome (o percorso) del file di partenza: serve come ripiego e può arrivare
    /// con separatori Windows o Unix e con le estensioni doppie tipo ".xml.p7m".
    /// </param>
    public static string BuildPdfFileName(InvoiceSummary? summary, string? originalFileName)
    {
        var segments = new List<string>(3);
        if (summary is not null)
        {
            AddIfNotEmpty(segments, NormalizeDate(summary.Date));
            AddIfNotEmpty(segments, CompactWord(summary.SupplierName));
            AddIfNotEmpty(segments, NumberFor(summary));
        }

        var stem = segments.Count > 0
            ? string.Join('_', segments)
            : StemFromOriginalName(originalFileName);

        // Nota di credito: il nome segnala subito che gli importi vanno
        // sottratti, prima ancora di aprire il PDF.
        if (summary?.IsCreditNote == true && stem.Length > 0)
        {
            stem = "NC_" + stem;
        }

        return WithExtension(stem, ".pdf");
    }

    /// <summary>
    /// Nome del PDF ricavato solo dal nome del file originale (schema "come
    /// l'originale"), con l'estensione sostituita da ".pdf".
    /// </summary>
    public static string FromOriginalName(string? originalFileName)
        => WithExtension(StemFromOriginalName(originalFileName), ".pdf");

    /// <summary>Come <see cref="FromOriginalName(string?)"/>, con un'altra estensione (documento salvato com'è).</summary>
    internal static string FromOriginalName(string? originalFileName, string extension)
    {
        var stem = StemFromOriginalName(originalFileName);

        // "lettera.docx.p7m" dà già "lettera.docx": l'estensione non si raddoppia.
        if (extension.Length > 1 && stem.Length > extension.Length
            && stem.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            stem = stem[..^extension.Length];
        }

        return WithExtension(stem, extension);
    }

    /// <summary>
    /// Restituisce un nome ancora libero, aggiungendo " (2)", " (3)"... finché
    /// <paramref name="exists"/> smette di trovarlo. Il controllo è delegato al
    /// chiamante così questa classe resta indipendente dal disco.
    /// </summary>
    public static string MakeUnique(string fileName, Func<string, bool> exists)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(exists);

        if (!exists(fileName))
        {
            return fileName;
        }

        var (stem, extension) = SplitExtension(fileName);

        for (var i = 2; i <= 9999; i++)
        {
            var candidate = $"{stem} ({i}){extension}";
            if (!exists(candidate))
            {
                return candidate;
            }
        }

        // Caso patologico (migliaia di omonimi): chiudiamo con un suffisso casuale.
        return $"{stem} ({Guid.NewGuid():N}){extension}";
    }

    // Pezzi riusati da FileNamePattern: stesse regole di pulizia già collaudate.
    internal static string PatternDate(string? raw) => NormalizeDate(raw);
    internal static string PatternWord(string? raw) => CompactWord(raw);
    internal static string FinalizeStem(string stem, string extension = ".pdf") => WithExtension(stem, extension);

    /// <summary>
    /// Numero per il nome del file: quello del primo corpo (o <see cref="InvoiceSummary.Number"/>
    /// se manca), con l'aggiunta "+N" quando il file è un lotto di più fatture
    /// (es. "123+2" per un file con tre fatture): altrimenti l'informazione che
    /// il PDF ne contiene altre andrebbe persa nel nome.
    /// </summary>
    internal static string NumberFor(InvoiceSummary? summary)
    {
        if (summary is null)
        {
            return string.Empty;
        }

        var normalized = NormalizeNumber(summary.FirstNumber ?? summary.Number);
        if (summary.DocumentCount > 1)
        {
            var others = (summary.DocumentCount - 1).ToString(CultureInfo.InvariantCulture);
            normalized = normalized.Length > 0 ? $"{normalized}+{others}" : $"+{others}";
        }

        return normalized;
    }

    /// <summary>
    /// Data della fattura come "gg-mm-aaaa"; se non è riconoscibile, il testo
    /// ripulito come per <c>{data}</c>.
    /// </summary>
    internal static string PatternDateItalian(string? raw)
        => TryParseDate(raw, out var date)
            ? date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)
            : NormalizeDate(raw);

    /// <summary>Anno della fattura (aaaa); vuoto se la data non è riconoscibile.</summary>
    internal static string PatternYear(string? raw)
        => TryParseDate(raw, out var date) ? date.ToString("yyyy", CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>Mese della fattura (01-12); vuoto se la data non è riconoscibile.</summary>
    internal static string PatternMonth(string? raw)
        => TryParseDate(raw, out var date) ? date.ToString("MM", CultureInfo.InvariantCulture) : string.Empty;

    private static void AddIfNotEmpty(List<string> segments, string value)
    {
        if (value.Length > 0)
        {
            segments.Add(value);
        }
    }

    private static string WithExtension(string stem, string extension)
    {
        var name = stem.Length > 0 ? stem : FallbackStem;

        var maxStem = MaxFileNameLength - extension.Length;
        if (name.Length > maxStem)
        {
            name = name[..maxStem].TrimEnd('.', ' ', '_', '-');
        }

        if (name.Length == 0)
        {
            name = FallbackStem;
        }

        if (IsReservedName(name))
        {
            name = "_" + name;
        }

        return name + extension;
    }

    /// <summary>
    /// true se Windows tratterebbe il nome come un dispositivo: conta la parte
    /// prima del primo punto, senza spazi in coda ("CON .x" è ancora CON).
    /// </summary>
    private static bool IsReservedName(string stem)
    {
        var dot = stem.IndexOf('.');
        var device = (dot >= 0 ? stem[..dot] : stem).TrimEnd(' ');
        return ReservedNames.Contains(device, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Ricava la parte utile dal nome del file di partenza: ultimo segmento del
    /// percorso, senza le estensioni che conosciamo (anche doppie, ".xml.p7m").
    /// </summary>
    private static string StemFromOriginalName(string? originalFileName)
    {
        var name = (originalFileName ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return FallbackStem;
        }

        // Trattiamo sia "/" sia "\" come separatori a prescindere dall'OS.
        var separator = name.LastIndexOfAny(['/', '\\']);
        if (separator >= 0)
        {
            name = name[(separator + 1)..];
        }

        // ".xml.p7m" -> ".xml" -> "": togliamo una estensione nota alla volta
        // (anche quelle dei file con marca temporale: "a.pdf.p7m.tsd").
        string[] knownExtensions = [".p7m", ".xml", ".pdf", ".zip", ".tsd", ".m7m"];
        bool stripped;
        do
        {
            stripped = false;
            foreach (var ext in knownExtensions)
            {
                if (name.Length > ext.Length && name.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                {
                    name = name[..^ext.Length];
                    stripped = true;
                    break;
                }
            }
        }
        while (stripped);

        return Sanitize(name);
    }

    /// <summary>Rende il testo utilizzabile come nome file su Windows.</summary>
    private static string Sanitize(string raw)
    {
        var builder = new StringBuilder(raw.Length);
        foreach (var c in raw)
        {
            builder.Append(c < ' ' || InvalidChars.Contains(c) ? '_' : c);
        }

        // Windows non ammette nomi che finiscono con punto o spazio.
        return builder.ToString().Trim().TrimEnd('.', ' ');
    }

    /// <summary>
    /// Data in formato "aaaa-mm-gg" quando è riconoscibile, altrimenti il testo
    /// ripulito (meglio un segmento strano che perdere l'informazione).
    /// </summary>
    private static string NormalizeDate(string? raw)
    {
        if (TryParseDate(raw, out var parsed))
        {
            return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return JoinWithDashes(DatePart(raw));
    }

    /// <summary>
    /// Interpreta la data della fattura: ISO della FatturaPA o scritta
    /// all'italiana, con o senza l'ora.
    /// </summary>
    private static bool TryParseDate(string? raw, out DateTime date)
    {
        var value = DatePart(raw);
        if (value.Length == 0)
        {
            date = default;
            return false;
        }

        return DateTime.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out date);
    }

    private static string DatePart(string? raw) => DateOnly(raw);

    /// <summary>
    /// Solo la data, senza ora né fuso orario. Alcuni XML riportano la data con
    /// l'ora ("2026-01-15T00:00:00"), altri con il fuso ("2026-09-15+02:00",
    /// "2026-09-15Z": è un xs:date valido, lo scrivono per esempio i gestionali
    /// basati su JAXB). Se il testo inizia con una data ISO "aaaa-mm-gg" si
    /// tiene quella; altrimenti si toglie solo l'eventuale parte "T…", come
    /// prima, e il resto (una data all'italiana) resta com'è.
    /// Usata sia per il nome del PDF sia per la colonna Data dell'elenco.
    /// </summary>
    internal static string DateOnly(string? raw)
    {
        var value = (raw ?? string.Empty).Trim();

        if (value.Length >= 10 && IsIsoDate(value.AsSpan(0, 10)))
        {
            return value[..10];
        }

        var time = value.IndexOf('T');
        return time > 0 ? value[..time] : value;
    }

    private static bool IsIsoDate(ReadOnlySpan<char> value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var expectDash = i is 4 or 7;
            if (expectDash ? value[i] != '-' : value[i] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Numero documento: teniamo lettere, cifre, punto e trattino; il resto
    /// (spazi compresi, tipicamente la barra di "2026/001" o lo spazio di
    /// "FPR 12/26") diventa un trattino, uno solo anche per una sequenza di
    /// caratteri scartati ("FPR 12/26" diventa "FPR-12-26").
    /// </summary>
    private static string NormalizeNumber(string? raw) => JoinWithDashes(raw);

    private static string JoinWithDashes(string? raw)
    {
        var value = (raw ?? string.Empty).Trim();
        var builder = new StringBuilder(value.Length);

        foreach (var c in value)
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '.')
            {
                builder.Append(c);
                continue;
            }

            // Un solo trattino anche per una sequenza di caratteri scartati.
            if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        return Truncate(builder.ToString().Trim('-', '.'));
    }

    /// <summary>
    /// Nome del fornitore leggibile: maiuscole e minuscole originali, spazi e
    /// punteggiatura diventano un trattino (uno solo anche per una sequenza,
    /// così " &amp; " non ne lascia tre). Il punto delle sigle si toglie invece
    /// di diventare un trattino, perché lì separa le lettere di una stessa
    /// sigla e non due parole diverse: "ROSSI MARIO &amp; FIGLI S.N.C." diventa
    /// "ROSSI-MARIO-FIGLI-SNC", non "ROSSI-MARIO-FIGLI-S-N-C".
    /// </summary>
    private static string CompactWord(string? raw)
    {
        var value = (raw ?? string.Empty).Trim();
        var builder = new StringBuilder(value.Length);

        foreach (var c in value)
        {
            if (c == '.')
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
                continue;
            }

            if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        return Truncate(builder.ToString().Trim('-'));
    }

    private static string Truncate(string value)
        => value.Length <= MaxSegmentLength ? value : value[..MaxSegmentLength];

    private static (string Stem, string Extension) SplitExtension(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return dot > 0 ? (fileName[..dot], fileName[dot..]) : (fileName, string.Empty);
    }
}
