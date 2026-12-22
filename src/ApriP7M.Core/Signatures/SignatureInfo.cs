namespace ApriP7M.Core.Signatures;

/// <summary>
/// Se la firma corrisponde ancora al documento, controllato sul PC con il
/// certificato contenuto nella busta (nessuna connessione).
/// </summary>
public enum SignatureIntegrity
{
    /// <summary>La firma corrisponde al documento: non è stato modificato dopo la firma.</summary>
    Intact,

    /// <summary>La firma non corrisponde: il documento o la firma sono stati alterati.</summary>
    Broken,

    /// <summary>Non controllabile: manca il certificato, algoritmo sconosciuto o dati illeggibili.</summary>
    NotCheckable
}

/// <summary>
/// Quello che si legge di una firma direttamente dal file .p7m. Non è una
/// verifica con valore legale: niente elenco dei certificatori, niente revoca.
/// Ogni campo può mancare (null) se il file non lo riporta o non si legge.
/// </summary>
/// <param name="EnvelopeLevel">Busta in cui si trova la firma: 1 = la più esterna (.p7m.p7m ha 1 e 2).</param>
/// <param name="SignerName">Nome del firmatario: nome e cognome dal certificato, altrimenti il CN.</param>
/// <param name="TaxCode">Codice fiscale da "TINIT-…"; altri formati come sono scritti nel certificato.</param>
/// <param name="Issuer">Chi ha rilasciato il certificato (organizzazione, altrimenti CN).</param>
/// <param name="CertificateValidFrom">Inizio validità del certificato, in UTC.</param>
/// <param name="CertificateValidTo">Fine validità del certificato, in UTC.</param>
/// <param name="SigningTime">Data della firma dichiarata nel file (attributo signingTime), in UTC.</param>
/// <param name="Integrity">Se la firma corrisponde al contenuto.</param>
/// <param name="IsQualified">true/false dall'estensione QCStatements; null se il certificato non lo dice.</param>
/// <param name="CertificateValidAtSigning">Se la data della firma cade nella validità del certificato; null senza data.</param>
/// <param name="GivenName">Nome di battesimo, solo se il certificato riporta nome e cognome separati.</param>
/// <param name="Surname">Cognome, solo se il certificato riporta nome e cognome separati.</param>
public sealed record SignatureInfo(
    int EnvelopeLevel,
    string? SignerName,
    string? TaxCode,
    string? Issuer,
    DateTime? CertificateValidFrom,
    DateTime? CertificateValidTo,
    DateTime? SigningTime,
    SignatureIntegrity Integrity,
    bool? IsQualified,
    bool? CertificateValidAtSigning,
    string? GivenName = null,
    string? Surname = null);
