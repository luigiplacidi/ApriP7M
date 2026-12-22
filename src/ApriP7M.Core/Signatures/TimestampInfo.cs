namespace ApriP7M.Core.Signatures;

/// <summary>
/// Marca temporale trovata nel file: quando è stata apposta, chi l'ha rilasciata
/// e se corrisponde al contenuto (null se non controllabile). Le date sono in UTC.
/// </summary>
public sealed record TimestampInfo(DateTime? Time, string? Authority, bool? MatchesContent);
