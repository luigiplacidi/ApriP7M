using ApriP7M.Core.Signatures;

namespace ApriP7M.Core.Containers;

/// <summary>
/// Quello che c'è dentro un file con marca temporale (.tsd, .m7m): il
/// documento (di solito un .p7m), il nome che gli corrisponde (il nome del
/// file senza ".tsd"/".m7m") e le marche temporali lette.
/// </summary>
public sealed record StampedContent(byte[] Content, string InnerFileName, IReadOnlyList<TimestampInfo> Timestamps)
{
    internal const string Stage = "Containers";

    internal const string UnreadableMessage =
        "Questo file con marca temporale non si legge: potrebbe essere danneggiato.";

    internal static ApriP7MException Unreadable(Exception? inner = null)
        => new(ErrorCode.TimestampedFileUnreadable, UnreadableMessage, Stage, inner);

    internal static ApriP7MException Empty()
        => new(ErrorCode.EmptyFile, "Il file è vuoto: non c'è nulla da aprire.", Stage);

    /// <summary>"contratto.pdf.p7m.tsd" → "contratto.pdf.p7m"; un nome senza quell'estensione resta com'è.</summary>
    internal static string StripExtension(string fileName, string extension)
        => fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase) && fileName.Length > extension.Length
            ? fileName[..^extension.Length]
            : fileName;
}
