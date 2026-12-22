namespace ApriP7M.Core.Batch;

/// <summary>Dove "Converti tanti documenti" mette i risultati.</summary>
public enum OutputLocation
{
    /// <summary>Tutti nella cartella scelta (di solito Documenti › Apri P7M - PDF). È la scelta di sempre.</summary>
    Folder = 0,

    /// <summary>
    /// Ognuno nella cartella del suo file di partenza; i documenti di uno ZIP
    /// in una cartella nuova accanto allo ZIP ("fatture - documenti").
    /// </summary>
    NextToOriginals = 1
}

/// <summary>
/// Decide la cartella in cui va il risultato di un documento. Decisione pura,
/// senza toccare il disco: la cartella per gli ZIP la crea chi scrive.
/// </summary>
public static class OutputPlacement
{
    /// <summary>Si aggiunge al nome dello ZIP per la cartella dei suoi documenti.</summary>
    public const string ArchiveFolderSuffix = " - documenti";

    // Per uno ZIP senza nome (".zip"): la cartella deve pur chiamarsi in qualche modo.
    private const string FallbackArchiveName = "archivio";

    // Estensioni da togliere dal nome dello ZIP: "fatture.zip.p7m" (ZIP firmato)
    // dà "fatture - documenti", non "fatture.zip - documenti".
    private static readonly string[] ArchiveExtensions = [".p7m", ".tsd", ".m7m", ".zip"];

    /// <summary>
    /// Cartella del risultato.
    /// </summary>
    /// <param name="location">La scelta dell'utente.</param>
    /// <param name="destinationFolder">La cartella scelta, usata con <see cref="OutputLocation.Folder"/>.</param>
    /// <param name="sourcePath">Il file di partenza.</param>
    /// <param name="fromArchive">true se il documento viene da uno ZIP.</param>
    public static string FolderFor(OutputLocation location, string destinationFolder, string sourcePath, bool fromArchive)
    {
        if (location != OutputLocation.NextToOriginals)
        {
            return destinationFolder;
        }

        var folder = Path.GetDirectoryName(sourcePath);
        if (string.IsNullOrEmpty(folder))
        {
            // Percorso senza cartella (non succede con i file veri): nella cartella scelta.
            return destinationFolder;
        }

        if (!fromArchive)
        {
            return folder;
        }

        return Path.Combine(folder, ArchiveStem(Path.GetFileName(sourcePath)) + ArchiveFolderSuffix);
    }

    /// <summary>
    /// La cartella da aprire con "Apri la cartella dei PDF", dove va anche
    /// l'elenco per Excel: la cartella scelta; con "accanto" la cartella di
    /// partenza scelta o quella del primo file. Con un solo ZIP (anche firmato)
    /// è la cartella nuova accanto allo ZIP ("fatture - documenti"), dove sono
    /// i PDF: se il giro l'ha usata, oppure se c'era già da una volta precedente.
    /// </summary>
    /// <param name="directoryExists">Di solito <see cref="Directory.Exists(string)"/>; nei test una funzione finta.</param>
    public static string ResultsFolder(
        OutputLocation location, string destinationFolder, string? sourceFolder,
        IReadOnlyList<string> files, BatchConversionResult result, Func<string, bool> directoryExists)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(directoryExists);

        if (location != OutputLocation.NextToOriginals)
        {
            return destinationFolder;
        }

        if (sourceFolder is not null)
        {
            return sourceFolder;
        }

        if (files.Count == 1)
        {
            var archiveFolder = FolderFor(location, destinationFolder, files[0], fromArchive: true);
            var usedNow = result.Items.Any(i => i.OutputPath is { } output
                && string.Equals(Path.GetDirectoryName(output), archiveFolder, StringComparison.OrdinalIgnoreCase));
            if (usedNow || (IsArchiveName(Path.GetFileName(files[0])) && directoryExists(archiveFolder)))
            {
                return archiveFolder;
            }
        }

        return files.Count > 0 ? Path.GetDirectoryName(files[0]) ?? destinationFolder : destinationFolder;
    }

    // "fatture.zip", anche firmato ("fatture.zip.p7m").
    private static bool IsArchiveName(string fileName)
    {
        var name = fileName;
        foreach (var signed in new[] { ".p7m", ".tsd", ".m7m" })
        {
            while (name.EndsWith(signed, StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^signed.Length];
            }
        }

        return name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    }

    private static string ArchiveStem(string fileName)
    {
        var name = fileName;
        bool stripped;
        do
        {
            stripped = false;
            foreach (var extension in ArchiveExtensions)
            {
                if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                {
                    name = name[..^extension.Length];
                    stripped = true;
                }
            }
        }
        while (stripped && name.Length > 0);

        name = name.Trim().TrimEnd('.');
        return name.Length > 0 ? name : FallbackArchiveName;
    }
}
