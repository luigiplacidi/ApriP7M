using ApriP7M.Core.Invoice;
using ApriP7M.Core.Signatures;

namespace ApriP7M.Core.Batch;

/// <summary>Esito dell'elaborazione di un singolo documento.</summary>
public enum BatchItemStatus
{
    Converted = 0,
    Skipped = 1,
    Failed = 2,

    /// <summary>
    /// Già convertito in una conversione precedente (vedi
    /// <see cref="BatchConversionOptions.IsAlreadyConverted"/>): saltato.
    /// </summary>
    AlreadyConverted = 3
}

/// <summary>
/// Perché un documento non si è convertito, quanto basta per dare il
/// consiglio giusto (vedi <see cref="BatchOutcome.ProblemAdvice"/>).
/// </summary>
public enum BatchFailureKind
{
    /// <summary>
    /// Un altro motivo, per cui riscaricare il file non serve: fattura
    /// semplificata, versione non gestita, PDF che non si riesce a disegnare.
    /// </summary>
    Other = 0,

    /// <summary>Il file (o una voce dello ZIP) è illeggibile o rovinato: si può riscaricare.</summary>
    Unreadable = 1,

    /// <summary>
    /// Il PDF non si è potuto scrivere nella cartella di destinazione (disco
    /// pieno, sola lettura, chiavetta scollegata, un file con il nome della cartella).
    /// </summary>
    Destination = 2
}

/// <summary>Etichette in italiano degli esiti, per interfaccia e riepilogo CSV.</summary>
public static class BatchStatusText
{
    public static string Label(BatchItemStatus status) => status switch
    {
        BatchItemStatus.Converted => "Convertito",
        BatchItemStatus.Skipped => "Saltato",
        // "Non convertito", non "Errore": dice cosa è successo al documento,
        // senza l'aria di un guasto (anche nella colonna "Esito" degli elenchi).
        BatchItemStatus.Failed => "Non convertito",
        BatchItemStatus.AlreadyConverted => "Già convertito",
        _ => "Non convertito"
    };
}

/// <summary>
/// Esito di un documento della conversione in blocco. Di norma c'è una riga per
/// file, ma un archivio ZIP può contenere più documenti: in quel caso più righe
/// condividono lo stesso <see cref="SourcePath"/>.
/// </summary>
public sealed class BatchItemResult
{
    /// <summary>Messaggio delle righe <see cref="BatchItemStatus.AlreadyConverted"/>.</summary>
    public const string AlreadyConvertedMessage = "Già convertito in una conversione precedente.";

    /// <summary>Messaggio dei documenti salvati com'è (vedi <see cref="SavedAsIs"/>).</summary>
    public const string SavedAsIsMessage = "Salvato com'è: non è un PDF";

    /// <summary>Percorso del file di partenza.</summary>
    public required string SourcePath { get; init; }

    /// <summary>
    /// Percorso del file prodotto: il PDF, oppure il documento salvato com'è
    /// (<see cref="SavedAsIs"/>); nullo se saltato o in errore.
    /// </summary>
    public string? OutputPath { get; init; }

    /// <summary>
    /// Percorso del documento originale salvato accanto al PDF (per le fatture
    /// l'XML), con lo stesso nome: solo con
    /// <see cref="BatchConversionOptions.AlsoSaveOriginal"/> e per i documenti
    /// contenuti in un file firmato. Nullo altrimenti.
    /// </summary>
    public string? OriginalOutputPath { get; init; }

    /// <summary>
    /// true se il documento firmato non poteva diventare PDF (Word, testo,
    /// immagine…) ed è stato salvato com'è, con la sua estensione. Conta fra i
    /// convertiti: niente va perso, e non è un problema.
    /// </summary>
    public bool SavedAsIs { get; init; }

    /// <summary>
    /// true se il PDF è pronto ma il documento originale chiesto con
    /// <see cref="BatchConversionOptions.AlsoSaveOriginal"/> non si è potuto
    /// salvare: il motivo è in <see cref="ErrorMessage"/> ("PDF pronto, ma…").
    /// Una sola riga per documento, contata fra i problemi.
    /// </summary>
    public bool OriginalNotSaved { get; init; }

    /// <summary>Inizio del messaggio delle righe <see cref="OriginalNotSaved"/>.</summary>
    public const string OriginalNotSavedMessage = "PDF pronto, ma il documento originale non si è potuto salvare: ";

    /// <summary>
    /// Firme lette dal file che conteneva il documento (vedi
    /// <see cref="OpenedDocument.Signatures"/>); vuota per i file non firmati
    /// e per le righe che riguardano il file intero.
    /// </summary>
    public IReadOnlyList<SignatureInfo> Signatures { get; init; } = [];

    public required BatchItemStatus Status { get; init; }

    /// <summary>
    /// Messaggio leggibile in italiano: valorizzato quando il documento è stato
    /// saltato o è andato in errore, quando è stato salvato com'è
    /// (<see cref="SavedAsIsMessage"/>) e quando il PDF è pronto ma il
    /// documento originale no (<see cref="OriginalNotSaved"/>, messaggio che
    /// inizia con <see cref="OriginalNotSavedMessage"/>); altrimenti nullo.
    /// Non contiene mai il contenuto del documento.
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Con <see cref="BatchItemStatus.Failed"/>: perché non si è convertito.</summary>
    public BatchFailureKind FailureKind { get; init; }

    /// <summary>Nome del documento all'interno del file (utile per gli ZIP).</summary>
    public string? DocumentName { get; init; }

    /// <summary>Dati di testata della fattura, quando il documento è una fattura.</summary>
    public InvoiceSummary? Invoice { get; init; }

    /// <summary>
    /// Chiave stabile del documento (vedi <see cref="BatchDocumentKey"/>): il
    /// chiamante salva quelle delle righe convertite e le usa con
    /// <see cref="BatchConversionOptions.IsAlreadyConverted"/> per passare ai
    /// documenti successivi. Nulla per le righe che riguardano il file intero
    /// (file illeggibile, entry ZIP rovinate).
    /// </summary>
    public string? DocumentKey { get; init; }

    /// <summary>
    /// true se il PDF scritto è quello arrivato dal mittente (estratto da un
    /// .p7m o da uno ZIP), non la copia di cortesia generata dall'app: chi
    /// salva deve marcarlo come proveniente da Internet, come un allegato.
    /// </summary>
    public bool IsSenderContent { get; init; }

    /// <summary>
    /// File scritti per questa riga che arrivano dal mittente e vanno marcati
    /// come provenienti da Internet: il PDF o il documento salvato com'è se
    /// sono quelli del mittente (<see cref="IsSenderContent"/>), e il documento
    /// originale estratto dal file firmato. La copia di cortesia disegnata
    /// dall'app non c'è.
    /// </summary>
    public IReadOnlyList<string> FilesFromSender
    {
        get
        {
            if (Status != BatchItemStatus.Converted)
            {
                return [];
            }

            var files = new List<string>(2);
            if (IsSenderContent && !string.IsNullOrEmpty(OutputPath))
            {
                files.Add(OutputPath);
            }

            if (!string.IsNullOrEmpty(OriginalOutputPath))
            {
                files.Add(OriginalOutputPath);
            }

            return files;
        }
    }

    /// <summary>
    /// true se il file sorgente era un archivio ZIP senza nessun documento
    /// convertibile (vuoto, o con soli metadati/XML che non sono fatture): non
    /// è un "problema" da elencare come i file rovinati, solo un archivio
    /// senza fatture dentro una cartella di tante.
    /// </summary>
    public bool IsEmptyArchive { get; init; }

    /// <summary>
    /// true se il nome del PDF proposto era già usato (da un altro documento di
    /// questo stesso lavoro o da un file già nella cartella) e
    /// <see cref="InvoiceFileNaming.MakeUnique"/> l'ha dovuto cambiare
    /// aggiungendo " (2)", " (3)"... Non è detto dal solo nome finale: un file
    /// originale chiamato per esempio "fattura (1).xml" produce un PDF che
    /// finisce per "(1)" senza che ci sia stata nessuna collisione.
    /// </summary>
    public bool WasRenamed { get; init; }

    /// <summary>
    /// true se il documento è stato saltato perché è la stessa fattura di un
    /// altro file già convertito in questo stesso giro (vedi <see cref="InvoiceIdentity"/>):
    /// niente PDF e niente riga nell'elenco per Excel, altrimenti i totali raddoppiano.
    /// </summary>
    public bool IsDuplicate { get; init; }

    /// <summary>
    /// Identità delle fatture contenute nel documento (una per corpo, vedi
    /// <see cref="InvoiceIdentity"/>); vuota per i documenti che non sono
    /// fatture. Il chiamante le ricorda insieme a <see cref="DocumentKey"/>:
    /// così la stessa fattura arrivata da un file riscaricato, copiato o
    /// spostato risulta già convertita.
    /// </summary>
    public IReadOnlyList<string> InvoiceKeys { get; init; } = [];

    public static BatchItemResult Converted(
        string sourcePath, string outputPath, string? documentName, InvoiceSummary? invoice,
        string? documentKey = null, bool isSenderContent = false, bool wasRenamed = false,
        IReadOnlyList<string>? invoiceKeys = null, IReadOnlyList<SignatureInfo>? signatures = null,
        string? originalOutputPath = null, bool savedAsIs = false, string? originalFailure = null) => new()
        {
            SourcePath = sourcePath,
            OutputPath = outputPath,
            Status = BatchItemStatus.Converted,
            DocumentName = documentName,
            Invoice = invoice,
            DocumentKey = documentKey,
            IsSenderContent = isSenderContent,
            WasRenamed = wasRenamed,
            InvoiceKeys = invoiceKeys ?? [],
            Signatures = signatures ?? [],
            OriginalOutputPath = originalOutputPath,
            SavedAsIs = savedAsIs,
            OriginalNotSaved = originalFailure is not null,
            ErrorMessage = savedAsIs
                ? SavedAsIsMessage
                : originalFailure is null ? null : OriginalNotSavedMessage + originalFailure
        };

    public static BatchItemResult Skipped(
        string sourcePath, string reason, string? documentName = null, InvoiceSummary? invoice = null,
        string? documentKey = null, bool isEmptyArchive = false,
        IReadOnlyList<SignatureInfo>? signatures = null) => new()
        {
            SourcePath = sourcePath,
            Status = BatchItemStatus.Skipped,
            ErrorMessage = reason,
            DocumentName = documentName,
            Invoice = invoice,
            DocumentKey = documentKey,
            IsEmptyArchive = isEmptyArchive,
            Signatures = signatures ?? []
        };

    public static BatchItemResult Failed(
        string sourcePath, string error, string? documentName = null, InvoiceSummary? invoice = null,
        string? documentKey = null, IReadOnlyList<SignatureInfo>? signatures = null,
        BatchFailureKind failureKind = BatchFailureKind.Other) => new()
        {
            SourcePath = sourcePath,
            Status = BatchItemStatus.Failed,
            ErrorMessage = error,
            FailureKind = failureKind,
            DocumentName = documentName,
            Invoice = invoice,
            DocumentKey = documentKey,
            Signatures = signatures ?? []
        };

    public static BatchItemResult AlreadyConverted(
        string sourcePath, string documentKey, string? documentName = null, InvoiceSummary? invoice = null,
        IReadOnlyList<SignatureInfo>? signatures = null) => new()
        {
            SourcePath = sourcePath,
            Status = BatchItemStatus.AlreadyConverted,
            ErrorMessage = AlreadyConvertedMessage,
            DocumentName = documentName,
            Invoice = invoice,
            DocumentKey = documentKey,
            Signatures = signatures ?? []
        };

    /// <summary>
    /// Documento saltato perché è la stessa fattura di un altro già convertito
    /// in questo giro: niente PDF e niente riga nell'elenco per Excel.
    /// </summary>
    public static BatchItemResult Duplicate(
        string sourcePath, string reason, string? documentName, InvoiceSummary? invoice,
        string? documentKey, IReadOnlyList<string> invoiceKeys,
        IReadOnlyList<SignatureInfo>? signatures = null) => new()
        {
            SourcePath = sourcePath,
            Status = BatchItemStatus.Skipped,
            ErrorMessage = reason,
            DocumentName = documentName,
            Invoice = invoice,
            DocumentKey = documentKey,
            InvoiceKeys = invoiceKeys,
            IsDuplicate = true,
            Signatures = signatures ?? []
        };
}
