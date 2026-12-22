using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ApriP7M.Core.Privacy;

namespace ApriP7M.Core.Diagnostics;

/// <summary>
/// Testo del rapporto di crash: tipo, codice, messaggio e stack dell'errore,
/// con versione dell'app e di Windows. Percorsi e nomi di file vengono tolti
/// (SafeLogger.Redact); nessun contenuto di documenti entra mai qui.
/// L'utente lo vede per intero prima di decidere se mandarlo.
/// </summary>
public static class CrashReport
{
    /// <summary>Righe di stack tenute per ogni eccezione: bastano a trovare il punto.</summary>
    public const int MaxStackLines = 25;

    private const int MaxInnerDepth = 3;

    /// <summary>
    /// Si chiede all'utente di mandare il rapporto solo per gli errori che fanno
    /// cadere l'app: quelli gestiti (l'app resta aperta) vanno solo nel registro.
    /// </summary>
    public static bool ShouldAskToSend(string source) => source == "AppDomain";

    public static string Format(Exception? ex, string source, string appVersion, string windowsVersion, DateTime utcNow)
    {
        var text = new StringBuilder();
        AppendHeader(text, appVersion, windowsVersion, utcNow);
        text.Append("origine: ").Append(source).Append('\n');

        if (ex is null)
        {
            text.Append("eccezione sconosciuta (nessun dettaglio disponibile)\n");
            return text.ToString();
        }

        AppendException(text, ex, prefix: "");
        var inner = ex.InnerException;
        for (var depth = 0; inner is not null && depth < MaxInnerDepth; depth++, inner = inner.InnerException)
        {
            AppendException(text, inner, prefix: "causa: ");
        }

        return text.ToString();
    }

    /// <param name="recentLog">
    /// Ultime righe di crash.log già scritte nella sessione precedente (già
    /// passate da SafeLogger.Redact quando sono state registrate): un indizio
    /// in più su cosa stava succedendo, senza aggiungere nuove fonti di dati.
    /// </param>
    public static string FormatUncleanExit(string appVersion, string windowsVersion, DateTime utcNow, string? recentLog = null)
    {
        var text = new StringBuilder();
        AppendHeader(text, appVersion, windowsVersion, utcNow);
        text.Append("L'app si è chiusa senza passare dalla chiusura normale e senza lasciare dettagli: ")
            .Append("può essere un errore fuori dal codice dell'app, oppure una chiusura da Gestione attività ")
            .Append("o da un aggiornamento.\n");

        if (!string.IsNullOrEmpty(recentLog))
        {
            // Ripulite di nuovo qui: il file può venire da una versione con un filtro più largo.
            var clean = string.Join('\n', recentLog.Split('\n').Select(SanitizeLogLine));
            text.Append("Ultimi errori registrati:\n").Append(clean).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>
    /// Una riga di stack è "at Metodo(...) in percorso:line N". Si toglie solo il
    /// percorso: la firma del metodo non contiene dati dell'utente, e passata a
    /// Redact perdeva i namespace come "Pdf" o "Xml", scambiati per nomi di file.
    /// </summary>
    public static string RedactFrame(string line)
    {
        var at = line.IndexOf(" in ", StringComparison.Ordinal);
        if (at < 0)
        {
            return line;
        }

        // Dopo " in " c'è il percorso del sorgente (con il nome utente, a volte):
        // si butta per intero e si tiene solo il numero di riga.
        var lineNumber = Regex.Match(line[at..], @":line \d+\s*$");
        return line[..at] + (lineNumber.Success ? " " + lineNumber.Value.TrimEnd() : "");
    }

    /// <summary>
    /// Una riga per errore per crash.log: ora, origine, tipo, messaggio ripulito
    /// e primo frame dello stack. Mai nomi di file né valori del documento.
    /// </summary>
    public static string FormatLogLine(string source, Exception? ex, DateTime utcNow)
    {
        var type = ex?.GetType().Name ?? "Unknown";
        var message = SafeLogger.Redact(ex?.Message ?? "").ReplaceLineEndings(" ");
        var frame = ex?.StackTrace?
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault()?.Trim();

        var line = $"{utcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}Z [{source}] {type}: {message}";
        if (!string.IsNullOrEmpty(frame))
        {
            line += $" | {RedactFrame(frame)}";
        }

        return line;
    }

    /// <summary>
    /// Ripulisce di nuovo una riga di crash.log letta dal disco: può averla
    /// scritta una versione precedente con un filtro meno severo.
    /// </summary>
    public static string SanitizeLogLine(string line)
    {
        const string separator = " | ";
        var at = line.IndexOf(separator, StringComparison.Ordinal);
        return at < 0
            ? SafeLogger.Redact(line)
            : SafeLogger.Redact(line[..at]) + separator + RedactFrame(line[(at + separator.Length)..]);
    }

    private static void AppendHeader(StringBuilder text, string appVersion, string windowsVersion, DateTime utcNow)
    {
        text.Append("Apri P7M ").Append(appVersion)
            .Append(" · Windows ").Append(windowsVersion).Append('\n')
            .Append(utcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append("Z\n");
    }

    private static void AppendException(StringBuilder text, Exception ex, string prefix)
    {
        text.Append(prefix)
            .Append(ex.GetType().Name)
            .Append(" (0x").Append(ex.HResult.ToString("X8", CultureInfo.InvariantCulture)).Append("): ")
            .Append(SafeLogger.Redact(ex.Message))
            .Append('\n');

        var lines = (ex.StackTrace ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Take(MaxStackLines);

        foreach (var line in lines)
        {
            text.Append("   ").Append(RedactFrame(line)).Append('\n');
        }
    }
}
