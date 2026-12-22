namespace ApriP7M.Core.Batch;

/// <summary>
/// La frase sotto "Converti" che dice dove andranno i PDF, così si sa senza
/// scorrere fino al punto 2: "I PDF andranno in: Documenti › Apri P7M - PDF",
/// oppure "accanto ai file originali", più "con l'elenco per Excel" se è chiesto.
/// </summary>
public static class BatchDestinationText
{
    /// <summary>
    /// La frase, con il punto finale; null se i PDF vanno in una cartella che
    /// non è ancora stata scelta (lo dice già il suggerimento "Manca il punto 2").
    /// </summary>
    /// <param name="shortFolderName">Il nome breve della cartella (vedi <see cref="ShortFolderName"/>).</param>
    public static string? Describe(OutputLocation location, string? shortFolderName, bool withExcelList)
    {
        string where;
        if (location == OutputLocation.NextToOriginals)
        {
            where = "I PDF andranno accanto ai file originali";
        }
        else if (string.IsNullOrWhiteSpace(shortFolderName))
        {
            return null;
        }
        else
        {
            where = $"I PDF andranno in: {shortFolderName}";
        }

        return where + (withExcelList ? ", con l'elenco per Excel." : ".");
    }

    /// <summary>
    /// Nome breve di una cartella: dentro Documenti come al punto 2
    /// ("Documenti › Apri P7M - PDF"), altrimenti il solo nome dell'ultima
    /// cartella ("Fatture"); per la radice di un disco il percorso ("E:\").
    /// </summary>
    public static string ShortFolderName(string folder, string? documentsFolder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        var trimmed = TrimEndSeparators(folder);
        var documents = string.IsNullOrWhiteSpace(documentsFolder) ? null : TrimEndSeparators(documentsFolder);

        if (documents is not null)
        {
            if (string.Equals(trimmed, documents, StringComparison.OrdinalIgnoreCase))
            {
                return "Documenti";
            }

            if (trimmed.Length > documents.Length + 1
                && trimmed.StartsWith(documents, StringComparison.OrdinalIgnoreCase)
                && trimmed[documents.Length] is '\\' or '/')
            {
                var rest = trimmed[(documents.Length + 1)..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
                return "Documenti › " + string.Join(" › ", rest);
            }
        }

        var name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? folder : name;
    }

    // "C:\Cartella\" diventa "C:\Cartella"; la radice "E:\" resta com'è.
    private static string TrimEndSeparators(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        return trimmed.Length == 0 || trimmed.EndsWith(':') ? path : trimmed;
    }
}
