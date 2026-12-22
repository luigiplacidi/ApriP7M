namespace ApriP7M.Core.Batch;

/// <summary>Come chiamare i PDF prodotti.</summary>
public enum BatchNamingScheme
{
    /// <summary>Nome del file di partenza, con estensione ".pdf".</summary>
    OriginalName = 0,

    /// <summary>
    /// Dati della fattura: <c>data_fornitore_numero.pdf</c>. Se i dati non ci
    /// sono (allegato non fattura, campi vuoti) si ripiega sul nome originale.
    /// </summary>
    InvoiceMetadata = 1,

    /// <summary>
    /// Schema scelto dall'utente con segnaposto (vedi <see cref="FileNamePattern"/>),
    /// valido per qualsiasi documento, non solo per le fatture.
    /// </summary>
    Custom = 2
}

/// <summary>Cosa fare quando nella cartella di destinazione il nome è già occupato.</summary>
public enum FileConflictPolicy
{
    /// <summary>Aggiunge " (2)", " (3)"... al nome. Nessun file viene perso.</summary>
    RenameUnique = 0,

    /// <summary>Sovrascrive il file esistente.</summary>
    Overwrite = 1,

    /// <summary>Lascia il file esistente e segna il documento come saltato.</summary>
    Skip = 2
}

/// <summary>Impostazioni di una conversione in blocco.</summary>
public sealed class BatchConversionOptions
{
    /// <summary>
    /// Cartella dove salvare i PDF con <see cref="OutputLocation.Folder"/>.
    /// Viene creata se non esiste. I PDF che si trovano già qui dentro (o in
    /// una sottocartella) non vengono convertiti: vedi <see cref="BatchConverter.IsInDestination"/>.
    /// Con <see cref="OutputLocation.NextToOriginals"/> non si usa.
    /// </summary>
    public required string DestinationFolder { get; init; }

    /// <summary>
    /// Dove mettere i risultati: nella cartella scelta (come sempre) o accanto
    /// a ogni file di partenza (vedi <see cref="OutputPlacement"/>). Con
    /// "accanto" i PDF normali scelti non si copiano accanto a sé stessi.
    /// </summary>
    public OutputLocation Location { get; init; } = OutputLocation.Folder;

    /// <summary>
    /// Salva anche il documento originale contenuto nei file firmati (.p7m,
    /// .tsd, .m7m): per le fatture il file XML, con lo stesso nome del PDF.
    /// Spenta di solito: chi non la sceglie ha soltanto i PDF, come sempre.
    /// </summary>
    public bool AlsoSaveOriginal { get; init; }

    /// <summary>Schema di rinomina dei PDF prodotti.</summary>
    public BatchNamingScheme NamingScheme { get; init; } = BatchNamingScheme.InvoiceMetadata;

    /// <summary>Schema usato con <see cref="BatchNamingScheme.Custom"/>, es. "{data}_{nome}".</summary>
    public string? NamingPattern { get; init; }

    /// <summary>Data per il segnaposto {oggi}; null = oggi. Serve a rendere i test ripetibili.</summary>
    public DateTime? Today { get; init; }

    /// <summary>Comportamento in caso di nome già esistente.</summary>
    public FileConflictPolicy OnFileExists { get; init; } = FileConflictPolicy.RenameUnique;

    /// <summary>
    /// Dice se un documento è già stato convertito in una conversione
    /// precedente nella cartella indicata (primo argomento: la cartella in cui
    /// andrebbe il suo risultato), data la sua chiave (vedi <see cref="BatchDocumentKey"/>).
    /// La storia vale per cartella: con "accanto ai file originali" ogni
    /// documento ha la sua.
    /// I documenti già convertiti vengono saltati, così ripetendo una
    /// conversione interrotta si passa ai successivi.
    /// La Core non salva nulla: ricordare le chiavi è compito del chiamante,
    /// che le ricava da <see cref="BatchItemResult.DocumentKey"/> delle righe
    /// convertite. <c>null</c> = nessun documento è considerato già convertito.
    /// </summary>
    public Func<string, string, bool>? IsAlreadyConverted { get; init; }

    /// <summary>
    /// Chiamata subito dopo ogni PDF scritto, con il risultato di quel
    /// documento (<see cref="BatchItemResult.DocumentKey"/> e
    /// <see cref="BatchItemResult.OutputPath"/> già pronti). Serve al
    /// chiamante per ricordare i documenti fatti man mano, non solo a fine
    /// lavoro: così un'interruzione a metà non fa ripetere ciò che era già
    /// stato scritto. Viene invocata sul thread di lavoro della conversione
    /// (<see cref="BatchConverter.ConvertAsync"/> gira su un thread separato),
    /// e un suo eventuale errore non interrompe la conversione.
    /// </summary>
    public Action<BatchItemResult>? OnConverted { get; init; }

    /// <summary>
    /// Con <see cref="FileConflictPolicy.Overwrite"/>: dice se il PDF con
    /// questo nome, già presente nella cartella (primo argomento), era stato scritto per uno
    /// di questi documenti (chiave del documento o identità delle sue fatture,
    /// vedi <see cref="BatchItemResult.InvoiceKeys"/>). Si sovrascrive solo in
    /// quel caso; altrimenti il nuovo PDF prende un nome libero " (2)": Windows
    /// non distingue le maiuscole e "Rossi S.r.l." e "ROSSI SRL" danno lo
    /// stesso nome, ma sono fatture diverse. <c>null</c> = si sovrascrive
    /// sempre (il chiamante non ha memoria delle conversioni precedenti).
    /// </summary>
    public Func<string, string, IReadOnlyList<string>, bool>? WasWrittenFor { get; init; }
}
