namespace ApriP7M.Core.Batch;

/// <summary>
/// Quali documenti contenuti in un file firmato si possono salvare "così come
/// sono" nelle cartelle dell'utente, durante una conversione in blocco e senza
/// chiedere nulla. Si usa un elenco di tipi ammessi, non di tipi pericolosi:
/// un elenco dei pericolosi non è mai completo (.xll, .appref-ms, .library-ms,
/// .settingcontent-ms…), mentre i documenti che si scambiano davvero con la
/// firma digitale sono pochi e noti. Niente pagine web né immagini SVG (html,
/// htm, mht, svg): possono contenere script. Decisione pura, con i test.
/// </summary>
public static class SavedAsIsPolicy
{
    /// <summary>
    /// Messaggio per un documento non ammesso: neutro, con il tipo se si legge
    /// bene e con cosa fare. Il documento resta solo nel file firmato, che si
    /// può aprire da solo con Apri P7M per salvarlo.
    /// </summary>
    public static string NotAllowedMessage(string? extension)
    {
        var clean = (extension ?? string.Empty).Trim().TrimStart('.');
        var type = IsReadable(clean) ? $" (.{clean.ToLowerInvariant()})" : "";
        return $"Questo tipo di file{type} non si salva insieme agli altri. " +
               "Il file firmato è intatto: aprilo da solo con Apri P7M per salvarlo.";
    }

    // Solo un'estensione breve di lettere e cifre finisce nel messaggio: un
    // nome strano scelto da chi ha mandato il file resta fuori. "bin" è il
    // ripiego di quando il tipo non si riconosce: non dice nulla, si omette.
    private static bool IsReadable(string extension)
        => extension.Length is > 0 and <= 10 && extension.All(char.IsAsciiLetterOrDigit)
           && !extension.Equals("bin", StringComparison.OrdinalIgnoreCase);

    // Niente programmi, script, macro né pagine web: solo documenti, disegni
    // tecnici (CAD, BIM), mappe e archivi che si scambiano firmati.
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        "pdf", "xml", "txt", "rtf", "csv",
        "doc", "docx", "odt", "xls", "xlsx", "ods", "ppt", "pptx", "ppsx", "odp", "odg",
        "jpg", "jpeg", "png", "tif", "tiff", "gif", "bmp", "heic", "webp",
        "dwg", "dxf", "dwf", "dgn", "ifc",
        "kml", "kmz", "shp",
        "eml", "msg", "zip", "7z", "rar", "p7s"
    };

    /// <summary>
    /// true se un documento con questa estensione (con o senza punto) si può
    /// salvare com'è. Un'estensione vuota o sconosciuta non è ammessa.
    /// </summary>
    public static bool IsAllowed(string? extension)
    {
        var clean = (extension ?? string.Empty).Trim().TrimStart('.');
        return clean.Length > 0 && Allowed.Contains(clean);
    }
}
