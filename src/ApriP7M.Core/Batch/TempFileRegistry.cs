using System.Collections.Concurrent;

namespace ApriP7M.Core.Batch;

/// <summary>
/// I file temporanei ("….tmp") che una conversione sta scrivendo accanto ai
/// documenti dell'utente. Di solito spariscono da soli appena il file vero è
/// al suo posto; se la finestra si chiude a metà, o la cancellazione non è
/// riuscita, chi chiude li toglie con <see cref="DeleteAll"/>. Solo i file
/// scritti da questo giro: mai altri .tmp che l'utente ha nelle sue cartelle.
/// Sicuro da più thread.
/// </summary>
internal sealed class TempFileRegistry
{
    private readonly ConcurrentDictionary<string, byte> _paths = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string path) => _paths[path] = 0;

    public void Remove(string path) => _paths.TryRemove(path, out _);

    public int Count => _paths.Count;

    /// <summary>Cancella i temporanei rimasti; restituisce quanti non si sono potuti togliere.</summary>
    public int DeleteAll()
    {
        var left = 0;
        foreach (var path in _paths.Keys)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                Remove(path);
            }
            catch (Exception)
            {
                // Ancora aperto (la scrittura non è finita) o senza permessi: resta in elenco.
                left++;
            }
        }

        return left;
    }
}
