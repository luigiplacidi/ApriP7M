namespace ApriP7M.Core.Batch;

/// <summary>Riepilogo di una conversione in blocco: tutte le righe e i conteggi.</summary>
public sealed class BatchConversionResult
{
    public static readonly BatchConversionResult Empty =
        new() { Items = Array.Empty<BatchItemResult>() };

    public required IReadOnlyList<BatchItemResult> Items { get; init; }

    /// <summary>
    /// true se l'utente ha annullato: le righe presenti sono il lavoro già
    /// svolto, i file non ancora elaborati non compaiono.
    /// </summary>
    public bool Canceled { get; init; }

    /// <summary>
    /// PDF esclusi perché si trovano nella cartella di destinazione (o in una
    /// sua sottocartella): sono con ogni probabilità i PDF prodotti da una
    /// conversione precedente. Non sono stati aperti, non compaiono fra le
    /// righe (vedi <see cref="BatchConverter.IsInDestination"/>).
    /// </summary>
    public int ExcludedInDestinationCount { get; init; }

    /// <summary>
    /// true se in questo giro i documenti già convertiti si saltavano (c'era
    /// una storia, vedi <see cref="BatchConversionOptions.IsAlreadyConverted"/>):
    /// ripetendo la conversione con le stesse impostazioni quelli già pronti
    /// non vengono rifatti. Serve al consiglio dell'esito
    /// (<see cref="BatchOutcome.ProblemAdvice"/>).
    /// </summary>
    public bool SkipsAlreadyConverted { get; init; }

    public int TotalCount => Items.Count;

    public int SucceededCount => Count(BatchItemStatus.Converted);

    /// <summary>Saltati per qualsiasi motivo tranne "già convertito".</summary>
    public int SkippedCount => Count(BatchItemStatus.Skipped);
    public int FailedCount => Count(BatchItemStatus.Failed);
    public int AlreadyConvertedCount => Count(BatchItemStatus.AlreadyConverted);

    private int Count(BatchItemStatus status)
    {
        var n = 0;
        foreach (var item in Items)
        {
            if (item.Status == status)
            {
                n++;
            }
        }
        return n;
    }
}

/// <summary>Avanzamento della conversione, un aggiornamento per file elaborato.</summary>
/// <param name="Processed">
/// File già elaborati (non documenti prodotti).
/// </param>
/// <param name="Total">
/// File da elaborare in tutto, esclusi i PDF già nella cartella di destinazione.
/// </param>
/// <param name="CurrentFile">Percorso del file appena elaborato.</param>
/// <param name="LastResult">Ultimo esito registrato per quel file.</param>
/// <param name="Phase">
/// Che cosa si sta facendo: il controllo preliminare dei documenti già fatti
/// (solo con "accanto ai file originali") o la conversione. Di solito la conversione.
/// </param>
public sealed record BatchProgress(
    int Processed,
    int Total,
    string CurrentFile,
    BatchItemResult? LastResult,
    BatchPhase Phase = BatchPhase.Converting);

/// <summary>Fase di una conversione in blocco, per l'avanzamento.</summary>
public enum BatchPhase
{
    /// <summary>Conversione dei documenti: la fase di sempre.</summary>
    Converting = 0,

    /// <summary>
    /// Controllo preliminare dei documenti già convertiti nelle loro cartelle
    /// (solo con <see cref="OutputLocation.NextToOriginals"/> e una storia):
    /// non scrive nulla.
    /// </summary>
    Checking = 1
}
