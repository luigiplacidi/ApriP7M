using System.Globalization;
using System.Text.RegularExpressions;
using ApriP7M.Core.Signatures;

namespace ApriP7M.Core.Batch;

/// <summary>Una riga del rapporto: un documento del giro, con solo nomi di file (mai cartelle).</summary>
public sealed record BatchReportRow(
    string Outcome, string SourceFile, string? CreatedFile, string? SignedBy,
    string? SigningDate, string? SignatureMatches, string? Note);

/// <summary>Il rapporto di un giro di conversione, pronto da scrivere in CSV o in PDF.</summary>
public sealed record BatchReport(
    DateTime CreatedLocal, string SourceLabel, string CountsLine, IReadOnlyList<BatchReportRow> Rows);

/// <summary>
/// Trasforma l'esito di un giro nel rapporto da salvare. Una riga per documento,
/// come nella pagina. I doppioni ci sono, con l'esito "Doppione": nella pagina
/// sono solo un conteggio, ma chi stampa il rapporto per il cliente deve poter
/// vedere che quel file non è stato dimenticato. I conteggi sono quelli della
/// pagina (<see cref="BatchOutcome"/>). Funzione pura: nessun accesso al disco.
/// </summary>
public static class BatchReportBuilder
{
    public const string DuplicateLabel = "Doppione";

    public static BatchReport From(BatchConversionResult result, string sourceLabel, DateTime nowLocal)
    {
        ArgumentNullException.ThrowIfNull(result);

        var counts = string.Join(" · ", BatchOutcome.For(result).CountParts);
        var rows = result.Items.Select(ToRow).ToList();
        // Solo il nome della cartella o del file di partenza, mai il percorso.
        var label = FileName((sourceLabel ?? "").Trim().TrimEnd('\\', '/'));
        return new BatchReport(nowLocal, label, counts, rows);
    }

    private static BatchReportRow ToRow(BatchItemResult item)
    {
        var signatures = item.Signatures ?? [];
        var signers = signatures
            .Select(s => SignatureSummary.FormatName(s.SignerName))
            .Where(n => n is not null)
            .Select(n => n!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var outermost = signatures
            .Where(s => s.SigningTime is not null)
            .OrderBy(s => s.EnvelopeLevel)
            .FirstOrDefault();

        return new BatchReportRow(
            item.IsDuplicate ? DuplicateLabel : BatchStatusText.Label(item.Status),
            SourceName(item),
            string.IsNullOrEmpty(item.OutputPath) ? null : FileName(item.OutputPath),
            signatures.Count == 0 ? "" : string.Join(", ", signers),
            outermost?.SigningTime is { } time
                ? SignatureSummary.InItaly(time).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                : "",
            Matches(signatures),
            item.ErrorMessage is null ? null : StripFolders(item.ErrorMessage));
    }

    private static readonly Regex PathLike = new(@"[^\s""']*[\\/][^\s""'\\/]*", RegexOptions.Compiled);

    private static readonly Regex FileLikeEnd = new(@"\.[A-Za-z0-9]*[A-Za-z][A-Za-z0-9]*$", RegexOptions.Compiled);

    // Le note possono nominare una voce dentro uno ZIP con le sue cartelle: del
    // percorso resta l'ultimo pezzo. Sono percorsi solo i pezzi di testo con una
    // barra rovesciata, oppure con "/" e un nome di file in fondo (".xml",
    // ".p7m"): date come 23/06/2026, "e/o" o "n. 12/A" restano come sono.
    private static string StripFolders(string note)
        => PathLike.Replace(note, m =>
        {
            var token = m.Value;
            var last = token[(token.LastIndexOfAny(['/', '\\']) + 1)..];
            if (token.Contains('\\'))
            {
                return last;
            }

            var name = last.TrimEnd('.', ',', ';', ':', '!', '?', ')');
            return FileLikeEnd.IsMatch(name) ? last : token;
        });

    /// <summary>"La firma corrisponde" quando le firme sono intatte ma un certificato non è di tipo qualificato.</summary>
    public const string MatchesNotQualified = "Sì (certificato non qualificato)";

    // "Sì" solo se tutte le firme corrispondono, "No" se una non corrisponde.
    // Una firma intatta con un certificato non qualificato corrisponde lo stesso
    // (Matches guarda solo l'integrità): il rapporto lo dice con le stesse
    // parole del riquadro della firma ("non è di tipo qualificato").
    private static string Matches(IReadOnlyList<SignatureInfo> signatures)
    {
        if (signatures.Count == 0)
        {
            return "";
        }

        if (signatures.Any(s => s.Integrity == SignatureIntegrity.Broken))
        {
            return "No";
        }

        if (!signatures.All(s => s.Integrity == SignatureIntegrity.Intact))
        {
            return "Non verificabile";
        }

        return signatures.All(s => s.IsQualified == true) ? "Sì" : MatchesNotQualified;
    }

    // Per un archivio ZIP si aggiunge il documento dentro, altrimenti più righe
    // sembrerebbero lo stesso file.
    private static string SourceName(BatchItemResult item)
    {
        var name = FileName(item.SourcePath);
        return name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.DocumentName)
            ? name + " › " + FileName(item.DocumentName)
            : name;
    }

    // Separiamo su entrambi i separatori: non dipende dal sistema su cui girano i test.
    internal static string FileName(string path)
    {
        var separator = path.LastIndexOfAny(['/', '\\']);
        return separator >= 0 ? path[(separator + 1)..] : path;
    }
}
