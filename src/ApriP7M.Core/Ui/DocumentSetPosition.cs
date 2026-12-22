namespace ApriP7M.Core.Ui;

/// <summary>
/// Posizione di un documento dentro un gruppo aperto dallo stesso file (per
/// esempio più documenti in un archivio ZIP): serve alla riga "Documento 1 di 3"
/// e ai pulsanti Precedente/Successivo dell'anteprima.
/// </summary>
public readonly record struct DocumentSetPosition
{
    public DocumentSetPosition(int index, int count)
    {
        Count = Math.Max(0, count);
        Index = Count == 0 ? 0 : Math.Clamp(index, 0, Count - 1);
    }

    /// <summary>Posizione del documento, da 0.</summary>
    public int Index { get; }

    public int Count { get; }

    /// <summary>La riga si mostra solo se i documenti sono più di uno.</summary>
    public bool IsMultiple => Count > 1;

    public bool HasPrevious => Index > 0;

    public bool HasNext => Index < Count - 1;

    /// <summary>Per esempio "Documento 1 di 3 dall'archivio fatture.zip".</summary>
    public string Label(string? sourceName)
    {
        var text = $"Documento {Index + 1} di {Count}";
        return string.IsNullOrWhiteSpace(sourceName)
            ? text
            : $"{text} dall'archivio {sourceName}";
    }
}
