using System.Globalization;
using System.Text;
using ApriP7M.Core.Invoice;
using ApriP7M.Core.Signatures;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Schema di rinomina scelto dall'utente, composto con segnaposto fra graffe,
/// per esempio <c>{data}_{fornitore}_{numero}</c> oppure <c>{nome}_{n}</c>.
///
/// <para>
/// Vale per <b>qualsiasi</b> documento, non solo per le fatture: un contratto
/// firmato non ha fornitore né numero, e in quel caso quei segnaposto restano
/// semplicemente vuoti. Se alla fine non resta nulla di utilizzabile si usa il
/// nome del file originale, così nessun PDF esce senza nome.
/// </para>
///
/// <para>Funzione pura e indipendente dall'OS, come il resto della Core.</para>
/// </summary>
public static class FileNamePattern
{
    /// <summary>Un segnaposto disponibile, con la spiegazione da mostrare all'utente.</summary>
    public sealed record Placeholder(string Token, string Label, string Description, bool InvoiceOnly);

    /// <summary>Segnaposto disponibili, nell'ordine in cui mostrarli.</summary>
    public static IReadOnlyList<Placeholder> Placeholders { get; } =
    [
        new("{nome}", "Nome del file", "nome del file di partenza", false),
        new("{n}", "Progressivo", "numero progressivo (001, 002…)", false),
        new("{oggi}", "Data di oggi", "data di oggi", false),
        new("{oggi-it}", "Data di oggi (15-01-2026)", "data di oggi nel formato gg-mm-aaaa", false),
        new("{cartella}", "Cartella", "nome della cartella di partenza", false),
        new("{firmatario}", "Chi ha firmato", "chi ha firmato il documento (Cognome Nome)", false),
        new("{data-firma}", "Data della firma", "data della firma nel formato aaaa-mm-gg", false),
        new("{data}", "Data fattura", "data della fattura", true),
        new("{data-it}", "Data fattura (15-01-2026)", "data della fattura nel formato gg-mm-aaaa", true),
        new("{anno}", "Anno della fattura", "anno della data della fattura", true),
        new("{mese}", "Mese della fattura (01-12)", "mese della data della fattura, da 01 a 12", true),
        new("{fornitore}", "Fornitore", "chi ha emesso la fattura", true),
        new("{piva}", "P.IVA fornitore", "partita IVA del fornitore", true),
        new("{numero}", "Numero fattura", "numero della fattura", true),
        new("{tipo}", "Tipo documento", "tipo di documento (TD01…)", true)
    ];

    /// <summary>Schemi già pronti, per chi non vuole comporne uno.</summary>
    public static IReadOnlyList<(string Name, string Pattern)> Presets { get; } =
    [
        ("Data, fornitore e numero", "{data}_{fornitore}_{numero}"),
        ("Fornitore, data e numero", "{fornitore}_{data}_{numero}"),
        ("Data all'italiana, fornitore e numero", "{data-it}_{fornitore}_{numero}"),
        ("Nome originale e data di oggi", "{nome}_{oggi}"),
        ("Firmatario e data della firma", "{nome} - {firmatario} - {data-firma}"),
        ("Numerazione progressiva", "{n}_{nome}")
    ];

    private const string InvalidChars = "<>:\"/\\|?*";
    private const int MaxSegmentLength = 48;

    /// <summary>
    /// Costruisce il nome del PDF applicando lo schema.
    /// </summary>
    /// <param name="pattern">Schema scritto dall'utente.</param>
    /// <param name="summary">Dati di fattura, se il documento è una fattura.</param>
    /// <param name="originalFileName">Nome o percorso del file di partenza.</param>
    /// <param name="sequence">Posizione del documento nella conversione (da 1).</param>
    /// <param name="today">Data da usare per <c>{oggi}</c> e <c>{oggi-it}</c> (passata dal chiamante per poterla testare).</param>
    /// <param name="sourceFolder">Percorso della cartella di partenza, per <c>{cartella}</c>.</param>
    /// <param name="signatures">Firme lette dal file, per <c>{firmatario}</c> e <c>{data-firma}</c>.</param>
    /// <param name="extension">Estensione del file da produrre (".pdf", oppure quella del documento salvato com'è).</param>
    public static string Build(
        string? pattern,
        InvoiceSummary? summary,
        string? originalFileName,
        int sequence,
        DateTime today,
        string? sourceFolder = null,
        IReadOnlyList<SignatureInfo>? signatures = null,
        string extension = ".pdf")
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return InvoiceFileNaming.FromOriginalName(originalFileName, extension);
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["nome"] = StemOf(originalFileName, extension),
            ["n"] = sequence.ToString("000", CultureInfo.InvariantCulture),
            ["oggi"] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["oggi-it"] = today.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture),
            ["cartella"] = LastSegment(sourceFolder),
            ["firmatario"] = Truncate(SignatureSummary.SignerForFileName(signatures)),
            ["data-firma"] = SignatureSummary.SigningDayForFileName(signatures) ?? string.Empty,
            ["data"] = InvoiceFileNaming.PatternDate(summary?.Date),
            ["data-it"] = InvoiceFileNaming.PatternDateItalian(summary?.Date),
            ["anno"] = InvoiceFileNaming.PatternYear(summary?.Date),
            ["mese"] = InvoiceFileNaming.PatternMonth(summary?.Date),
            ["fornitore"] = InvoiceFileNaming.PatternWord(summary?.SupplierName),
            ["piva"] = InvoiceFileNaming.PatternWord(summary?.SupplierVatNumber),
            ["numero"] = InvoiceFileNaming.NumberFor(summary),
            ["tipo"] = InvoiceFileNaming.PatternWord(summary?.DocumentType)
        };

        var expanded = Expand(pattern, values);
        var cleaned = Sanitize(DropEmptyPlaceholders(expanded)).Trim('_', '-', ' ', '.');

        // Niente di utilizzabile (es. schema da fattura su un contratto): nome originale.
        if (cleaned.Length == 0 || !cleaned.Any(char.IsLetterOrDigit))
        {
            return InvoiceFileNaming.FromOriginalName(originalFileName, extension);
        }

        // Nota di credito: il nome segnala subito che gli importi vanno
        // sottratti, a meno che l'utente non abbia già messo {tipo} nello
        // schema (in quel caso il "TD04" che compare basta).
        if (summary?.IsCreditNote == true && !ContainsTipoPlaceholder(pattern))
        {
            cleaned = "NC_" + cleaned;
        }

        return InvoiceFileNaming.FinalizeStem(cleaned, extension);
    }

    private static bool ContainsTipoPlaceholder(string pattern)
        => pattern.Contains("{tipo}", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Segnaposto scritti male o sconosciuti, da segnalare all'utente mentre
    /// scrive lo schema (es. "{fornitor}").
    /// </summary>
    public static IReadOnlyList<string> UnknownPlaceholders(string? pattern)
    {
        var unknown = new List<string>();
        if (string.IsNullOrEmpty(pattern))
        {
            return unknown;
        }

        var start = pattern.IndexOf('{');
        while (start >= 0)
        {
            var end = pattern.IndexOf('}', start + 1);
            if (end < 0)
            {
                break;
            }

            var token = pattern[start..(end + 1)];
            if (!Placeholders.Any(p => string.Equals(p.Token, token, StringComparison.OrdinalIgnoreCase)))
            {
                unknown.Add(token);
            }

            start = pattern.IndexOf('{', end + 1);
        }

        return unknown;
    }

    private static string Expand(string pattern, IReadOnlyDictionary<string, string> values)
    {
        var builder = new StringBuilder(pattern.Length + 32);
        var i = 0;
        while (i < pattern.Length)
        {
            if (pattern[i] == '{')
            {
                var end = pattern.IndexOf('}', i + 1);
                if (end > i)
                {
                    var key = pattern[(i + 1)..end];
                    // Un segnaposto vuoto o sconosciuto viene segnato e poi tolto
                    // insieme al separatore accanto (vedi DropEmptyPlaceholders).
                    builder.Append(values.TryGetValue(key, out var value) && value.Length > 0 ? value : EmptyMark.ToString());
                    i = end + 1;
                    continue;
                }
            }

            builder.Append(pattern[i]);
            i++;
        }

        return builder.ToString();
    }

    private static string Sanitize(string raw)
    {
        var builder = new StringBuilder(raw.Length);
        foreach (var c in raw)
        {
            builder.Append(c < ' ' || InvalidChars.Contains(c) ? '_' : c);
        }

        return builder.ToString();
    }

    // Segna, durante l'espansione, un segnaposto rimasto vuoto.
    private const char EmptyMark = '\u0001';

    private static bool IsSeparator(char c) => c is '_' or '-' or ' ' or '.';

    /// <summary>
    /// Toglie i segnaposto vuoti insieme al gruppo di separatori accanto, così
    /// "{data}_{nome}" su un contratto dà "contratto" e non "_contratto".
    /// Il testo libero scritto dall'utente ("Studio Bianchi - ...") resta intatto.
    /// </summary>
    private static string DropEmptyPlaceholders(string value)
    {
        var builder = new StringBuilder(value);
        int index;
        while ((index = builder.ToString().IndexOf(EmptyMark)) >= 0)
        {
            builder.Remove(index, 1);

            // Via tutto il gruppo di separatori accanto (" - ", "_"...), non un
            // solo carattere: così non restano separatori doppi.
            var end = index;
            while (end < builder.Length && IsSeparator(builder[end]))
            {
                end++;
            }

            if (end > index)
            {
                builder.Remove(index, end - index);
                continue;
            }

            var start = index;
            while (start > 0 && IsSeparator(builder[start - 1]))
            {
                start--;
            }

            builder.Remove(start, index - start);
        }

        return builder.ToString();
    }

    private static string StemOf(string? originalFileName, string extension)
    {
        var name = InvoiceFileNaming.FromOriginalName(originalFileName);
        var stem = name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

        // "lettera.docx.p7m" o "lettera.docx": il nome è "lettera", l'estensione si rimette in fondo.
        return extension.Length > 1 && stem.Length > extension.Length
            && stem.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
            ? stem[..^extension.Length]
            : stem;
    }

    private static string Truncate(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        return trimmed.Length <= MaxSegmentLength ? trimmed : trimmed[..MaxSegmentLength].TrimEnd();
    }

    private static string LastSegment(string? folder)
    {
        var value = (folder ?? string.Empty).Trim().TrimEnd('/', '\\');
        var separator = value.LastIndexOfAny(['/', '\\']);
        var segment = separator >= 0 ? value[(separator + 1)..] : value;
        return segment.Length <= MaxSegmentLength ? segment : segment[..MaxSegmentLength];
    }
}
