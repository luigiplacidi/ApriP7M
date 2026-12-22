namespace ApriP7M.Core.Batch;

/// <summary>Come è finita la domanda "Questo archivio contiene N documenti".</summary>
public enum ZipQuestionOutcome { ConvertAll, OpenHere, Cancelled, NotShown }

public enum ZipOpenAction { OpenHere, ConvertAll, Nothing }

/// <summary>
/// Regole della domanda sugli archivi con più documenti. Se la domanda non si
/// può mostrare (per esempio all'avvio da doppio clic, quando la finestra non è
/// ancora pronta) si apre comunque il file: mai "niente".
/// </summary>
public static class ZipOpenDecision
{
    public static bool ShouldAsk(int documentCount) => documentCount > 1;

    public static ZipOpenAction Resolve(ZipQuestionOutcome outcome) => outcome switch
    {
        ZipQuestionOutcome.ConvertAll => ZipOpenAction.ConvertAll,
        ZipQuestionOutcome.Cancelled => ZipOpenAction.Nothing,
        _ => ZipOpenAction.OpenHere
    };
}
