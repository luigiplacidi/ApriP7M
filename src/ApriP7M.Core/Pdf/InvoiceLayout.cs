namespace ApriP7M.Core.Pdf;

/// <summary>
/// Struttura della pagina del PDF di cortesia, indipendente dai colori.
///
/// <para>
/// Serve perché chi riceve fatture è abituato a una certa disposizione degli
/// elementi: poter scegliere un impianto familiare rende la copia di cortesia
/// più facile da leggere e da archiviare. Le differenze sono di impaginazione
/// (testata, densità, margini), mai di contenuto: i dati mostrati sono sempre
/// gli stessi.
/// </para>
/// </summary>
public enum InvoiceLayout
{
    /// <summary>
    /// L'impaginazione storica dell'app: titolo, riquadri cedente/cessionario
    /// affiancati, dettaglio righe, riepilogo IVA, totale a destra.
    /// È il layout del tema <see cref="InvoiceTheme.Classico"/> e non cambia.
    /// </summary>
    Standard = 0,

    /// <summary>
    /// Testata con una banda piena a colore pieno che raccoglie titolo e
    /// numero/data del documento; il resto della pagina segue lo standard.
    /// </summary>
    Fascia = 1,

    /// <summary>
    /// Tabelle più dense con righe alternate leggermente ombreggiate e
    /// intestazioni marcate: adatto a fatture con molte righe di dettaglio.
    /// </summary>
    Tabellare = 2,

    /// <summary>
    /// Margini, spaziature e corpo del testo ridotti, riquadri anagrafici più
    /// stretti: pensato per far stare l'intero documento in una pagina.
    /// </summary>
    Compatto = 3
}
