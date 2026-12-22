using ApriP7M.Core.Detection;
using ApriP7M.Core.Signatures;

namespace ApriP7M.Core.P7m;

/// <summary>
/// Esito dell'estrazione del contenuto da un file CMS/PKCS#7 (.p7m): il
/// documento estratto e le firme lette dalla busta. Le firme sono solo
/// informazioni lette dal file: Apri P7M non ne verifica la validità legale.
/// </summary>
public sealed class CmsExtractionResult
{
    public required byte[] Content { get; init; }

    /// <summary>Tipo logico del contenuto estratto.</summary>
    public required FileKind ContentKind { get; init; }

    /// <summary>
    /// Estensione suggerita per il salvataggio (es. "pdf", "xml"), senza punto.
    /// </summary>
    public required string SuggestedExtension { get; init; }

    /// <summary>
    /// Firme di questa busta (non di quelle annidate nel contenuto), una per
    /// firmatario. Vuota se la busta non ne ha di leggibili.
    /// </summary>
    public IReadOnlyList<SignatureInfo> Signatures { get; init; } = [];

    /// <summary>
    /// Marche temporali sulle firme di questa busta (CAdES-T: attributo non
    /// firmato signatureTimeStampToken). Vuota se non ce ne sono.
    /// </summary>
    public IReadOnlyList<TimestampInfo> Timestamps { get; init; } = [];
}
