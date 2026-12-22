namespace ApriP7M.Core.Launch;

/// <summary>
/// Argomenti per aprire Esplora file con un file già selezionato
/// (<c>explorer.exe /select,"percorso"</c>): dopo un salvataggio chi non è
/// pratico vede subito il file, non una cartella piena da scorrere.
/// </summary>
public static class ExplorerSelect
{
    /// <summary>
    /// <c>/select,"percorso"</c>, con il percorso tra virgolette; null se il
    /// percorso non è completo (con unità o di rete), contiene virgolette o
    /// caratteri di controllo, o finisce con una barra (non è un file). Così
    /// nessun testo può uscire dalle virgolette e diventare un altro argomento.
    /// </summary>
    public static string? Arguments(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            return null;
        }

        if (path.EndsWith('\\') || path.EndsWith('/'))
        {
            return null;
        }

        foreach (var c in path)
        {
            if (c == '"' || char.IsControl(c))
            {
                return null;
            }
        }

        return $"/select,\"{path}\"";
    }
}
