namespace ApriP7M.Core.Launch;

/// <summary>Un valore da scrivere in una chiave del registro ("" = valore predefinito).</summary>
public sealed record ContextVerbValue(string Name, string Data);

/// <summary>Una chiave sotto HKEY_CURRENT_USER con i suoi valori.</summary>
public sealed record ContextVerbKey(string Path, IReadOnlyList<ContextVerbValue> Values);

/// <summary>
/// Voce "Converti in PDF con Apri P7M" nel tasto destro di Esplora file per la
/// versione con installer. La versione Store usa il gestore
/// ApriP7M.ShellMenu.dll dichiarato nel manifesto, sugli stessi tipi
/// (lo controlla ShellMenuManifestTests).
/// Solo il piano delle chiavi, senza toccare il registro: così si prova con i
/// test e l'installer (che include questo file così com'è, senza dipendere dal
/// resto di Core) si limita a eseguirlo.
/// </summary>
/// <remarks>
/// La voce va sotto <c>SystemFileAssociations\&lt;ext&gt;</c> e non sotto il
/// ProgId: compare sui file di quel tipo qualunque sia il programma
/// predefinito, senza cambiarlo (gli ZIP restano a chi li apre oggi). Per le
/// cartelle va sotto <c>Directory\shell</c>.
/// </remarks>
public static class ContextVerbPlan
{
    public const string VerbKeyName = "ApriP7M.Converti";
    public const string MenuText = "Converti in PDF con Apri P7M";
    public const string DirectoryTarget = "Directory";

    public static readonly IReadOnlyList<string> ContextVerbTargets = [".p7m", ".xml", ".zip", ".tsd", ".m7m", DirectoryTarget];

    // Uguale a ConvertRequestCollector.ConvertSwitch (lo controllano i test):
    // copiato qui perché l'installer include solo questo file.
    internal const string ConvertSwitch = "--converti";

    private const string ClassesRoot = @"Software\Classes\";
    private const string SystemFileAssociations = ClassesRoot + @"SystemFileAssociations\";

    /// <summary>Chiave della voce per un'estensione (".p7m") o per le cartelle ("Directory").</summary>
    public static string VerbKeyPath(string target) => ShellKeyPath(target) + @"\" + VerbKeyName;

    /// <summary>
    /// Chiavi da creare per <paramref name="appExe"/> (percorso completo del
    /// programma installato): per ogni destinazione la voce (testo, icona,
    /// un avvio per file selezionato) e il suo comando.
    /// </summary>
    public static IReadOnlyList<ContextVerbKey> BuildRegistration(string appExe)
    {
        if (string.IsNullOrWhiteSpace(appExe) || !Path.IsPathFullyQualified(appExe))
        {
            throw new ArgumentException("Serve il percorso completo di Apri P7M.", nameof(appExe));
        }

        var keys = new List<ContextVerbKey>(ContextVerbTargets.Count * 2);
        foreach (var target in ContextVerbTargets)
        {
            var verbPath = VerbKeyPath(target);
            keys.Add(new ContextVerbKey(verbPath,
            [
                new ContextVerbValue("", MenuText),
                new ContextVerbValue("Icon", appExe),
                // "Document": Esplora file avvia l'app una volta per ogni file
                // scelto; è l'app a riunirli in una sola finestra. Con "Player"
                // %1 resterebbe un file solo, con "Single" la voce sparirebbe
                // selezionando più file.
                new ContextVerbValue("MultiSelectModel", "Document")
            ]));
            keys.Add(new ContextVerbKey(verbPath + @"\command",
            [
                new ContextVerbValue("", "\"" + appExe + "\" " + ConvertSwitch + " \"%1\"")
            ]));
        }

        return keys;
    }

    /// <summary>Chiavi della voce da cancellare (con tutto il loro contenuto) alla disinstallazione e all'aggiornamento.</summary>
    public static IReadOnlyList<string> VerbKeyPaths() => ContextVerbTargets.Select(VerbKeyPath).ToList();

    /// <summary>
    /// Chiavi genitrici che la registrazione può aver creato: dopo la
    /// cancellazione si tolgono solo se rimaste vuote (nessun valore e nessuna
    /// sottochiave), dalla più interna. Mai <c>Directory</c> né
    /// <c>SystemFileAssociations</c> in sé.
    /// </summary>
    public static IReadOnlyList<string> ParentKeysToPruneIfEmpty()
    {
        var parents = new List<string>();
        foreach (var target in ContextVerbTargets)
        {
            parents.Add(ShellKeyPath(target));
            if (!IsDirectory(target))
            {
                parents.Add(SystemFileAssociations + target);
            }
        }

        return parents;
    }

    private static string ShellKeyPath(string target)
        => IsDirectory(target)
            ? ClassesRoot + DirectoryTarget + @"\shell"
            : SystemFileAssociations + target + @"\shell";

    private static bool IsDirectory(string target)
        => string.Equals(target, DirectoryTarget, StringComparison.OrdinalIgnoreCase);
}
