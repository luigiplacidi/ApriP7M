using System.Globalization;
using System.Text;

namespace ApriP7M.Core.Signatures;

/// <summary>
/// Gravità della frase sulla firma, sempre con lo stesso significato:
/// <see cref="Ok"/> è andato tutto bene, <see cref="Info"/> è un'informazione
/// (non serve fare nulla), <see cref="Error"/> è grave (il documento potrebbe
/// essere stato cambiato dopo la firma).
/// </summary>
public enum SignatureTone
{
    /// <summary>Firma corrispondente e certificato qualificato.</summary>
    Ok,

    /// <summary>
    /// Firma corrispondente ma certificato non qualificato, scaduto alla firma
    /// o non controllabile; oppure marca temporale non controllabile.
    /// </summary>
    Info,

    /// <summary>Una firma (o la marca temporale) non corrisponde al documento.</summary>
    Error
}

public sealed record SignatureSentence(string Text, SignatureTone Tone);

/// <summary>Segno da mettere davanti al valore di una riga dei dettagli.</summary>
public enum DetailMark
{
    /// <summary>Nessun segno.</summary>
    None,

    /// <summary>Spunta verde: corrisponde al documento.</summary>
    Ok,

    /// <summary>X rossa: non corrisponde al documento.</summary>
    Error,

    /// <summary>Icona "i": un'informazione, non un problema.</summary>
    Info
}

/// <param name="Label">Etichetta in parole comuni.</param>
/// <param name="Value">Valore ("Sì", "No", una data, un nome…).</param>
/// <param name="Mark">Segno da mettere davanti al valore.</param>
/// <param name="Note">Spiegazione breve sotto il valore; null se non serve.</param>
public sealed record DetailLine(string Label, string Value, DetailMark Mark = DetailMark.None, string? Note = null);

public sealed record SignatureDetailsBlock(string Title, IReadOnlyList<DetailLine> Lines);

/// <summary>
/// Trasforma quello che si legge delle firme in una frase semplice per
/// l'anteprima e in un elenco di righe con etichette in parole comuni.
/// </summary>
public static class SignatureSummary
{
    /// <summary>Avvertenza breve: sotto la frase della firma e nel rapporto.</summary>
    public const string Disclaimer = "Serve per leggere il documento: non è una verifica con valore legale.";

    /// <summary>Avvertenza lunga: nel dialogo "Dettagli della firma".</summary>
    public const string DisclaimerLong = "Questi dati sono letti dal file: non sostituiscono una verifica con valore legale.";

    /// <summary>Cosa fare quando qualcosa non corrisponde: nessuna colpa a chi legge.</summary>
    public const string ErrorAdvice =
        "Non dipende da te né dal tuo PC: se è importante, chiedi a chi te l'ha mandato di inviartelo di nuovo.";

    /// <summary>Il primo pezzo della frase grave: nel riquadro rosso è l'unico in grassetto.</summary>
    public const string BrokenAlert = "Attenzione: questo documento potrebbe essere stato cambiato dopo la firma.";

    /// <summary>Lo stesso per la marca temporale che non corrisponde.</summary>
    public const string StampAlert = "Attenzione: la marca temporale non corrisponde al documento.";

    /// <summary>La frase quando una firma non corrisponde al documento.</summary>
    public const string BrokenSentence = BrokenAlert + " " + ErrorAdvice;

    /// <summary>Nota sotto il "Sì" di "La firma corrisponde al documento".</summary>
    public const string MatchesNote = "Vuol dire che il file non è stato cambiato dopo la firma.";

    /// <summary>Fine della frase sul certificato non qualificato o scaduto.</summary>
    private const string NothingChanges = ": per leggere e stampare non cambia nulla.";

    /// <summary>
    /// La frase d'allarme contenuta in <paramref name="text"/> (firma o marca che
    /// non corrisponde), da mostrare in grassetto; null se non ce n'è.
    /// </summary>
    public static string? AlertIn(string text)
        => text.Contains(BrokenAlert, StringComparison.Ordinal) ? BrokenAlert
           : text.Contains(StampAlert, StringComparison.Ordinal) ? StampAlert
           : null;

    /// <summary>Oltre questo numero di firmatari si dice "A e da altre N persone".</summary>
    private const int MaxNamedSigners = 3;

    public static SignatureSentence? Describe(
        IReadOnlyList<SignatureInfo> signatures, IReadOnlyList<TimestampInfo> timestamps)
    {
        var stamp = DescribeTimestamps(timestamps);
        if (signatures.Count == 0)
        {
            // Documento non firmato dentro un file con marca temporale (.tsd di un PDF).
            return stamp is null ? null : new SignatureSentence(stamp.Alone, stamp.Tone);
        }

        var many = signatures.Count > 1;
        var broken = signatures.Count(s => s.Integrity == SignatureIntegrity.Broken);
        var notCheckable = signatures.Any(s => s.Integrity == SignatureIntegrity.NotCheckable);
        var unqualified = signatures.Any(s => s.IsQualified != true);
        var expired = signatures.Any(s => s.CertificateValidAtSigning == false);

        if (!many && broken == 1)
        {
            // Una sola firma e non corrisponde: solo la frase grave, senza altro.
            return new SignatureSentence(BrokenSentence, SignatureTone.Error);
        }

        var names = signatures
            .Select(s => FormatName(s.SignerName))
            .Where(n => n is not null)
            .Select(n => n!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var unnamed = signatures.Count(s => FormatName(s.SignerName) is null);

        var text = new StringBuilder(WhoSigned(signatures, names, unnamed));

        if (broken > 0)
        {
            // Più firme e almeno una non corrisponde: i nomi restano, poi solo
            // la frase grave. Il resto (certificati, marca) non conta più.
            return new SignatureSentence(
                names.Count > 0 ? text.Append(' ').Append(BrokenSentence).ToString() : BrokenSentence,
                SignatureTone.Error);
        }

        var info = notCheckable || unqualified || expired;
        if (notCheckable)
        {
            text.Append(many
                ? " Non è stato possibile controllare tutte le firme."
                : " Non è stato possibile controllare se la firma corrisponde al documento.");
        }
        else if (names.Count > 0)
        {
            text.Append(many ? " Le firme corrispondono al documento." : " La firma corrisponde al documento.");
        }

        // Prima la buona notizia (anche la marca temporale che corrisponde),
        // poi la nota: chi legge trova subito che il documento è a posto.
        if (stamp is { Tone: SignatureTone.Ok })
        {
            text.Append(' ').Append(stamp.Appended);
        }

        // Un certificato non qualificato (aziendale, fatto in casa, o che non
        // lo dice) o scaduto alla firma è un'informazione, non un allarme: la
        // firma corrisponde, e per leggere e stampare non cambia nulla.
        if (unqualified || expired)
        {
            var subject = many ? "Almeno un certificato" : "Il certificato";
            const string NotQualified = "non è di tipo qualificato";
            const string WasExpired = "era scaduto quando è stato firmato";
            var joiner = many ? " o " : " ed ";
            var reason = (unqualified, expired) switch
            {
                (true, true) => $"{NotQualified}{joiner}{WasExpired}",
                (true, false) => NotQualified,
                _ => WasExpired
            };
            text.Append($" {subject} {reason}{NothingChanges}");
        }

        var tone = info ? SignatureTone.Info : SignatureTone.Ok;
        if (stamp is { Tone: not SignatureTone.Ok })
        {
            text.Append(' ').Append(stamp.Appended);
            tone = stamp.Tone == SignatureTone.Error ? SignatureTone.Error : SignatureTone.Info;
        }

        return new SignatureSentence(text.ToString(), tone);
    }

    /// <summary>
    /// "Firmato da A il gg/mm/aaaa.", "Firmato da A, B e C.", "Firmato da A e
    /// da altre N persone."; senza nomi "Il documento è firmato digitalmente.".
    /// Fino a tre firmatari si dicono tutti per nome; la data solo con una firma.
    /// </summary>
    private static string WhoSigned(IReadOnlyList<SignatureInfo> signatures, List<string> names, int unnamed)
    {
        if (names.Count == 0)
        {
            return "Il documento è firmato digitalmente.";
        }

        var people = names.Count + unnamed;
        var text = new StringBuilder("Firmato da ");
        if (people == 1)
        {
            text.Append(names[0]);
            if (signatures.Count == 1 && signatures[0].SigningTime is { } when)
            {
                text.Append(" il ").Append(FormatDate(when));
            }
        }
        else if (people <= MaxNamedSigners)
        {
            if (unnamed == 0)
            {
                text.Append(string.Join(", ", names.Take(names.Count - 1))).Append(" e ").Append(names[^1]);
            }
            else
            {
                text.Append(string.Join(", ", names)).Append(Others(unnamed));
            }
        }
        else
        {
            text.Append(names[0]).Append(Others(people - 1));
        }

        return text.Append('.').ToString();

        static string Others(int count) => count == 1 ? " e da un'altra persona" : $" e da altre {count} persone";
    }

    /// <summary>Le due forme della frase sulla marca: dopo quella sulle firme, o da sola.</summary>
    private sealed record StampSentence(string Appended, string Alone, SignatureTone Tone);

    /// <summary>
    /// Una marca che non corrisponde prevale su tutto; poi la data della prima
    /// marca controllata (la più vecchia); se nessuna è controllata, la data con
    /// l'avviso che non si può controllare; senza date, solo l'avviso. Null se
    /// non ci sono marche.
    /// </summary>
    private static StampSentence? DescribeTimestamps(IReadOnlyList<TimestampInfo> timestamps)
    {
        if (timestamps.Any(t => t.MatchesContent == false))
        {
            const string NotMatching = StampAlert + " " + ErrorAdvice;
            return new StampSentence(NotMatching, NotMatching, SignatureTone.Error);
        }

        // Solo una marca controllata (corrisponde) permette la frase tranquilla,
        // e solo lei si chiama "data certa".
        var checkedTimes = timestamps
            .Where(t => t.MatchesContent == true && t.Time is not null)
            .Select(t => t.Time!.Value).ToList();
        if (checkedTimes.Count > 0)
        {
            var checkedDay = FormatDate(checkedTimes.Min());
            return new StampSentence(
                $"Con data certa (marca temporale) del {checkedDay}.",
                $"Il documento ha una data certa (marca temporale) del {checkedDay}.",
                SignatureTone.Ok);
        }

        var times = timestamps.Where(t => t.Time is not null).Select(t => t.Time!.Value).ToList();
        if (times.Count == 0)
        {
            if (timestamps.Count == 0)
            {
                return null;
            }

            // C'è una marca ma non si legge: lo si dice, il riquadro non la nasconde.
            const string NotReadable = "La marca temporale non si può controllare.";
            return new StampSentence(NotReadable, NotReadable, SignatureTone.Info);
        }

        // C'è una data ma nessuna marca si è potuta controllare (per esempio
        // manca il certificato della TSA): la data si dice, con l'avviso.
        const string NotCheckable = ", ma non si può controllare se corrisponde al documento.";
        var day = FormatDate(times.Min());
        return new StampSentence(
            $"Con marca temporale del {day}{NotCheckable}", $"Il documento ha una marca temporale del {day}{NotCheckable}",
            SignatureTone.Info);
    }

    /// <summary>Etichetta della riga sulla firma qualificata, nei dettagli.</summary>
    public const string QualifiedLabel = "Firma qualificata (secondo il certificato)";

    /// <summary>Etichetta della riga sulla corrispondenza della firma, nei dettagli.</summary>
    public const string MatchesLabel = "La firma corrisponde al documento";

    public static IReadOnlyList<SignatureDetailsBlock> Details(
        IReadOnlyList<SignatureInfo> signatures, IReadOnlyList<TimestampInfo> timestamps)
    {
        var blocks = new List<SignatureDetailsBlock>();
        for (var i = 0; i < signatures.Count; i++)
        {
            var s = signatures[i];
            var title = signatures.Count == 1
                ? "Firma"
                : $"Firma {i + 1}" + (s.EnvelopeLevel > 1 ? " (busta interna)" : "");

            var lines = new List<DetailLine>();
            if (FormatName(s.SignerName) is { } name)
            {
                lines.Add(new DetailLine("Firmato da", name));
            }

            if (!string.IsNullOrWhiteSpace(s.TaxCode))
            {
                lines.Add(new DetailLine("Codice fiscale", s.TaxCode!.Trim()));
            }

            if (!string.IsNullOrWhiteSpace(s.Issuer))
            {
                lines.Add(new DetailLine("Rilasciato da", s.Issuer!.Trim()));
            }

            if (s.CertificateValidFrom is { } from && s.CertificateValidTo is { } to)
            {
                lines.Add(new DetailLine("Certificato valido", $"dal {FormatDate(from)} al {FormatDate(to)}"));
            }

            // La data la scrive chi firma: non è una data certa.
            if (s.SigningTime is { } time)
            {
                lines.Add(new DetailLine("Data della firma (indicata da chi ha firmato)", FormatDate(time)));
            }

            // "Qualificata" viene solo dal campo QcCompliance scritto dentro il
            // certificato: nessun elenco ufficiale, nessuna catena. L'etichetta
            // lo dice, e il "Sì" non ha la spunta di un controllo. "No" anche
            // quando il certificato non lo dice.
            lines.Add(s.IsQualified == true
                ? new DetailLine(QualifiedLabel, "Sì")
                : new DetailLine(QualifiedLabel, "No", DetailMark.Info));
            lines.Add(s.Integrity switch
            {
                SignatureIntegrity.Intact => new DetailLine(MatchesLabel, "Sì", DetailMark.Ok, MatchesNote),
                SignatureIntegrity.Broken => new DetailLine(MatchesLabel, "No", DetailMark.Error),
                _ => new DetailLine(MatchesLabel, "Non verificabile", DetailMark.Info)
            });

            blocks.Add(new SignatureDetailsBlock(title, lines));
        }

        for (var i = 0; i < timestamps.Count; i++)
        {
            var t = timestamps[i];
            var lines = new List<DetailLine>();
            if (t.Time is { } time)
            {
                lines.Add(new DetailLine("Data e ora", FormatDateTime(time)));
            }

            if (!string.IsNullOrWhiteSpace(t.Authority))
            {
                lines.Add(new DetailLine("Rilasciata da", t.Authority!.Trim()));
            }

            lines.Add(t.MatchesContent switch
            {
                true => new DetailLine("Corrisponde al documento", "Sì", DetailMark.Ok),
                false => new DetailLine("Corrisponde al documento", "No", DetailMark.Error),
                _ => new DetailLine("Corrisponde al documento", "Non verificabile", DetailMark.Info)
            });

            blocks.Add(new SignatureDetailsBlock(
                timestamps.Count == 1 ? "Marca temporale" : $"Marca temporale {i + 1}", lines));
        }

        return blocks;
    }

    /// <summary>Nomi tutti in maiuscolo diventano "Mario Rossi", "D'Angelo"; gli altri restano come sono.</summary>
    internal static string? FormatName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = name.Trim();
        if (trimmed.Any(char.IsLower))
        {
            return trimmed;
        }

        var sb = new StringBuilder(trimmed.Length);
        var startOfWord = true;
        foreach (var c in trimmed.ToLower(CultureInfo.GetCultureInfo("it-IT")))
        {
            sb.Append(startOfWord ? char.ToUpper(c, CultureInfo.GetCultureInfo("it-IT")) : c);
            startOfWord = c is ' ' or '\'' or '’' or '-';
        }

        return sb.ToString();
    }

    /// <summary>
    /// Chi ha firmato, per i nomi dei file: "Cognome Nome" con le iniziali
    /// maiuscole se il certificato li separa, altrimenti il nome com'è scritto.
    /// Prende la prima firma con un nome, partendo dalla busta più esterna.
    /// </summary>
    internal static string? SignerForFileName(IReadOnlyList<SignatureInfo>? signatures)
    {
        foreach (var s in (signatures ?? []).OrderBy(x => x.EnvelopeLevel))
        {
            var name = !string.IsNullOrWhiteSpace(s.GivenName) && !string.IsNullOrWhiteSpace(s.Surname)
                ? FormatName(s.Surname!.Trim() + " " + s.GivenName!.Trim())
                : FormatName(s.SignerName);
            if (name is not null)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>Giorno della firma più esterna, nell'ora italiana, come aaaa-mm-gg; null se non c'è.</summary>
    internal static string? SigningDayForFileName(IReadOnlyList<SignatureInfo>? signatures)
        => (signatures ?? []).Where(s => s.SigningTime is not null)
            .OrderBy(s => s.EnvelopeLevel).FirstOrDefault()?.SigningTime is { } time
            ? InItaly(time).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;

    private static readonly Lazy<TimeZoneInfo> Italy = new(() =>
    {
        foreach (var id in new[] { "Europe/Rome", "W. Europe Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.Local;
    });

    private static string FormatDate(DateTime value)
        => InItaly(value).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string FormatDateTime(DateTime value)
        => InItaly(value).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Le date si leggono in UTC; si mostrano con l'ora italiana.</summary>
    internal static DateTime InItaly(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
        return TimeZoneInfo.ConvertTimeFromUtc(utc, Italy.Value);
    }
}
