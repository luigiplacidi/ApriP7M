namespace ApriP7M.Core.Launch;

/// <summary>
/// Come è stata avviata l'app. <see cref="IsConvert"/> falso: apertura normale
/// del primo percorso (doppio clic su un file), oppure avvio senza file.
/// Vero: voce "Converti in PDF con Apri P7M" del tasto destro, con i file e le
/// cartelle da mettere nella pagina "Converti tanti documenti".
/// </summary>
public sealed record LaunchRequest(bool IsConvert, IReadOnlyList<string> Paths);

/// <summary>
/// Legge la riga di comando e raccoglie i percorsi della voce del tasto destro.
/// Versione con installer: Esplora file avvia l'app una volta per ogni file
/// selezionato (MultiSelectModel "Document"). Versione Store: il gestore del
/// menu (ApriP7M.ShellMenu.dll) la avvia con tutti i percorsi, divisi in più
/// avvii se sono tanti. In entrambi i casi gli avvii successivi passano i loro
/// percorsi alla finestra già aperta, che li unisce qui in un solo elenco.
/// </summary>
public static class ConvertRequestCollector
{
    public const string ConvertSwitch = "--converti";

    /// <summary>
    /// <paramref name="args"/> senza il nome del programma. Con l'opzione
    /// <see cref="ConvertSwitch"/> (maiuscole indifferenti) contano i percorsi
    /// che la seguono: quello che la precede si ignora, perché nel testo grezzo
    /// di un avvio rediretto può esserci il percorso del programma stesso.
    /// Senza opzione si tiene solo il primo argomento non vuoto, come oggi.
    /// </summary>
    public static LaunchRequest Parse(IReadOnlyList<string> args)
    {
        var switchIndex = -1;
        for (var i = 0; i < args.Count; i++)
        {
            if (IsSwitch(args[i]))
            {
                switchIndex = i;
                break;
            }
        }

        if (switchIndex < 0)
        {
            var first = args.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
            return new LaunchRequest(false, first is null ? [] : [RestoreTrailingBackslash(first)]);
        }

        var paths = args
            .Skip(switchIndex + 1)
            .Where(a => !string.IsNullOrWhiteSpace(a) && !IsSwitch(a))
            .Select(RestoreTrailingBackslash)
            .ToList();
        return new LaunchRequest(true, paths);
    }

    /// <summary>
    /// Esplora file può passare una cartella con la barra finale: "%1" diventa
    /// "C:\cartella\" (o "E:\" per un disco), e per le regole di Windows \"
    /// è una virgoletta vera, così l'argomento arriva come <c>C:\cartella"</c>.
    /// Una virgoletta non può mai stare in un percorso di Windows: quella
    /// finale era la barra.
    /// </summary>
    private static string RestoreTrailingBackslash(string arg)
        => arg.EndsWith('"') ? arg.TrimEnd('"') + "\\" : arg;

    /// <summary>
    /// Aggiunge <paramref name="added"/> in coda a <paramref name="existing"/>,
    /// nell'ordine di arrivo e senza doppioni. Due percorsi sono lo stesso se
    /// coincidono dopo <see cref="Path.GetFullPath(string)"/> e senza la barra
    /// finale, maiuscole indifferenti (come per Windows). Percorsi vuoti o non
    /// validi si scartano: un argomento sbagliato non deve fermare gli altri.
    /// </summary>
    public static IReadOnlyList<string> Merge(IReadOnlyList<string> existing, IReadOnlyList<string> added)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(existing.Count + added.Count);

        foreach (var path in existing.Concat(added))
        {
            var normalized = Normalize(path);
            if (normalized is not null && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        return result;
    }

    private static bool IsSwitch(string arg)
        => string.Equals(arg?.Trim(), ConvertSwitch, StringComparison.OrdinalIgnoreCase);

    private static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            // La radice di un disco ("D:\") resta con la sua barra: senza
            // vorrebbe dire "la cartella corrente di D:".
            // Niente Trim: un nome che inizia con uno spazio è raro ma valido.
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return null;
        }
    }
}
