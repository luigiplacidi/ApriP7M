using ApriP7M.Core.Containers;
using ApriP7M.Core.Detection;
using ApriP7M.Core.Invoice;
using ApriP7M.Core.P7m;
using ApriP7M.Core.Pdf;
using ApriP7M.Core.Signatures;
using ApriP7M.Core.Zip;

namespace ApriP7M.Core;

/// <summary>Un risultato pronto per essere mostrato/salvato.</summary>
public sealed class OpenedDocument
{
    public required string DisplayName { get; init; }
    public required FileKind Kind { get; init; }

    /// <summary>Contenuto originale estratto (PDF/XML/altro).</summary>
    public required byte[] OriginalContent { get; init; }
    public required string OriginalExtension { get; init; }

    /// <summary>PDF leggibile di cortesia, presente solo per le fatture XML.</summary>
    public byte[]? ReadablePdf { get; init; }

    /// <summary>
    /// Dati di testata della fattura (data, fornitore, numero, totale), presenti
    /// solo per le fatture XML. Servono a chi rinomina o riepiloga i documenti,
    /// per esempio la conversione in blocco.
    /// </summary>
    public InvoiceSummary? InvoiceSummary { get; init; }

    /// <summary>Allegati estratti (es. da fattura XML).</summary>
    public IReadOnlyList<EmbeddedAttachment> Attachments { get; init; } = Array.Empty<EmbeddedAttachment>();

    /// <summary>
    /// Firme lette dalle buste che contengono il documento, dalla più esterna
    /// alla più interna (un .pdf.p7m.p7m ne ha almeno due, livelli 1 e 2). I
    /// documenti dentro uno ZIP firmato hanno anche le firme della busta dello
    /// ZIP. Vuota per i file non firmati.
    /// </summary>
    public IReadOnlyList<SignatureInfo> Signatures { get; init; } = [];

    /// <summary>
    /// Marche temporali del file con marca (.tsd, .m7m) che contiene il
    /// documento. Vuota per tutti gli altri file.
    /// </summary>
    public IReadOnlyList<TimestampInfo> Timestamps { get; init; } = [];

    /// <summary>
    /// Posizione del documento nel file aperto: "0" per un file semplice, "k"
    /// per la k-esima voce utile di uno ZIP (da 0), "k/j" per uno ZIP dentro
    /// uno ZIP. Conta tutte le voci utili dell'archivio, anche quelle che poi
    /// non si aprono: così la posizione di un documento non cambia se un'altra
    /// voce diventa leggibile (per esempio dopo un aggiornamento dell'app).
    /// </summary>
    internal string EntryPath { get; init; } = "0";

    /// <summary>true se il documento è stato estratto da un archivio ZIP.</summary>
    internal bool FromArchive { get; init; }

    /// <summary>
    /// true se il documento è stato estratto da un file firmato (.p7m) o con
    /// marca temporale (.tsd, .m7m), anche attraverso uno ZIP: il contenuto
    /// è un documento a sé, che altrimenti l'utente non avrebbe.
    /// </summary>
    internal bool FromSignedFile { get; init; }

    /// <summary>
    /// Solo nella conversione in blocco: disegna il PDF di cortesia quando
    /// serve davvero, invece che all'apertura (vedi <see cref="DocumentService.OpenForBatch"/>).
    /// </summary>
    internal Func<byte[]>? RenderReadablePdf { get; init; }
}

/// <summary>
/// Punto d'ingresso della logica: dato un file, decide cosa fare e produce uno o
/// più <see cref="OpenedDocument"/>. Tutto in locale, niente rete.
/// </summary>
public sealed class DocumentService
{
    // Aspetto del PDF di cortesia. Null = tema Classico, cioè il PDF di sempre
    // di sempre: chi non sceglie nulla non vede alcun cambiamento.
    private readonly InvoiceTheme? _invoiceTheme;

    // Chi disegna il PDF di cortesia: sempre InvoicePdfRenderer, tranne nei
    // test che vogliono contare quante volte viene chiamato.
    private readonly Func<InvoiceModel, InvoiceTheme?, byte[]> _render;

    public DocumentService(InvoiceTheme? invoiceTheme = null)
        : this(invoiceTheme, InvoicePdfRenderer.Render)
    {
    }

    internal DocumentService(InvoiceTheme? invoiceTheme, Func<InvoiceModel, InvoiceTheme?, byte[]> render)
    {
        _invoiceTheme = invoiceTheme;
        _render = render;
    }

    // Difesa contro file firmati un numero assurdo di volte o costruiti ad arte:
    // oltre questa profondità di srotolamento smettiamo e segnaliamo l'errore.
    private const int MaxNesting = 12;

    // Oltre questa dimensione non carichiamo il file in memoria: un file enorme
    // (o passato per sbaglio) causerebbe un OutOfMemory e la chiusura dell'app.
    private const long MaxFileBytes = 250L * 1024 * 1024; // 250 MB

    /// <summary>
    /// Come si sta aprendo un file: dove annotare le entry ZIP illeggibili e
    /// quelle che sono fatture semplificate, il budget di decompressione
    /// condiviso e se rimandare il disegno dei PDF.
    /// </summary>
    private sealed record OpenScope(
        ICollection<string>? UnreadableEntries,
        ICollection<string>? SimplifiedEntries,
        ZipBudget Budget,
        bool DeferRender);

    /// <summary>
    /// Le buste firmate attraversate per arrivare a un documento: quante sono
    /// (il livello della prossima è Count + 1) e le firme raccolte, dalla più
    /// esterna. Non si conta dalle firme, perché una busta può averne nessuna o più d'una.
    /// Porta con sé anche le marche temporali dei file con marca (.tsd, .m7m)
    /// attraversati: non sono buste firmate e non cambiano il livello.
    /// </summary>
    private sealed record Envelopes(int Count, IReadOnlyList<SignatureInfo> Signatures, IReadOnlyList<TimestampInfo> Timestamps)
    {
        public static readonly Envelopes None = new(0, [], []);

        /// <summary>true se si è passati da almeno una busta firmata o un file con marca.</summary>
        public bool Any => Count > 0 || Timestamps.Count > 0;

        /// <summary>Una busta in più, con le sue firme dopo quelle esterne.</summary>
        public Envelopes Inside(IReadOnlyList<SignatureInfo> signatures)
            => this with { Count = Count + 1, Signatures = [.. Signatures, .. signatures] };

        /// <summary>Dentro un file con marca temporale: le sue marche dopo quelle esterne.</summary>
        public Envelopes Stamped(IReadOnlyList<TimestampInfo> timestamps)
            => this with { Timestamps = [.. Timestamps, .. timestamps] };
    }

    /// <summary>Apre un file dal disco e restituisce i documenti risultanti.</summary>
    public IReadOnlyList<OpenedDocument> Open(string filePath)
        => Open(filePath, new OpenScope(null, null, new ZipBudget(), DeferRender: false));

    /// <summary>
    /// Apertura per la conversione in blocco. Rispetto a <see cref="Open(string)"/>:
    /// <list type="bullet">
    /// <item>annota in <paramref name="unreadableEntries"/> i nomi delle entry
    /// ZIP che non si sono potute aprire (l'apertura singola le scarta in
    /// silenzio per mostrare comunque i documenti validi; la conversione invece
    /// deve dirlo all'utente); le fatture semplificate finiscono invece in
    /// <paramref name="simplifiedEntries"/>, perché non sono file rovinati;</item>
    /// <item>non disegna subito i PDF di cortesia: ogni documento ha
    /// <see cref="OpenedDocument.RenderReadablePdf"/> da chiamare solo se va
    /// davvero convertito. Uno ZIP già tutto convertito non viene ridisegnato,
    /// e "Interrompi" si ferma fra un documento e l'altro anche dentro lo ZIP.
    /// Estrazione, firma e lettura dell'XML restano immediate: costano poco e
    /// servono a riconoscere il documento.</item>
    /// </list>
    /// </summary>
    internal IReadOnlyList<OpenedDocument> OpenForBatch(
        string filePath, ICollection<string> unreadableEntries, ICollection<string> simplifiedEntries)
        => Open(filePath, new OpenScope(unreadableEntries, simplifiedEntries, new ZipBudget(), DeferRender: true));

    private IReadOnlyList<OpenedDocument> Open(string filePath, OpenScope scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (!File.Exists(filePath))
        {
            throw new ApriP7MException(ErrorCode.FileNotFound,
                "Il file non esiste o non è più disponibile.", "DocumentService");
        }

        var size = new FileInfo(filePath).Length;
        if (size > MaxFileBytes)
        {
            throw new ApriP7MException(ErrorCode.FileTooLarge,
                "Il file è troppo grande da aprire (oltre 250 MB). Apri P7M è pensato per documenti, non per file di grandi dimensioni.",
                "DocumentService");
        }

        var kind = FileTypeDetector.Detect(filePath);
        var fileName = Path.GetFileName(filePath);
        var bytes = File.ReadAllBytes(filePath);
        return Open(bytes, fileName, kind, depth: 0, position: "", scope, Envelopes.None);
    }

    /// <summary>Apre un buffer (es. una entry di uno ZIP) e ne ricava i documenti.</summary>
    public IReadOnlyList<OpenedDocument> Open(byte[] bytes, string fileName, FileKind? known = null)
        => Open(bytes, fileName, known, depth: 0, position: "", new OpenScope(null, null, new ZipBudget(), DeferRender: false), Envelopes.None);

    /// <param name="position">
    /// Posizione nel file di partenza ("" = il file stesso, "k" = voce k di uno
    /// ZIP, "k/j" = voce j dello ZIP che sta alla voce k): diventa
    /// <see cref="OpenedDocument.EntryPath"/>.
    /// </param>
    private IReadOnlyList<OpenedDocument> Open(
        byte[] bytes, string fileName, FileKind? known, int depth, string position, OpenScope scope, Envelopes envelopes)
    {
        var kind = known ?? FileTypeDetector.Detect(bytes, fileName);

        return kind switch
        {
            FileKind.P7m => OpenFromP7m(bytes, fileName, depth, position, scope, envelopes),
            FileKind.InvoiceXml => new[] { OpenFromInvoiceXml(bytes, fileName, position, scope, envelopes) },
            FileKind.Xml => new[] { PassThrough(bytes, fileName, FileKind.Xml, "xml", position, envelopes) },
            FileKind.Pdf => new[] { PassThrough(bytes, fileName, FileKind.Pdf, "pdf", position, envelopes) },
            FileKind.Zip => OpenFromZip(bytes, depth, position, scope, envelopes),
            FileKind.Tsd => OpenStamped(TsdExtractor.Extract, bytes, fileName, depth, position, scope, envelopes),
            FileKind.M7m => OpenStamped(M7mExtractor.Extract, bytes, fileName, depth, position, scope, envelopes),
            _ => throw new ApriP7MException(ErrorCode.UnsupportedFormat,
                "Questo tipo di file non è supportato da Apri P7M.", "DocumentService")
        };
    }

    /// <summary>
    /// File con marca temporale (.tsd, .m7m): si estrae il contenuto (di solito
    /// un .p7m) e lo si apre come sempre; i documenti che ne escono portano le
    /// marche lette. Come la busta firmata, non è una voce in più: la posizione
    /// resta quella del file.
    /// </summary>
    private IReadOnlyList<OpenedDocument> OpenStamped(
        Func<byte[], string, StampedContent> extract,
        byte[] bytes, string fileName, int depth, string position, OpenScope scope, Envelopes envelopes)
    {
        if (depth >= MaxNesting)
        {
            throw new ApriP7MException(ErrorCode.TimestampedFileUnreadable,
                "Il file è firmato o annidato troppe volte: non è stato possibile arrivare al documento.",
                "DocumentService");
        }

        var stamped = extract(bytes, fileName);
        return Open(stamped.Content, stamped.InnerFileName, known: null, depth + 1, position, scope,
            envelopes.Stamped(stamped.Timestamps));
    }

    private IReadOnlyList<OpenedDocument> OpenFromP7m(
        byte[] bytes, string fileName, int depth, string position, OpenScope scope, Envelopes envelopes)
    {
        if (depth >= MaxNesting)
        {
            throw new ApriP7MException(ErrorCode.NotValidCms,
                "Il file è firmato o annidato troppe volte: non è stato possibile arrivare al documento.",
                "DocumentService");
        }

        // Il livello conta le buste, non gli archivi: un .p7m dentro uno ZIP
        // non firmato è la busta 1, dentro uno ZIP firmato la busta 2.
        var extracted = CmsExtractor.Extract(bytes, fileName, envelopes.Count + 1);
        // Le marche sulle firme (CAdES-T) seguono quelle dei file con marca esterni.
        var signed = envelopes.Inside(extracted.Signatures).Stamped(extracted.Timestamps);
        var innerName = StripExt(fileName);

        // Contenuto a sua volta firmato (.p7m annidato / doppia firma) o un altro
        // formato apribile: srotoliamo con la stessa logica, riconoscendo il tipo
        // dai byte del contenuto estratto, non solo dal nome. La busta firmata
        // non è una voce in più: la posizione resta quella del file firmato.
        if (extracted.ContentKind is FileKind.P7m or FileKind.Zip or FileKind.InvoiceXml or FileKind.Tsd or FileKind.M7m
            || FileTypeDetector.Detect(extracted.Content, innerName) is FileKind.P7m)
        {
            return Open(extracted.Content, innerName, extracted.ContentKind, depth + 1, position, scope, signed);
        }

        return new[]
        {
            new OpenedDocument
            {
                DisplayName = innerName,
                Kind = extracted.ContentKind,
                OriginalContent = extracted.Content,
                OriginalExtension = extracted.SuggestedExtension,
                Signatures = signed.Signatures,
                Timestamps = signed.Timestamps,
                EntryPath = EntryPathOf(position),
                FromArchive = position.Length > 0,
                FromSignedFile = true
            }
        };
    }

    private OpenedDocument OpenFromInvoiceXml(
        byte[] xmlBytes, string fileName, string position, OpenScope scope, Envelopes envelopes)
    {
        var invoice = XmlInvoiceParser.Parse(xmlBytes);

        // In blocco il disegno si rimanda a quando il documento va davvero
        // convertito; nell'apertura singola serve subito per l'anteprima.
        var pdf = scope.DeferRender ? null : _render(invoice, _invoiceTheme);

        return new OpenedDocument
        {
            DisplayName = StripExt(fileName),
            Kind = FileKind.InvoiceXml,
            OriginalContent = xmlBytes,
            OriginalExtension = "xml",
            ReadablePdf = pdf,
            RenderReadablePdf = scope.DeferRender ? () => _render(invoice, _invoiceTheme) : null,
            InvoiceSummary = InvoiceSummary.FromInvoice(invoice),
            Attachments = invoice.Attachments,
            Signatures = envelopes.Signatures,
            Timestamps = envelopes.Timestamps,
            EntryPath = EntryPathOf(position),
            FromArchive = position.Length > 0,
            FromSignedFile = envelopes.Any
        };
    }

    private IReadOnlyList<OpenedDocument> OpenFromZip(
        byte[] zipBytes, int depth, string position, OpenScope scope, Envelopes envelopes)
    {
        // Un archivio che contiene sé stesso (o una catena di ZIP annidati)
        // porterebbe a una ricorsione senza fine e alla chiusura dell'app.
        // È un errore di sicurezza: blocca l'intero archivio, non la sola entry.
        if (depth >= MaxNesting)
        {
            throw new ApriP7MException(ErrorCode.ZipCorrupted,
                "L'archivio contiene troppi archivi uno dentro l'altro: per sicurezza non viene aperto.",
                "DocumentService");
        }

        using var ms = new MemoryStream(zipBytes);
        var entries = ZipExtractor.Extract(ms, scope.Budget);

        var docs = new List<OpenedDocument>();
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            var entryPosition = position.Length == 0
                ? index.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : position + "/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

            try
            {
                // Ogni entry viene aperta ricorsivamente con la stessa logica.
                // Le voci di uno ZIP firmato ereditano le firme della busta.
                docs.AddRange(Open(entry.Content, entry.EntryName, entry.Kind, depth + 1, entryPosition, scope, envelopes));
            }
            catch (ApriP7MException ex) when (ex.Code is not ErrorCode.ZipPathTraversal and not ErrorCode.ZipCorrupted)
            {
                // In un archivio misto non scartiamo i documenti validi per una
                // singola entry corrotta/non supportata. Gli errori di sicurezza
                // ZIP invece bloccano sempre l'intero archivio. Chi lo chiede
                // (la conversione in blocco) riceve il nome dell'entry scartata;
                // una fattura semplificata non è rovinata: va in un elenco a parte.
                if (ex.Code == ErrorCode.InvoiceSimplifiedUnsupported)
                {
                    scope.SimplifiedEntries?.Add(entry.EntryName);
                }
                else
                {
                    scope.UnreadableEntries?.Add(entry.EntryName);
                }
            }
        }

        if (docs.Count == 0)
        {
            throw new ApriP7MException(ErrorCode.ZipEmpty,
                "L'archivio non contiene file P7M, XML o PDF apribili.", "DocumentService");
        }

        return docs;
    }

    private static OpenedDocument PassThrough(
        byte[] bytes, string fileName, FileKind kind, string ext, string position, Envelopes envelopes)
        => new()
        {
            DisplayName = fileName,
            Kind = kind,
            OriginalContent = bytes,
            OriginalExtension = ext,
            Signatures = envelopes.Signatures,
            Timestamps = envelopes.Timestamps,
            EntryPath = EntryPathOf(position),
            FromArchive = position.Length > 0,
            FromSignedFile = envelopes.Any
        };

    // Il file stesso ha posizione "0": è la chiave che i documenti semplici
    // hanno sempre avuto, così la storia delle conversioni resta valida.
    private static string EntryPathOf(string position) => position.Length == 0 ? "0" : position;

    private static string StripExt(string fileName)
    {
        var name = fileName;
        if (name.EndsWith(".p7m", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }
        return name;
    }
}
