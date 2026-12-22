namespace ApriP7M.Core.Privacy;

/// <summary>
/// Nome e pulizia delle cartelle temporanee dell'anteprima ("anteprima-{pid}-{guid}").
/// La cartella temporanea è condivisa tra le copie dell'app: con il PID nel nome,
/// una seconda copia all'avvio cancella solo ciò che non appartiene a un processo vivo.
/// </summary>
public static class PreviewFolderNaming
{
    public const string Prefix = "anteprima-";

    public static string NewName(int processId, Guid id)
        => $"{Prefix}{processId}-{id:N}";

    /// <summary>
    /// Vero se la cartella va cancellata all'avvio: è nostra (formato giusto) e non
    /// appartiene né a questo processo né a un altro ancora vivo. Di un processo
    /// vivo ci si fida a ogni età: l'unico segno di un numero riusato da Windows è
    /// che quel processo sia partito dopo l'ultima modifica della cartella.
    /// </summary>
    /// <param name="processStartUtc">
    /// Quando è partito il processo (null se non si riesce a saperlo: nel dubbio
    /// la cartella resta).
    /// </param>
    public static bool ShouldDelete(
        string folderName,
        int currentProcessId,
        Func<int, bool> isProcessAlive,
        DateTime lastWriteUtc,
        DateTime nowUtc,
        Func<int, DateTime?>? processStartUtc = null)
    {
        if (!TryParse(folderName, out var pid))
        {
            return false; // non è una cartella nostra: mai toccata
        }

        if (pid is null)
        {
            return true; // formato delle versioni precedenti: nessun proprietario
        }

        if (pid == currentProcessId)
        {
            return false;
        }

        if (!isProcessAlive(pid.Value))
        {
            return true;
        }

        var started = processStartUtc?.Invoke(pid.Value);
        return started is not null && started.Value > lastWriteUtc;
    }

    // Formati riconosciuti: "anteprima-{pid}-{32 cifre esadecimali}" (attuale) e
    // "anteprima-{32 cifre esadecimali}" (precedente, pid nullo). Altro: non nostro.
    private static bool TryParse(string folderName, out int? pid)
    {
        pid = null;
        if (!folderName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = folderName[Prefix.Length..];
        if (IsGuidN(rest))
        {
            return true;
        }

        var dash = rest.IndexOf('-');
        if (dash > 0 && rest[..dash].All(char.IsAsciiDigit) && int.TryParse(rest[..dash], out var parsed)
            && IsGuidN(rest[(dash + 1)..]))
        {
            pid = parsed;
            return true;
        }

        return false;
    }

    private static bool IsGuidN(string text) => text.Length == 32 && text.All(Uri.IsHexDigit);
}
