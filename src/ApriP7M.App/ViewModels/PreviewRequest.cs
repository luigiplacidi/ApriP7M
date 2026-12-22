namespace ApriP7M.App.ViewModels;

/// <summary>
/// Ciò che si passa all'anteprima quando un file ha dato più documenti (per
/// esempio un archivio ZIP): il documento da mostrare e i suoi "fratelli", così
/// l'anteprima può dire "Documento 1 di 3" e passare agli altri. Con un solo
/// documento, o aprendo dalla cronologia, basta passare il <see cref="ResultItem"/>.
/// </summary>
public sealed record PreviewRequest(ResultItem Item, IReadOnlyList<ResultItem> Siblings, string? SourceName);
