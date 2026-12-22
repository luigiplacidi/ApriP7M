using System.Text.RegularExpressions;

namespace ApriP7M.Core.Privacy;

public enum LogLevel { Debug, Info, Warning, Error }

/// <summary>
/// Logger minimizzato e rispettoso della privacy.
///
/// Regole non negoziabili:
/// - mai contenuto di documenti;
/// - mai nomi file completi né percorsi locali;
/// - solo informazioni tecniche (modulo, fase, codice errore).
///
/// I metodi accettano testo già sanificato dal chiamante. Per sicurezza,
/// <see cref="Redact"/> rimuove percorsi e riduce i nomi file alla sola estensione.
/// </summary>
public sealed class SafeLogger
{
    private readonly Action<LogLevel, string> _sink;

    public SafeLogger(Action<LogLevel, string>? sink = null)
        => _sink = sink ?? ((_, _) => { });

    public void Info(string module, string message) => Write(LogLevel.Info, module, message);
    public void Warning(string module, string message) => Write(LogLevel.Warning, module, message);

    public void Error(string module, string stage, ErrorCode code, string message)
        => Write(LogLevel.Error, module, $"stage={stage} code={(int)code}:{code} {Redact(message)}");

    public void Exception(string module, ApriP7MException ex)
        => Error(module, ex.Stage, ex.Code, ex.Message);

    private void Write(LogLevel level, string module, string message)
        => _sink(level, $"[{module}] {Redact(message)}");

    /// <summary>
    /// Rimuove percorsi locali e riduce i nomi file alla sola estensione, così
    /// che nel log non finiscano dati identificativi del documento.
    /// </summary>
    public static string Redact(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        // Percorsi Windows (C:\..., C:/..., \\server\..., %TEMP%\...) fino alla
        // fine della riga: le cartelle possono contenere spazi ("C:\Users\Gianni
        // Rossi\...") e apostrofi ("D'Angelo"), e fermarsi al primo spazio o
        // apice lasciava nel log il resto del percorso. Meglio togliere qualche
        // parola in più che un nome di troppo.
        var result = Regex.Replace(
            input,
            @"((?<![A-Za-z])[A-Za-z]:[\\/]|\\\\|%[A-Za-z_]+%[\\/])[^\r\n]*",
            m => $"<percorso:{ExtOf(m.Value)}>");

        // Percorsi relativi con barra rovesciata ("Studio Bianchi\fatture") e
        // percorsi Unix (/home/...), senza spazi.
        result = Regex.Replace(result, @"[^\s""'<>]*\\[^\s""'<>]+", "<percorso:?>");
        result = Regex.Replace(
            result,
            @"/[^\s""]+/[^\s""]+",
            m => $"<percorso:{ExtOf(m.Value)}>");

        // Valori tra apici o virgolette: i messaggi di .NET riportano il valore
        // che ha fatto fallire l'operazione ("The input string 'IT0123...' was
        // not in a correct format"), e quel valore può venire da una fattura.
        // L'apice di apertura non deve seguire una lettera, così "l'app" e
        // "D'Angelo" non si scambiano per un valore tra apici. Il valore può
        // contenere apostrofi ('Dell'Orto SRL'): la chiusura è il primo apice
        // che non è seguito da una lettera.
        result = Regex.Replace(result, @"(?<![\p{L}\p{N}])'[^\r\n]*?'(?![\p{L}\p{N}])", "'<valore>'");
        result = Regex.Replace(result, @"""[^""\r\n]*""", "\"<valore>\"");
        result = Regex.Replace(result, @"[‘“][^’”\r\n]*[’”]", "'<valore>'");

        // Indirizzi di posta.
        result = Regex.Replace(result, @"[\w.+\-]+@[\w\-]+(\.[\w\-]+)+", "<email>");

        // Nomi file isolati con estensione (documento.pdf -> <file:pdf>). Elenco
        // delle estensioni che un utente può davvero incontrare: documenti,
        // fogli, immagini, posta, archivi.
        result = Regex.Replace(
            result,
            @"\b[\w\-. ]+\.(" + FileExtensions + @")\b",
            m => $"<file:{m.Groups[1].Value}>",
            RegexOptions.IgnoreCase);

        return result;
    }

    private const string FileExtensions =
        "pdf|xml|p7m|p7s|p7c|tsd|m7m|zip|7z|rar|txt|rtf|csv|json|log|dat|tmp|"
        + "doc|docx|odt|xls|xlsx|ods|ppt|pptx|odp|eml|msg|html?|"
        + "jpe?g|png|gif|bmp|tiff?|webp|cer|crt|pem|xsd|xsl|bak";

    private static string ExtOf(string pathOrName)
    {
        var ext = Path.GetExtension(pathOrName).TrimStart('.');
        return string.IsNullOrEmpty(ext) ? "?" : ext.ToLowerInvariant();
    }
}
