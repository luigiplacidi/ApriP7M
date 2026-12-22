using ApriP7M.Core.Ui;
using ApriP7M.Core.Signatures;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Colore dell'esito. Verde se almeno un documento è pronto (anche se altri
/// non si sono convertiti o sono stati saltati: quelli si elencano in un
/// blocco neutro); ocra solo se la conversione è stata interrotta o ci sono
/// firme che non corrispondono, o se niente è nuovo ma i documenti di prima
/// sono già pronti ("Nessun PDF nuovo"); rosso solo se nessun documento è pronto.
/// </summary>
public enum BatchOutcomeSeverity
{
    Success = 0,
    Warning = 1,
    Error = 2
}

/// <summary>
/// Esito di una conversione in blocco come lo vede chi la usa: titolo, colore,
/// conteggi in una riga e quali righe sono problemi da elencare. Decisione
/// pura: la pagina la mostra così com'è.
/// </summary>
public sealed class BatchOutcome
{
    public required string Title { get; init; }

    public required BatchOutcomeSeverity Severity { get; init; }

    /// <summary>Conteggi da unire con " · ", es. "3 convertiti", "1 saltato".</summary>
    public required IReadOnlyList<string> CountParts { get; init; }

    /// <summary>Saltati per un motivo da far vedere (non archivio vuoto, non doppione).</summary>
    public int OtherSkippedCount { get; init; }

    /// <summary>Documenti saltati perché stessa fattura di un altro file di questo giro.</summary>
    public int DuplicateCount { get; init; }

    /// <summary>
    /// Documenti convertiti con almeno una firma che non corrisponde al
    /// documento: il file potrebbe essere stato modificato dopo la firma. Sono
    /// problemi "da controllare", anche se il PDF c'è.
    /// </summary>
    public int BrokenSignatureCount { get; init; }

    /// <summary>Documenti firmati salvati com'è perché non sono PDF: solo un conteggio.</summary>
    public int SavedAsIsCount { get; init; }

    /// <summary>
    /// Documenti con il PDF pronto ma senza il documento originale chiesto
    /// (vedi <see cref="BatchItemResult.OriginalNotSaved"/>): problemi da controllare.
    /// </summary>
    public int OriginalNotSavedCount { get; init; }

    /// <summary>true se fra i problemi ci sono documenti convertiti ma da controllare.</summary>
    public bool HasDocumentsToCheck => BrokenSignatureCount > 0 || OriginalNotSavedCount > 0;

    /// <summary>
    /// true se ci sono righe da guardare (quelle di <see cref="IsProblem"/>):
    /// documenti non convertiti, saltati o da controllare. Con
    /// <see cref="BatchOutcomeSeverity.Success"/> si mostrano in un blocco
    /// neutro dentro l'esito, senza il riempimento ocra.
    /// </summary>
    public bool HasRowsToReview { get; init; }

    /// <summary>Titolo dell'elenco delle righe da guardare.</summary>
    public string ProblemListTitle => HasDocumentsToCheck ? ToCheckListTitle : NotConvertedListTitle;

    /// <summary>
    /// Consiglio da mostrare sotto l'elenco, solo quando è vero; null altrimenti.
    /// Con almeno un file illeggibile o rovinato (<see cref="BatchFailureKind.Unreadable"/>)
    /// si consiglia di riscaricarlo: la seconda parte ("quelli già pronti non
    /// vengono rifatti") c'è solo se è vera con le impostazioni del giro
    /// (<see cref="BatchConversionResult.SkipsAlreadyConverted"/>). Con un PDF
    /// che non si è potuto scrivere (<see cref="BatchFailureKind.Destination"/>)
    /// si consiglia di controllare la cartella. Per gli altri motivi (fattura
    /// semplificata, PDF non disegnabile…) riscaricare non serve: niente.
    /// </summary>
    public string? ProblemAdvice { get; init; }

    public const string NotConvertedListTitle = "Documenti non convertiti";

    public const string ToCheckListTitle = "Documenti da controllare";

    /// <summary>Consiglio quando ripetere la conversione rifà tutto.</summary>
    public const string RetryAdvice = "Prova a scaricare di nuovo questi file e riconvertili.";

    /// <summary>Consiglio quando un PDF non si è potuto scrivere nella cartella.</summary>
    public const string DestinationAdvice =
        "Controlla che la cartella dei PDF si possa usare e che ci sia spazio, poi riprova.";

    /// <summary>Consiglio quando ripetere la conversione salta i documenti già pronti.</summary>
    public const string RetryAdviceAlreadyDoneSkipped =
        "Prova a scaricare di nuovo questi file e riconvertili: quelli già pronti non vengono rifatti.";

    /// <summary>Etichetta delle righe con la firma che non corrisponde, nell'elenco dei problemi.</summary>
    public const string ToCheckLabel = "Da controllare";

    /// <summary>Spiegazione delle righe con la firma che non corrisponde.</summary>
    public const string BrokenSignatureMessage =
        "La firma non corrisponde al documento: il file potrebbe essere stato modificato dopo la firma.";

    /// <summary>
    /// Nota da aggiungere quando l'elenco per Excel è stato scritto e alcuni
    /// documenti erano già stati convertiti prima: l'elenco non li comprende.
    /// Null se non ce ne sono.
    /// </summary>
    public string? CsvOmissionNote { get; init; }

    /// <summary>
    /// true se la riga va elencata fra i problemi. Non lo sono i già
    /// convertiti, gli archivi senza fatture, i doppioni (la stessa fattura in più file, il .xml.p7m accanto
    /// al suo .xml, lo ZIP dell'Agenzia accanto alla cartella estratta: il
    /// caso più comune e innocuo, e il PDF c'è già) e i documenti salvati
    /// com'è. Lo sono invece i convertiti con una firma che non corrisponde.
    /// </summary>
    public static bool IsProblem(BatchItemResult item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return item.Status is BatchItemStatus.Failed || IsOtherSkip(item) || IsToCheck(item);
    }

    /// <summary>Etichetta della riga nell'elenco dei problemi ("Non convertito", "Saltato", "Da controllare").</summary>
    public static string ProblemLabel(BatchItemResult item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return IsToCheck(item) ? ToCheckLabel : BatchStatusText.Label(item.Status);
    }

    /// <summary>Spiegazione della riga nell'elenco dei problemi.</summary>
    public static string ProblemMessage(BatchItemResult item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var parts = new List<string>(2);
        if (HasBrokenSignature(item))
        {
            parts.Add(BrokenSignatureMessage);
        }
        if (!HasBrokenSignature(item) || IsOriginalNotSaved(item))
        {
            parts.Add(item.ErrorMessage ?? string.Empty);
        }

        return string.Join(" ", parts.Where(p => p.Length > 0));
    }

    /// <summary>
    /// true se la riga è un problema grave: il documento c'è, ma una firma non
    /// corrisponde. Nell'elenco ha l'icona rossa; le altre righe (non
    /// convertiti, saltati, originali non salvati) hanno quella ocra.
    /// </summary>
    public static bool IsSevereProblem(BatchItemResult item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return HasBrokenSignature(item);
    }

    // Convertito, ma da controllare: firma che non corrisponde o originale non salvato.
    private static bool IsToCheck(BatchItemResult item) => HasBrokenSignature(item) || IsOriginalNotSaved(item);

    private static bool IsOriginalNotSaved(BatchItemResult item)
        => item.Status == BatchItemStatus.Converted && item.OriginalNotSaved;

    /// <summary>
    /// Convertito, ma con almeno una firma che non corrisponde al documento.
    /// Solo i convertiti in questo giro: un già convertito è stato segnalato
    /// la volta in cui è stato fatto.
    /// </summary>
    private static bool HasBrokenSignature(BatchItemResult item)
        => item.Status == BatchItemStatus.Converted
           && item.Signatures.Any(s => s.Integrity == SignatureIntegrity.Broken);

    private static bool IsOtherSkip(BatchItemResult item)
        => item.Status == BatchItemStatus.Skipped && !item.IsEmptyArchive && !item.IsDuplicate;

    public static BatchOutcome For(BatchConversionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var otherSkipped = result.Items.Count(IsOtherSkip);
        var duplicates = result.Items.Count(i => i.IsDuplicate);
        var broken = result.Items.Count(HasBrokenSignature);
        var savedAsIs = result.Items.Count(i => i.Status == BatchItemStatus.Converted && i.SavedAsIs);
        var originalNotSaved = result.Items.Count(IsOriginalNotSaved);

        // "PDF pronti" solo se sono davvero tutti PDF: con documenti salvati
        // com'è (Word, testo…) si dice "documenti".
        var ready = savedAsIs > 0 ? "documenti" : "PDF";
        var readyOne = savedAsIs > 0 ? "documento pronto" : "PDF pronto";

        // "Già tutti convertiti" non è un problema da segnalare in rosso: è solo
        // il caso in cui non c'era niente di nuovo da fare.
        var alreadyAllConverted = result.SucceededCount == 0 && result.AlreadyConvertedCount > 0
                                  && result.FailedCount == 0 && otherSkipped == 0;

        string title;
        BatchOutcomeSeverity severity;
        if (result.Canceled)
        {
            title = result.SucceededCount == 1
                ? $"Conversione interrotta: 1 {readyOne}, già salvato."
                : $"Conversione interrotta: {result.SucceededCount} {ready} pronti, già salvati.";
            severity = BatchOutcomeSeverity.Warning;
        }
        else if (alreadyAllConverted)
        {
            title = "Questi documenti erano già tutti convertiti.";
            severity = BatchOutcomeSeverity.Success;
        }
        else if (result.SucceededCount == 0 && result.AlreadyConvertedCount > 0)
        {
            // Si è rifatta la conversione e il file rotto è ancora rotto, ma i
            // documenti di prima sono pronti: niente rosso, da guardare.
            title = "Nessun PDF nuovo";
            severity = BatchOutcomeSeverity.Warning;
        }
        else if (result.SucceededCount == 0)
        {
            // Rosso solo quando non c'è proprio niente di pronto.
            title = "Nessun PDF creato";
            severity = BatchOutcomeSeverity.Error;
        }
        else
        {
            title = result.SucceededCount == 1
                ? $"Finito: 1 {readyOne}"
                : $"Finito: {result.SucceededCount} {ready} pronti";

            // Almeno un documento è pronto: è andato bene. I non convertiti, i
            // saltati e gli originali non salvati si guardano nell'elenco, senza
            // ocra. L'ocra resta per le firme che non corrispondono.
            severity = broken > 0 ? BatchOutcomeSeverity.Warning : BatchOutcomeSeverity.Success;
        }

        // I salvati com'è hanno la loro riga: qui solo quelli diventati PDF.
        var parts = new List<string> { Plural(result.SucceededCount - savedAsIs, "convertito", "convertiti") };
        if (savedAsIs > 0)
        {
            parts.Add(Plural(savedAsIs, "salvato com'è (non è un PDF)", "salvati com'è (non sono PDF)"));
        }
        if (broken > 0)
        {
            parts.Add(Plural(broken,
                "firma da controllare: non corrisponde al documento",
                "firme da controllare: non corrispondono al documento"));
        }
        if (originalNotSaved > 0)
        {
            parts.Add(Plural(originalNotSaved,
                "documento originale non salvato (il PDF c'è)",
                "documenti originali non salvati (i PDF ci sono)"));
        }
        if (result.AlreadyConvertedCount > 0)
        {
            parts.Add(Plural(result.AlreadyConvertedCount, "già fatto prima, non rifatto", "già fatti prima, non rifatti"));
        }
        if (otherSkipped > 0)
        {
            parts.Add(Plural(otherSkipped, "saltato", "saltati"));
        }
        if (result.FailedCount > 0)
        {
            parts.Add(Plural(result.FailedCount, "non convertito", "non convertiti"));
        }

        // Uno ZIP senza fatture dentro (vuoto, o scaricato dalla cartella
        // Download insieme a tanti altri) non è un problema: solo un conteggio.
        var emptyArchiveCount = result.Items.Count(i => i.IsEmptyArchive);
        if (emptyArchiveCount > 0)
        {
            parts.Add(Plural(emptyArchiveCount, "archivio senza fatture ignorato", "archivi senza fatture ignorati"));
        }

        // Anche i doppioni sono solo un conteggio: niente giallo, niente elenco.
        if (duplicates > 0)
        {
            parts.Add(Plural(duplicates,
                "doppione ignorato (stessa fattura in più file)",
                "doppioni ignorati (stessa fattura in più file)"));
        }

        var already = result.AlreadyConvertedCount;
        return new BatchOutcome
        {
            Title = title,
            Severity = severity,
            CountParts = parts,
            OtherSkippedCount = otherSkipped,
            DuplicateCount = duplicates,
            BrokenSignatureCount = broken,
            SavedAsIsCount = savedAsIs,
            OriginalNotSavedCount = originalNotSaved,
            HasRowsToReview = result.Items.Any(IsProblem),
            ProblemAdvice = AdviceFor(result),
            CsvOmissionNote = already switch
            {
                0 => null,
                1 => "L'Elenco fatture per Excel comprende solo le fatture convertite ora: il documento già convertito prima non c'è.",
                _ => $"L'Elenco fatture per Excel comprende solo le fatture convertite ora: {ItalianCountText.Plural(already, "documenti")} già convertiti prima non ci sono."
            }
        };
    }

    private static string? AdviceFor(BatchConversionResult result)
    {
        bool Any(BatchFailureKind kind)
            => result.Items.Any(i => i.Status == BatchItemStatus.Failed && i.FailureKind == kind);

        var parts = new List<string>(2);
        if (Any(BatchFailureKind.Unreadable))
        {
            parts.Add(result.SkipsAlreadyConverted ? RetryAdviceAlreadyDoneSkipped : RetryAdvice);
        }

        if (Any(BatchFailureKind.Destination))
        {
            parts.Add(DestinationAdvice);
        }

        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private static string Plural(int count, string one, string many)
        => count == 1 ? $"1 {one}" : $"{count} {many}";
}
