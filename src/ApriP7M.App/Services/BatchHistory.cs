using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ApriP7M.Core.Batch;

namespace ApriP7M.App.Services;

/// <summary>
/// Ricorda quali documenti sono già stati convertiti verso una certa cartella,
/// così ripetendo la conversione non si creano doppioni. La cartella è quella
/// in cui è stato scritto il PDF di ogni documento: la stessa per tutti con
/// "In una cartella", quella di ogni file con "Accanto ai file originali".
///
/// <para>
/// Un documento conta come "già fatto" solo se il suo PDF è ancora nella
/// cartella: se l'utente lo cancella, la volta dopo viene rifatto.
/// </para>
///
/// <para>
/// Privacy: non si salvano nomi di file né percorsi né dati delle fatture in
/// chiaro, solo impronte (hash) di cartella + documento, di cartella + identità
/// della fattura (fornitore, tipo, numero, data), di cartella + nome del PDF e
/// di cartella + nome di ogni file scritto (per non riprenderlo come file da
/// convertire). Sono impronte, non nomi leggibili: dal file non si legge cosa è
/// stato convertito, ma chi conosce un nome può controllare se c'è. Resta sul
/// PC, come tutto il resto.
/// </para>
/// </summary>
internal static class BatchHistory
{
    // Oltre questo numero di voci teniamo solo le più recenti: il file resta piccolo.
    private const int MaxEntries = 50_000;

    private static readonly object Gate = new();

    // Voci nel formato "impronta documento:impronta nome del PDF".
    private static List<string>? _entries;
    private static Dictionary<string, string?>? _lookup;

    private static string FilePath
    {
        get
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Apri P7M");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "conversioni.json");
        }
    }

    /// <summary>
    /// Impronte dei nomi dei file presenti ora nella cartella di destinazione:
    /// si leggono una volta prima di convertire e servono a
    /// <see cref="IsConverted"/> per sapere se il PDF di allora c'è ancora.
    /// </summary>
    public static HashSet<string> ExistingNames(string destinationFolder)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (Directory.Exists(destinationFolder))
            {
                foreach (var file in Directory.EnumerateFiles(destinationFolder))
                {
                    names.Add(NameFingerprint(destinationFolder, Path.GetFileName(file)));
                }
            }
        }
        catch
        {
            // Cartella illeggibile: nessun PDF risulta presente, quindi si riconverte.
        }

        return names;
    }

    /// <summary>
    /// Vero se questo documento è già stato convertito in questa cartella e il
    /// suo PDF c'è ancora (<paramref name="existingNames"/> da <see cref="ExistingNames"/>).
    /// </summary>
    public static bool IsConverted(string destinationFolder, string documentKey, IReadOnlySet<string> existingNames)
    {
        lock (Gate)
        {
            EnsureLoaded();
            return _lookup!.TryGetValue(Fingerprint(destinationFolder, documentKey), out var name)
                   && name is not null
                   && existingNames.Contains(name);
        }
    }

    /// <summary>
    /// Annota un documento appena convertito: la sua chiave (file + posizione)
    /// e l'identità di ogni fattura che contiene (fornitore, tipo, numero,
    /// data), tutte con il nome del PDF prodotto. Così anche la stessa fattura
    /// arrivata da un file riscaricato, copiato o spostato risulta già
    /// convertita, senza un nuovo PDF "(2)".
    /// </summary>
    public static void Remember(string destinationFolder, BatchItemResult item)
    {
        if (item.OutputPath is null)
        {
            return;
        }

        var keys = new List<(string, string)>();
        if (item.DocumentKey is not null)
        {
            keys.Add((item.DocumentKey, item.OutputPath));
        }

        foreach (var invoiceKey in item.InvoiceKeys)
        {
            keys.Add((invoiceKey, item.OutputPath));
        }

        // Anche i file scritti (il PDF, il documento salvato com'è, l'originale
        // estratto): la ricerca dei file da convertire non li riprende.
        string[] written = item.OriginalOutputPath is null
            ? [item.OutputPath]
            : [item.OutputPath, item.OriginalOutputPath];

        Remember(destinationFolder, keys, written);
    }

    /// <summary>
    /// Vero se il file è stato scritto da Apri P7M in una conversione (un PDF,
    /// un documento salvato com'è, un documento originale estratto): è un
    /// risultato, non un file da convertire. Così gli XML salvati accanto ai
    /// file non gonfiano il conteggio della volta dopo.
    /// </summary>
    public static bool WasWrittenByApp(string filePath)
    {
        var fingerprint = WrittenFingerprint(filePath);
        if (fingerprint is null)
        {
            return false;
        }

        lock (Gate)
        {
            EnsureLoaded();
            return _lookup!.ContainsKey(fingerprint);
        }
    }

    /// <summary>
    /// Vero se il file <paramref name="fileName"/> della cartella era stato
    /// scritto per uno di questi documenti o di queste fatture
    /// (<paramref name="keys"/>). Serve a "Sostituisci": si scrive sopra solo al
    /// PDF di prima dello stesso documento, mai a quello di un'altra fattura
    /// che ha lo stesso nome a meno di maiuscole o punteggiatura.
    /// </summary>
    public static bool WasWrittenFor(string destinationFolder, string fileName, IReadOnlyList<string> keys)
    {
        var name = NameFingerprint(destinationFolder, fileName);

        lock (Gate)
        {
            EnsureLoaded();
            foreach (var key in keys)
            {
                if (_lookup!.TryGetValue(Fingerprint(destinationFolder, key), out var written)
                    && written == name)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Annota i documenti appena convertiti, con il nome del PDF prodotto.</summary>
    public static void Remember(string destinationFolder, IEnumerable<(string DocumentKey, string OutputPath)> converted)
        => Remember(destinationFolder, converted, []);

    private static void Remember(
        string destinationFolder,
        IEnumerable<(string DocumentKey, string OutputPath)> converted,
        IReadOnlyList<string> writtenFiles)
    {
        lock (Gate)
        {
            EnsureLoaded();
            foreach (var file in writtenFiles)
            {
                if (WrittenFingerprint(file) is { } written && !_lookup!.ContainsKey(written))
                {
                    _entries!.Add(written + ":" + WrittenMark);
                    _lookup[written] = WrittenMark;
                }
            }

            foreach (var (key, output) in converted)
            {
                var fingerprint = Fingerprint(destinationFolder, key);
                var name = NameFingerprint(destinationFolder, Path.GetFileName(output));

                _entries!.RemoveAll(e => e.StartsWith(fingerprint + ":", StringComparison.Ordinal));
                _entries.Add(fingerprint + ":" + name);
                _lookup![fingerprint] = name;
            }

            if (_entries!.Count > MaxEntries)
            {
                _entries.RemoveRange(0, _entries.Count - MaxEntries);
                RebuildLookup();
            }

            Save();
        }
    }

    /// <summary>
    /// Come <see cref="Remember(string, BatchItemResult)"/>, nella cartella in
    /// cui il PDF è stato davvero scritto: con "Accanto ai file originali"
    /// ogni documento ha la sua.
    /// </summary>
    public static void RememberInItsFolder(BatchItemResult item)
    {
        var folder = item.OutputPath is null ? null : Path.GetDirectoryName(item.OutputPath);
        if (!string.IsNullOrEmpty(folder))
        {
            Remember(folder, item);
        }
    }

    /// <summary>Dimentica tutto: la prossima conversione ripartirà dall'inizio.</summary>
    public static void Clear()
    {
        lock (Gate)
        {
            _entries = [];
            _lookup = new Dictionary<string, string?>(StringComparer.Ordinal);
            Save();
        }
    }

    private static void EnsureLoaded()
    {
        if (_entries is not null)
        {
            return;
        }

        try
        {
            var path = FilePath;
            _entries = File.Exists(path)
                ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? []
                : [];
        }
        catch
        {
            // File rovinato: si riparte da zero, al massimo si riconverte qualcosa.
            _entries = [];
        }

        RebuildLookup();
    }

    private static void RebuildLookup()
    {
        _lookup = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var entry in _entries!)
        {
            var separator = entry.IndexOf(':');
            if (separator > 0)
            {
                _lookup[entry[..separator]] = entry[(separator + 1)..];
            }
        }
    }

    private static void Save()
    {
        try
        {
            // Prima su un file temporaneo, poi lo si sostituisce all'originale:
            // se il PC si spegne a metà, il file vecchio resta integro.
            var path = FilePath;
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_entries));
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            // Non riuscire a ricordare non deve disturbare: si riconverte e basta.
        }
    }

    private static string Fingerprint(string destinationFolder, string documentKey)
        => Hash(NormalizeFolder(destinationFolder) + "|" + documentKey);

    // Valore delle voci dei file scritti: conta solo che ci siano.
    private const string WrittenMark = "1";

    private static string? WrittenFingerprint(string filePath)
    {
        var folder = Path.GetDirectoryName(filePath);
        return string.IsNullOrEmpty(folder)
            ? null
            : Hash(NormalizeFolder(folder) + "|scritto|" + Path.GetFileName(filePath).ToUpperInvariant());
    }

    private static string NameFingerprint(string destinationFolder, string fileName)
        => Hash(NormalizeFolder(destinationFolder) + "|nome|" + fileName.ToUpperInvariant());

    // Per Windows "/" e "\" sono la stessa cosa: la cartella ricavata dal
    // percorso del PDF usa sempre "\", quella scelta potrebbe usare "/".
    private static string NormalizeFolder(string folder)
        => folder.Trim().Replace('/', '\\').TrimEnd('\\').ToUpperInvariant();

    private static string Hash(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)), 0, 16);
}
