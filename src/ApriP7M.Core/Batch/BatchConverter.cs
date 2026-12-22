using ApriP7M.Core.Detection;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Conversione in blocco: prende un elenco di file (.p7m, .xml, .pdf, .zip) e
/// scrive un PDF per ogni documento leggibile nella cartella scelta.
///
/// Regola principale: <b>un file che fallisce non interrompe il blocco</b>.
/// L'errore viene registrato nella riga corrispondente e si passa al file
/// successivo; solo l'annullamento da parte dell'utente ferma il lavoro.
/// Tutto in locale, niente rete.
/// </summary>
public sealed class BatchConverter
{
    private readonly DocumentService _documentService;

    // I file temporanei di scrittura ancora presenti, di tutti i giri di questo convertitore.
    private readonly TempFileRegistry _temps = new();

    public BatchConverter(DocumentService? documentService = null)
        => _documentService = documentService ?? new DocumentService();

    /// <summary>
    /// Toglie i file temporanei ("….tmp") che questo convertitore ha scritto e
    /// non ha ancora tolto: serve quando la finestra si chiude durante una
    /// conversione. Di solito non ce n'è nessuno: ogni scrittura toglie il suo.
    /// Restituisce quanti non si sono potuti togliere (ancora in scrittura).
    /// </summary>
    public int RemoveLeftoverTempFiles() => _temps.DeleteAll();

    /// <summary>
    /// Converte i file indicati. Non solleva eccezioni per i singoli file: gli
    /// errori finiscono in <see cref="BatchItemResult.ErrorMessage"/>.
    /// All'annullamento restituisce il lavoro già svolto con
    /// <see cref="BatchConversionResult.Canceled"/> a true, invece di perderlo.
    /// </summary>
    /// <param name="filePaths">Percorsi dei file da convertire.</param>
    /// <param name="options">Destinazione, rinomina, conflitti, documenti già convertiti.</param>
    /// <param name="progress">Avanzamento, un aggiornamento per file elaborato.</param>
    public Task<BatchConversionResult> ConvertAsync(
        IEnumerable<string> filePaths,
        BatchConversionOptions options,
        IProgress<BatchProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Location == OutputLocation.Folder)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(options.DestinationFolder);
        }

        var paths = filePaths.ToList();

        // Il lavoro è sincrono e pesante (lettura, firma, resa del PDF): lo
        // spostiamo su un thread di lavoro perché l'interfaccia resti reattiva.
        // Il token non viene passato a Task.Run: l'annullamento deve produrre un
        // risultato parziale, non un'eccezione.
        return Task.Run(() => Convert(paths, options, progress, cancellationToken));
    }

    private BatchConversionResult Convert(
        List<string> paths,
        BatchConversionOptions options,
        IProgress<BatchProgress>? progress,
        CancellationToken cancellationToken)
    {
        // Con "accanto ai file originali" la cartella scelta non serve e non si
        // crea: le cartelle sono quelle dei file (e quelle per gli ZIP, create
        // quando servono).
        var destination = options.Location == OutputLocation.Folder
            ? PrepareDestination(options.DestinationFolder)
            : options.DestinationFolder;

        // I PDF già presenti nella destinazione non si rileggono: se la cartella
        // di partenza coincide con la destinazione (o la contiene) sarebbero i
        // PDF appena prodotti, convertiti di nuovo come doppioni "x (2).pdf".
        // Si escludono prima di aprirli. Con "accanto"
        // la destinazione di un PDF normale è la sua stessa cartella: è già un
        // PDF al suo posto, e copiarlo accanto a sé darebbe solo "x (2).pdf".
        var excluded = paths.RemoveAll(path => IsInDestination(path,
            OutputPlacement.FolderFor(options.Location, destination, path, fromArchive: false)));

        var items = new List<BatchItemResult>();
        var run = new RunState { Temps = _temps };
        var processed = 0;
        var canceled = false;

        // Con "accanto" ogni cartella ha la sua storia: prima di scrivere si
        // guarda quali fatture del giro sono già convertite nella loro
        // cartella, così una loro copia altrove è un doppione qualunque sia
        // l'ordine dei file (lo ZIP prima o dopo la cartella in cui era stato
        // estratto). Con "In una cartella" la storia è una sola e basta già.
        // Ha il suo avanzamento ("Controllo dei documenti già fatti…") e si
        // può interrompere: in quel caso non si scrive nulla.
        if (options.Location == OutputLocation.NextToOriginals && options.IsAlreadyConverted is not null
            && !SeedConvertedBefore(paths, destination, options, run, progress, cancellationToken))
        {
            return new BatchConversionResult
            {
                Items = items,
                Canceled = true,
                ExcludedInDestinationCount = excluded,
                SkipsAlreadyConverted = true
            };
        }

        foreach (var path in paths)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                canceled = true;
                break;
            }

            var before = items.Count;

            ConvertOne(path, destination, options, items, run, cancellationToken);

            processed++;
            var last = items.Count > before ? items[^1] : null;
            progress?.Report(new BatchProgress(processed, paths.Count, path, last));

            // "Interrompi" premuto mentre si lavorava ai documenti di uno ZIP:
            // ConvertOne si è già fermato fra un documento e l'altro.
            if (run.Canceled)
            {
                canceled = true;
                break;
            }
        }

        return new BatchConversionResult
        {
            Items = items,
            Canceled = canceled,
            ExcludedInDestinationCount = excluded,
            SkipsAlreadyConverted = options.IsAlreadyConverted is not null
        };
    }

    /// <summary>
    /// true se <paramref name="filePath"/> è un PDF che si trova nella cartella
    /// di destinazione o in una sua sottocartella: la conversione lo esclude
    /// perché sarebbe un PDF prodotto da una conversione precedente. Gli altri
    /// file (.p7m, .xml, .zip, anche "x.pdf.p7m") restano da convertire, così
    /// partenza e destinazione possono coincidere.
    /// </summary>
    public static bool IsInDestination(string filePath, string destinationFolder)
    {
        if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(destinationFolder))
        {
            return false;
        }

        if (!filePath.Trim().EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return IsInsideFolder(FullPathOrSelf(filePath), FullPathOrSelf(destinationFolder));
    }

    /// <summary>
    /// true se <paramref name="filePath"/> si trova dentro <paramref name="folder"/>
    /// o in una sua sottocartella. Confronto testuale, senza accedere al disco
    /// e indipendente dall'OS: "/" e "\" sono equivalenti, le maiuscole non
    /// contano, i segmenti "." e ".." vengono risolti. "C:\PDF2\a.pdf" non è
    /// dentro "C:\PDF". La cartella stessa non è "dentro" sé stessa.
    /// </summary>
    public static bool IsInsideFolder(string filePath, string folder)
    {
        if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        var file = NormalizePath(filePath);
        var parent = NormalizePath(folder);
        if (parent.Length == 0)
        {
            return false;
        }

        // Una radice ("\", "c:\") finisce già con il separatore.
        var prefix = parent.EndsWith(Separator) ? parent : parent + Separator;
        return file.Length > prefix.Length && file.StartsWith(prefix, StringComparison.Ordinal);
    }

    /// <summary>
    /// Percorso in forma confrontabile: separatori uniformati a "\", segmenti
    /// vuoti, "." e ".." risolti, minuscole invarianti, nessun separatore finale
    /// (tranne che per le radici).
    /// </summary>
    private static string NormalizePath(string path)
    {
        var value = path.Trim().Replace('/', Separator);
        var unc = value.StartsWith(@"\\", StringComparison.Ordinal);
        var rooted = !unc && value.StartsWith(Separator);

        var segments = new List<string>();
        foreach (var segment in value.Split(Separator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                // Non si risale oltre l'unità ("c:") né oltre la radice.
                if (segments.Count > 0 && !(segments.Count == 1 && segments[0].EndsWith(':')))
                {
                    segments.RemoveAt(segments.Count - 1);
                }
                continue;
            }

            segments.Add(segment.ToLowerInvariant());
        }

        var joined = string.Join(Separator, segments);
        if (unc)
        {
            return @"\\" + joined;
        }

        if (rooted)
        {
            return Separator + joined;
        }

        // Unità da sola ("c:"): la radice è "c:\".
        return segments.Count == 1 && joined.EndsWith(':') ? joined + Separator : joined;
    }

    // Separatore usato nella forma confrontabile dei percorsi, su ogni OS.
    private const char Separator = '\\';

    private static string FullPathOrSelf(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception)
        {
            return path;
        }
    }

    /// <summary>Stato condiviso da tutti i documenti di una stessa conversione.</summary>
    private sealed class RunState
    {
        /// <summary>Dove si annotano i temporanei di scrittura finché non spariscono.</summary>
        public TempFileRegistry Temps { get; init; } = new();

        /// <summary>
        /// File scritti in questo lavoro, con il percorso completo (i nomi
        /// valgono per cartella: con "accanto ai file originali" ogni cartella
        /// ha i suoi): una collisione con uno di questi si risolve sempre
        /// rinominando, qualunque sia la politica, altrimenti con "Sovrascrivi"
        /// venti fatture omonime darebbero un solo PDF.
        /// </summary>
        public HashSet<string> WrittenPaths { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>true se <paramref name="fileName"/> è già stato scritto in <paramref name="folder"/> in questo lavoro.</summary>
        public bool WroteIn(string folder, string fileName) => WrittenPaths.Contains(Path.Combine(folder, fileName));

        /// <summary>Progressivo {n}: avanza solo quando un PDF viene davvero scritto.</summary>
        public int NextSequence { get; set; } = 1;

        /// <summary>
        /// Fatture già convertite in questo giro (vedi <see cref="InvoiceIdentity"/>),
        /// con la descrizione del file da cui venivano: la stessa fattura da un
        /// secondo file è un doppione, da dire con il nome del primo.
        /// </summary>
        public Dictionary<string, string> InvoiceOrigins { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// Fatture dei documenti risultati "già convertiti" in questo giro,
        /// per cartella del risultato (<see cref="FolderKey"/>): una loro copia
        /// più avanti (lo stesso XML in uno ZIP riscaricato) è già convertita
        /// anche lei, anche se la storia del chiamante conosce solo la chiave
        /// del file (storie delle versioni precedenti).
        /// </summary>
        public HashSet<string> PreviouslyConverted { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// Fatture risultate già convertite in questo giro, in qualunque
        /// cartella, con la descrizione del file da cui venivano: una loro
        /// copia in un'altra cartella è un doppione, come la prima volta.
        /// </summary>
        public Dictionary<string, string> ConvertedBeforeOrigins { get; } = new(StringComparer.Ordinal);

        /// <summary>Annota le fatture di un documento risultato già convertito in <paramref name="folder"/>.</summary>
        public void RememberConvertedBefore(string folder, IReadOnlyList<string> invoiceKeys, string origin)
        {
            foreach (var invoiceKey in invoiceKeys)
            {
                PreviouslyConverted.Add(FolderKey(folder, invoiceKey));
                ConvertedBeforeOrigins.TryAdd(invoiceKey, origin);
            }
        }

        /// <summary>
        /// Chiave di <see cref="PreviouslyConverted"/>: cartella (Windows non
        /// distingue le maiuscole) + identità della fattura, così com'è.
        /// </summary>
        public static string FolderKey(string folder, string key) => folder.ToUpperInvariant() + "\n" + key;

        /// <summary>true se l'utente ha interrotto mentre si lavorava ai documenti di un file.</summary>
        public bool Canceled { get; set; }
    }

    /// <summary>
    /// Controllo preliminare per "accanto ai file originali": apre i file (senza
    /// disegnare nulla) e annota in <paramref name="run"/> le fatture già
    /// convertite nella cartella del loro risultato. Un file che non si apre
    /// qui si ignora: lo dirà il giro vero. Riporta l'avanzamento con
    /// <see cref="BatchPhase.Checking"/>, un aggiornamento per file;
    /// restituisce false se l'utente ha interrotto.
    /// </summary>
    private bool SeedConvertedBefore(
        List<string> paths, string destination, BatchConversionOptions options, RunState run,
        IProgress<BatchProgress>? progress, CancellationToken cancellationToken)
    {
        var checkedFiles = 0;
        foreach (var path in paths)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            SeedFile(path, destination, options, run);
            checkedFiles++;
            progress?.Report(new BatchProgress(checkedFiles, paths.Count, path, null, BatchPhase.Checking));
        }

        return !cancellationToken.IsCancellationRequested;
    }

    /// <summary>Il controllo preliminare di un file (vedi <see cref="SeedConvertedBefore"/>).</summary>
    private void SeedFile(string path, string destination, BatchConversionOptions options, RunState run)
    {
        IReadOnlyList<OpenedDocument> documents;
        try
        {
            documents = _documentService.OpenForBatch(path, new List<string>(), new List<string>());
        }
        catch (Exception)
        {
            return;
        }

        var fileKey = BatchDocumentKey.TryForFile(path);
        foreach (var document in documents)
        {
            var invoiceKeys = InvoiceIdentity.Keys(document.InvoiceSummary);
            if (invoiceKeys.Count == 0)
            {
                continue;
            }

            var folder = OutputPlacement.FolderFor(options.Location, destination, path, document.FromArchive);
            var key = fileKey is null ? null : BatchDocumentKey.ForDocument(fileKey, document.EntryPath);
            if ((key is not null && WasAlreadyConverted(options, folder, key))
                || invoiceKeys.All(k => WasAlreadyConverted(options, folder, k)))
            {
                run.RememberConvertedBefore(folder, invoiceKeys, DescribeOrigin(path, document));
            }
        }
    }

    private void ConvertOne(
        string path,
        string destination,
        BatchConversionOptions options,
        List<BatchItemResult> items,
        RunState run,
        CancellationToken cancellationToken)
    {
        // Chiave letta prima dell'apertura: identifica il file così com'è ora.
        var fileKey = BatchDocumentKey.TryForFile(path);
        var unreadableEntries = new List<string>();
        var simplifiedEntries = new List<string>();

        IReadOnlyList<OpenedDocument> documents;
        try
        {
            // I PDF di cortesia si disegnano solo per i documenti da convertire
            // davvero (vedi WriteDocument), non per quelli già fatti.
            documents = _documentService.OpenForBatch(path, unreadableEntries, simplifiedEntries);
        }
        catch (ApriP7MException ex) when (ex.Code == ErrorCode.ZipEmpty)
        {
            // Uno ZIP senza nessun file apribile (vuoto, o scaricato dalla
            // cartella Download insieme a tanti altri) non è un errore da
            // elencare come un file rovinato: è solo un archivio senza fatture.
            if (unreadableEntries.Count == 0 && simplifiedEntries.Count == 0)
            {
                items.Add(BatchItemResult.Skipped(path,
                    "Il file non contiene documenti convertibili in PDF.",
                    isEmptyArchive: true));
                return;
            }

            // Solo voci rovinate e/o fatture semplificate: una riga per ciascun
            // motivo, così una semplificata non passa per un file rovinato.
            if (unreadableEntries.Count > 0)
            {
                items.Add(BatchItemResult.Failed(path, ex.Message + " " + DescribeUnreadableEntries(unreadableEntries),
                    failureKind: BatchFailureKind.Unreadable));
            }
            if (simplifiedEntries.Count > 0)
            {
                items.Add(BatchItemResult.Failed(path, DescribeSimplifiedEntries(simplifiedEntries)));
            }
            return;
        }
        catch (ApriP7MException ex)
        {
            // Errore di dominio: il messaggio è già in italiano e adatto all'utente.
            var message = unreadableEntries.Count > 0
                ? ex.Message + " " + DescribeUnreadableEntries(unreadableEntries)
                : ex.Message;
            items.Add(BatchItemResult.Failed(path, message,
                failureKind: unreadableEntries.Count > 0 ? BatchFailureKind.Unreadable : FailureKindOf(ex)));
            return;
        }
        catch (Exception ex)
        {
            // File illeggibile, permessi, disco: non sappiamo di più e comunque
            // non blocchiamo il blocco. Un errore di lettura del disco o dei
            // permessi non si risolve riscaricando: niente consiglio.
            items.Add(BatchItemResult.Failed(path,
                "Non è stato possibile leggere il file: potrebbe essere danneggiato o non accessibile.",
                failureKind: ex is IOException or UnauthorizedAccessException
                    ? BatchFailureKind.Other
                    : BatchFailureKind.Unreadable));
            return;
        }

        if (documents.Count == 0 && unreadableEntries.Count == 0)
        {
            // Uno ZIP senza fatture (vuoto, o scaricato dalla cartella Download
            // insieme a tanti altri) non è un "problema" da segnalare come un
            // file rovinato: è solo un archivio senza fatture dentro.
            var isEmptyArchive = path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            items.Add(BatchItemResult.Skipped(path,
                "Il file non contiene documenti convertibili in PDF.",
                isEmptyArchive: isEmptyArchive));
            return;
        }

        var addedBeforeDocuments = items.Count;

        foreach (var document in documents)
        {
            // "Interrompi" vale anche fra un documento e l'altro dello stesso
            // ZIP: uno ZIP dell'Agenzia può contenerne centinaia.
            if (cancellationToken.IsCancellationRequested)
            {
                run.Canceled = true;
                break;
            }

            // La posizione conta tutte le voci dell'archivio, non solo quelle
            // che si sono aperte: la chiave non passa a un altro documento.
            var key = fileKey is null ? null : BatchDocumentKey.ForDocument(fileKey, document.EntryPath);

            // Metadati dello SdI, e XML che non sono fatture dentro uno ZIP (come
            // quelli scaricati dal portale): accompagnano le fatture ma non sono
            // documenti, quindi niente PDF e nemmeno una riga di "problema".
            // Un XML scelto a mano invece resta nell'elenco dei saltati, con il motivo.
            if (document.Kind == FileKind.Xml
                && (SdiFiles.IsMetadataName(document.DisplayName)
                    || (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                        && SdiFiles.IsNonInvoiceXml(document.OriginalContent))))
            {
                continue;
            }

            var invoiceKeys = InvoiceIdentity.Keys(document.InvoiceSummary);
            var signatures = document.Signatures;

            // Cartella del risultato di questo documento: quella scelta, oppure
            // quella del file (o quella nuova accanto allo ZIP). La storia delle
            // conversioni vale per questa cartella.
            var folder = OutputPlacement.FolderFor(options.Location, destination, path, document.FromArchive);

            // Già convertito in una volta precedente: si salta, così ripetendo
            // una conversione interrotta si passa ai documenti successivi.
            if (key is not null && WasAlreadyConverted(options, folder, key))
            {
                run.RememberConvertedBefore(folder, invoiceKeys, DescribeOrigin(path, document));
                items.Add(BatchItemResult.AlreadyConverted(path, key,
                    document.DisplayName, document.InvoiceSummary, signatures));
                continue;
            }

            // La stessa fattura (o tutte le fatture di questo lotto) è già
            // stata convertita in questo giro da un altro file: un secondo PDF
            // "(2)" e una seconda riga nell'elenco farebbero raddoppiare i
            // totali in Excel. Vale anche con "Converti di nuovo", e anche fra
            // cartelle diverse con "accanto": il messaggio dice dov'è l'altra.
            if (invoiceKeys.Count > 0 && invoiceKeys.All(run.InvoiceOrigins.ContainsKey))
            {
                items.Add(BatchItemResult.Duplicate(path,
                    $"È la stessa fattura {run.InvoiceOrigins[invoiceKeys[0]]}: non è stata convertita una seconda volta.",
                    document.DisplayName, document.InvoiceSummary, key, invoiceKeys, signatures));
                continue;
            }

            // La stessa fattura convertita in una volta precedente da un altro
            // file (ZIP riscaricato, cartella copiata o spostata, chiavetta): la
            // chiave del file è cambiata, l'identità della fattura no.
            if (invoiceKeys.Count > 0
                && invoiceKeys.All(k => run.PreviouslyConverted.Contains(RunState.FolderKey(folder, k))
                                        || WasAlreadyConverted(options, folder, k)))
            {
                run.RememberConvertedBefore(folder, invoiceKeys, DescribeOrigin(path, document));
                items.Add(BatchItemResult.AlreadyConverted(path, key ?? invoiceKeys[0],
                    document.DisplayName, document.InvoiceSummary, signatures));
                continue;
            }

            // Con "accanto ai file originali": la stessa fattura risulta già
            // convertita, in questo giro, in un'altra cartella (lo ZIP
            // dell'Agenzia accanto alla cartella in cui è stato estratto). La
            // prima volta questa copia era un doppione: lo resta, invece di
            // diventare un PDF nuovo e una riga in più nell'elenco per Excel.
            // Vale anche per un lotto con alcune fatture convertite ora da un
            // altro file e le altre già fatte prima: convertirlo le
            // raddoppierebbe tutte nell'elenco per Excel.
            if (invoiceKeys.Count > 0
                && invoiceKeys.All(k => run.InvoiceOrigins.ContainsKey(k) || run.ConvertedBeforeOrigins.ContainsKey(k)))
            {
                var first = invoiceKeys[0];
                var reason = run.InvoiceOrigins.TryGetValue(first, out var origin)
                    ? $"È la stessa fattura {origin}: non è stata convertita una seconda volta."
                    : $"È la stessa fattura {run.ConvertedBeforeOrigins[first]}, già convertita in una volta precedente: non è stata convertita una seconda volta.";
                items.Add(BatchItemResult.Duplicate(path, reason,
                    document.DisplayName, document.InvoiceSummary, key, invoiceKeys, signatures));
                continue;
            }

            var result = WriteDocument(path, document, folder, options, key, invoiceKeys, run);
            items.Add(result);

            if (result.Status == BatchItemStatus.Converted)
            {
                var origin = DescribeOrigin(path, document);
                foreach (var invoiceKey in invoiceKeys)
                {
                    run.InvoiceOrigins.TryAdd(invoiceKey, origin);
                }
            }
        }

        // Le entry ZIP rovinate non fermano gli altri documenti dell'archivio,
        // ma non devono sparire: una riga di errore dice quante sono.
        if (simplifiedEntries.Count > 0)
        {
            items.Add(BatchItemResult.Failed(path, DescribeSimplifiedEntries(simplifiedEntries)));
        }

        if (unreadableEntries.Count > 0)
        {
            items.Add(BatchItemResult.Failed(path, DescribeUnreadableEntries(unreadableEntries),
                failureKind: BatchFailureKind.Unreadable));
        }
        else if (simplifiedEntries.Count == 0
            && !run.Canceled
            && items.Count == addedBeforeDocuments
            && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            // Tutte le entry erano metadati dello SdI o XML non fattura: anche
            // questo, per chi usa l'app, è un archivio senza fatture dentro.
            items.Add(BatchItemResult.Skipped(path,
                "Il file non contiene documenti convertibili in PDF.",
                isEmptyArchive: true));
        }
    }

    private static bool WasAlreadyConverted(BatchConversionOptions options, string folder, string key)
    {
        if (options.IsAlreadyConverted is null)
        {
            return false;
        }

        try
        {
            return options.IsAlreadyConverted(folder, key);
        }
        catch (Exception)
        {
            // Nel dubbio si converte: meglio un PDF in più che uno perso.
            return false;
        }
    }

    /// <summary>
    /// Fatture semplificate trovate in un archivio: sono valide, solo che per
    /// ora non si sanno mostrare. Mai dette "danneggiate".
    /// </summary>
    private static string DescribeSimplifiedEntries(IReadOnlyList<string> names)
    {
        var listed = string.Join(", ", names.Take(MaxListedEntries).Select(n => $"\"{n}\""));
        if (names.Count > MaxListedEntries)
        {
            listed += $" e altre {names.Count - MaxListedEntries}";
        }

        return names.Count == 1
            ? $"{listed} è una fattura elettronica semplificata: Apri P7M per ora non la sa mostrare. Il file resta valido così com'è."
            : $"{listed} sono fatture elettroniche semplificate: Apri P7M per ora non le sa mostrare. I file restano validi così come sono.";
    }

    /// <summary>
    /// Da dove veniva un documento, detto solo con i nomi (mai il percorso):
    /// <c>del file "a.xml"</c> oppure <c>di "a.xml" dentro "download.zip"</c>.
    /// </summary>
    private static string DescribeOrigin(string sourcePath, OpenedDocument document)
    {
        var fileName = Path.GetFileName(sourcePath);
        return document.FromArchive
            ? $"di \"{document.DisplayName}\" dentro \"{fileName}\""
            : $"del file \"{fileName}\"";
    }

    /// <summary>
    /// Con "Sostituisci": si può scrivere sopra al PDF già presente solo se il
    /// chiamante sa che era stato scritto per questo stesso documento (o per
    /// la stessa fattura). Senza memoria del chiamante si sovrascrive come
    /// sempre nella cartella dei PDF, mai accanto ai file originali (lì i PDF
    /// con lo stesso nome sono dell'utente); nel dubbio (errore) no: meglio
    /// un " (2)" che una fattura persa.
    /// </summary>
    private static bool MayOverwrite(
        BatchConversionOptions options, string folder, string fileName, string? key, IReadOnlyList<string> invoiceKeys)
    {
        if (options.WasWrittenFor is null)
        {
            return options.Location == OutputLocation.Folder;
        }

        var keys = new List<string>(invoiceKeys.Count + 1);
        if (key is not null)
        {
            keys.Add(key);
        }
        keys.AddRange(invoiceKeys);

        try
        {
            return options.WasWrittenFor(folder, fileName, keys);
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Oltre questo numero di nomi il messaggio diventerebbe illeggibile.
    private const int MaxListedEntries = 5;

    private static string DescribeUnreadableEntries(IReadOnlyList<string> names)
    {
        var listed = string.Join(", ", names.Take(MaxListedEntries));
        if (names.Count > MaxListedEntries)
        {
            listed += $" e altri {names.Count - MaxListedEntries}";
        }

        return names.Count == 1
            ? $"1 file dell'archivio non si è potuto aprire (danneggiato o non supportato): {listed}."
            : $"{names.Count} file dell'archivio non si sono potuti aprire (danneggiati o non supportati): {listed}.";
    }

    /// <summary>
    /// Scrive il risultato di un documento nella sua cartella: il PDF, oppure
    /// il documento com'è se è un documento firmato che non può diventare PDF;
    /// con <see cref="BatchConversionOptions.AlsoSaveOriginal"/> anche il
    /// documento originale accanto al PDF. Una riga per documento: se il PDF
    /// c'è ma l'originale no, la riga dice "PDF pronto, ma…".
    /// </summary>
    private static BatchItemResult WriteDocument(
        string sourcePath,
        OpenedDocument document,
        string folder,
        BatchConversionOptions options,
        string? key,
        IReadOnlyList<string> invoiceKeys,
        RunState run)
    {
        var name = document.DisplayName;
        var summary = document.InvoiceSummary;
        var signatures = document.Signatures;

        byte[]? content;
        bool isSenderContent;
        try
        {
            (content, isSenderContent) = SelectPdfContent(document);
        }
        catch (ApriP7MException ex)
        {
            return BatchItemResult.Failed(sourcePath, ex.Message, name, summary, key, signatures, FailureKindOf(ex));
        }
        catch (Exception)
        {
            // Il PDF di cortesia ora si disegna qui, non all'apertura: un
            // errore riguarda solo questo documento, gli altri proseguono.
            return BatchItemResult.Failed(sourcePath,
                "Non è stato possibile creare il PDF di questo documento.",
                name, summary, key, signatures);
        }

        // Un documento firmato che non può diventare PDF (Word, testo,
        // immagine…) si salva com'è, con la sua estensione: niente va perso.
        // Un XML qualsiasi scelto a mano invece non è un documento estratto:
        // il file c'è già, così com'è, e copiarlo non serve.
        var savedAsIs = false;
        if (content is null)
        {
            if (!document.FromSignedFile || document.OriginalContent.Length == 0)
            {
                return BatchItemResult.Skipped(sourcePath,
                    "Il documento non è una fattura XML né un PDF: non è stato convertito.",
                    name, summary, key, signatures: signatures);
            }

            // Un programma dentro un file firmato ("fattura.exe.p7m"), una
            // pagina web o un tipo sconosciuto non si scrivono in blocco, in
            // silenzio, accanto ai documenti dell'utente: solo i tipi ammessi.
            if (!SavedAsIsPolicy.IsAllowed(document.OriginalExtension))
            {
                return BatchItemResult.Skipped(sourcePath, SavedAsIsPolicy.NotAllowedMessage(document.OriginalExtension),
                    name, summary, key, signatures: signatures);
            }

            content = document.OriginalContent;
            isSenderContent = true;
            savedAsIs = true;
        }

        var fileName = options.NamingScheme switch
        {
            BatchNamingScheme.InvoiceMetadata => InvoiceFileNaming.BuildPdfFileName(summary, name),
            BatchNamingScheme.Custom => FileNamePattern.Build(
                options.NamingPattern, summary, name, run.NextSequence,
                options.Today ?? DateTime.Today, Path.GetDirectoryName(sourcePath),
                signatures, savedAsIs ? DotExtensionOf(document) : ".pdf"),
            _ => InvoiceFileNaming.FromOriginalName(name)
        };

        if (savedAsIs)
        {
            // Gli schemi "come l'originale" e "dati fattura" danno un nome in
            // ".pdf": si sostituisce con l'estensione vera ("contratto.pdf" ->
            // "contratto.docx"). Lo schema personalizzato ha già quella giusta.
            fileName = Path.ChangeExtension(fileName, DotExtensionOf(document));
        }

        // La cartella nuova accanto a uno ZIP ("fatture - documenti") si crea
        // al primo documento che ci va. Le altre cartelle esistono già.
        if (document.FromArchive && options.Location == OutputLocation.NextToOriginals)
        {
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception ex)
            {
                // Un file con il nome della cartella ("fatture - documenti")
                // la blocca: lo si dice con il nome, gli altri documenti continuano.
                var message = File.Exists(folder)
                    ? $"Non si può creare la cartella \"{Path.GetFileName(folder)}\": c'è già un file con questo nome."
                    : WriteFailureMessage(ex, fileName);
                return BatchItemResult.Failed(sourcePath, message, name, summary, key, signatures,
                    BatchFailureKind.Destination);
            }
        }

        // true solo se MakeUnique ha davvero dovuto cambiare il nome per una
        // collisione: un nome originale che finisce già per "(1)" non conta,
        // perché non c'è stata nessuna collisione da risolvere.
        var wasRenamed = false;

        // Si scrive sopra a un file presente solo se "Sostituisci" lo ha
        // deciso qui sotto; altrimenti mai, nemmeno se compare nel frattempo.
        var overwrite = false;

        // Nome già usato in questo stesso lavoro, nella stessa cartella: si
        // rinomina sempre. La politica scelta dall'utente vale solo verso i
        // file che c'erano prima, quindi il nuovo nome deve evitare anche
        // quelli: con "Sovrascrivi" "x (2).pdf" non deve finire sopra un
        // "x (2).pdf" preesistente.
        if (run.WroteIn(folder, fileName))
        {
            fileName = InvoiceFileNaming.MakeUnique(fileName,
                candidate => run.WroteIn(folder, candidate) || File.Exists(Path.Combine(folder, candidate)));
            wasRenamed = true;
        }

        var target = Path.Combine(folder, fileName);

        if (File.Exists(target))
        {
            switch (options.OnFileExists)
            {
                case FileConflictPolicy.Skip:
                    return BatchItemResult.Skipped(sourcePath,
                        $"Nella cartella di destinazione esiste già \"{fileName}\": file lasciato invariato.",
                        name, summary, key, signatures: signatures);

                case FileConflictPolicy.Overwrite when MayOverwrite(options, folder, fileName, key, invoiceKeys):
                    overwrite = true; // si scrive sopra al PDF di prima dello stesso documento
                    break;

                case FileConflictPolicy.RenameUnique:
                case FileConflictPolicy.Overwrite:
                default:
                    // Con "Sostituisci" si arriva qui quando il PDF presente è
                    // di un'altra fattura che ha lo stesso nome (Windows non
                    // distingue le maiuscole, e "Rossi S.r.l." e "ROSSI SRL"
                    // danno lo stesso nome): sovrascriverlo la farebbe perdere.
                    fileName = InvoiceFileNaming.MakeUnique(fileName,
                        candidate => run.WroteIn(folder, candidate) || File.Exists(Path.Combine(folder, candidate)));
                    target = Path.Combine(folder, fileName);
                    wasRenamed = true;
                    break;
            }
        }

        var (written, error) = WriteAtomically(folder, fileName, content, overwrite, run);
        if (written is null)
        {
            return BatchItemResult.Failed(sourcePath, WriteFailureMessage(error!, fileName),
                name, summary, key, signatures, BatchFailureKind.Destination);
        }

        if (!string.Equals(written, target, StringComparison.OrdinalIgnoreCase))
        {
            target = written; // un file con quel nome è comparso nel frattempo
            wasRenamed = true;
        }

        run.WrittenPaths.Add(target);
        run.NextSequence++;

        var (originalPath, originalFailure) = options.AlsoSaveOriginal && !savedAsIs && !isSenderContent
            ? WriteOriginal(document, folder, target, run)
            : (null, null);

        var converted = BatchItemResult.Converted(sourcePath, target, name, summary, key,
            isSenderContent: isSenderContent,
            wasRenamed: wasRenamed,
            invoiceKeys: invoiceKeys,
            signatures: signatures,
            originalOutputPath: originalPath,
            savedAsIs: savedAsIs,
            originalFailure: originalFailure);

        try
        {
            // Il chiamante (la UI) può ricordare subito questo documento, così
            // un'interruzione poco dopo non lo fa riconvertire. Un errore qui
            // non deve far perdere il lavoro appena scritto.
            options.OnConverted?.Invoke(converted);
        }
        catch (Exception)
        {
            // Volutamente ignorato: il PDF è già salvato, si va avanti.
        }

        return converted;
    }

    /// <summary>
    /// Accanto al PDF appena scritto, il documento originale contenuto nel
    /// file firmato (per le fatture l'XML), con lo stesso nome e la sua
    /// estensione. Solo per i documenti estratti da un file firmato: un XML
    /// scelto a mano è già lui l'originale, e un PDF firmato è già il PDF
    /// scritto. Un file con quel nome che non è lo stesso documento non si
    /// tocca mai: il nuovo prende " (2)". Se è identico si riusa. Se non si
    /// può scrivere, il secondo valore dice perché.
    /// </summary>
    private static (string? Path, string? Failure) WriteOriginal(
        OpenedDocument document, string folder, string pdfPath, RunState run)
    {
        if (!document.FromSignedFile
            || document.OriginalContent.Length == 0
            || !SavedAsIsPolicy.IsAllowed(document.OriginalExtension))
        {
            return (null, null);
        }

        var originalName = Path.ChangeExtension(Path.GetFileName(pdfPath), DotExtensionOf(document));
        var target = Path.Combine(folder, originalName);

        if (run.WroteIn(folder, originalName)
            || (File.Exists(target) && !HasContent(target, document.OriginalContent)))
        {
            originalName = InvoiceFileNaming.MakeUnique(originalName,
                candidate => run.WroteIn(folder, candidate) || File.Exists(Path.Combine(folder, candidate)));
            target = Path.Combine(folder, originalName);
        }

        if (File.Exists(target))
        {
            return (target, null); // lo stesso documento è già lì, identico
        }

        var (written, error) = WriteAtomically(folder, originalName, document.OriginalContent, overwrite: false, run);
        if (written is null)
        {
            return (null, Lowercase(WriteFailureMessage(error!, originalName)));
        }

        run.WrittenPaths.Add(written);
        return (written, null);
    }

    /// <summary>Estensione del documento originale con il punto; ".bin" se non si conosce, mai un punto solo.</summary>
    private static string DotExtensionOf(OpenedDocument document)
    {
        var extension = (document.OriginalExtension ?? string.Empty).Trim().TrimStart('.');
        return extension.Length > 0 ? "." + extension : ".bin";
    }

    /// <summary>Messaggio per chi non può scrivere in una cartella (sola lettura, permessi).</summary>
    public const string CannotWriteHereMessage = "Non si può scrivere in questa cartella.";

    /// <summary>
    /// Prima su un file temporaneo, poi al suo posto: se il PC si spegne o il
    /// disco (o la chiavetta) si riempie a metà, non resta un file troncato
    /// con il nome giusto (che sembrerebbe buono e verrebbe saltato la volta
    /// dopo), né il file temporaneo. Con <paramref name="overwrite"/> false
    /// non si scrive mai sopra a un file: se uno con quel nome è comparso dopo
    /// i controlli (un altro programma, una sincronizzazione), il nuovo prende
    /// un nome libero " (2)". Restituisce il percorso scritto, o l'errore.
    /// </summary>
    private static (string? Path, Exception? Error) WriteAtomically(
        string folder, string fileName, byte[] content, bool overwrite, RunState run)
    {
        const int MaxMoveAttempts = 5;

        var target = Path.Combine(folder, fileName);
        var temp = target + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        run.Temps.Add(temp);
        try
        {
            File.WriteAllBytes(temp, content);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(temp, target, overwrite);
                    return (target, null);
                }
                catch (IOException) when (!overwrite && attempt < MaxMoveAttempts && File.Exists(target))
                {
                    var taken = fileName;
                    fileName = InvoiceFileNaming.MakeUnique(taken,
                        candidate => run.WroteIn(folder, candidate) || File.Exists(Path.Combine(folder, candidate)));
                    target = Path.Combine(folder, fileName);
                }
            }
        }
        catch (Exception ex)
        {
            return (null, ex);
        }
        finally
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }

                run.Temps.Remove(temp);
            }
            catch (Exception)
            {
                // Non si è potuto nemmeno cancellare: l'errore che conta è quello
                // sopra. Resta annotato: lo toglie RemoveLeftoverTempFiles.
            }
        }
    }

    /// <summary>
    /// Il file è rovinato o arrivato incompleto (riscaricarlo può servire) solo
    /// per questi codici. Gli altri (fattura semplificata, versione non
    /// gestita, formato non riconosciuto, file troppo grande, PDF non
    /// disegnabile…) non cambiano riscaricando.
    /// </summary>
    internal static BatchFailureKind FailureKindOf(ApriP7MException ex) => ex.Code switch
    {
        ErrorCode.EmptyFile or ErrorCode.NotValidCms or ErrorCode.CmsHasNoContent or ErrorCode.CmsContentUnreadable
            or ErrorCode.TimestampedFileUnreadable or ErrorCode.InvoiceParseFailed or ErrorCode.ZipCorrupted
            => BatchFailureKind.Unreadable,
        _ => BatchFailureKind.Other
    };

    /// <summary>
    /// Perché non si è potuto scrivere, detto semplice: la cartella di sola
    /// lettura (o senza permessi, o una chiavetta protetta), il disco pieno,
    /// la cartella sparita; altrimenti il messaggio generico di sempre.
    /// </summary>
    internal static string WriteFailureMessage(Exception error, string fileName)
    {
        // Codici di Windows nella parte bassa di HResult.
        const int ErrorWriteProtect = 0x13;
        const int ErrorHandleDiskFull = 0x27;
        const int ErrorDiskFull = 0x70;

        return error switch
        {
            UnauthorizedAccessException => CannotWriteHereMessage,
            DirectoryNotFoundException => "Non si può scrivere in questa cartella: non si trova più (per esempio una chiavetta scollegata).",
            IOException io when (io.HResult & 0xFFFF) == ErrorWriteProtect => CannotWriteHereMessage,
            IOException io when (io.HResult & 0xFFFF) is ErrorDiskFull or ErrorHandleDiskFull
                => "Non si può scrivere in questa cartella: il disco o la chiavetta sono pieni.",
            _ => $"Non è stato possibile salvare \"{fileName}\" nella cartella di destinazione."
        };
    }

    private static string Lowercase(string sentence)
        => sentence.Length > 0 ? char.ToLowerInvariant(sentence[0]) + sentence[1..] : sentence;

    /// <summary>true se il file contiene esattamente questi byte; nel dubbio false.</summary>
    private static bool HasContent(string path, byte[] content)
    {
        try
        {
            return new FileInfo(path).Length == content.Length
                   && File.ReadAllBytes(path).AsSpan().SequenceEqual(content);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Il PDF da scrivere: la copia leggibile per le fatture XML (disegnata
    /// ora, se l'apertura l'ha rimandata), il contenuto originale se il
    /// documento è già un PDF; in quel caso <c>IsSenderContent</c> è true
    /// perché il PDF è quello arrivato dal mittente. Per tutto il resto non
    /// c'è niente da convertire.
    /// </summary>
    private static (byte[]? Content, bool IsSenderContent) SelectPdfContent(OpenedDocument document)
    {
        if (document.ReadablePdf is { Length: > 0 } readable)
        {
            return (readable, false);
        }

        if (document.RenderReadablePdf?.Invoke() is { Length: > 0 } rendered)
        {
            return (rendered, false);
        }

        if (document.Kind == FileKind.Pdf && document.OriginalContent.Length > 0)
        {
            return (document.OriginalContent, true);
        }

        return (null, false);
    }

    private static string PrepareDestination(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            // Questo sì è un errore che ferma tutto: senza cartella non si
            // salva nulla.
            throw new ApriP7MException(ErrorCode.Unexpected,
                "Non è stato possibile usare la cartella di destinazione scelta.",
                "Batch.BatchConverter", ex);
        }

        return folder;
    }
}
