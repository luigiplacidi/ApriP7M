namespace ApriP7M.Core.Settings;

/// <summary>
/// Preferenze locali dell'app. Persistite in locale e mai inviate online.
/// </summary>
public sealed class AppSettings
{
    // Aggiornamenti (gestiti dal Microsoft Store)
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public bool ShowUpdateNotifications { get; set; } = true;
    public string? DismissedUpdateVersion { get; set; }

    // Diagnostica anonima — OPT-IN, disattivata di default
    public bool DiagnosticsEnabled { get; set; } = false;

    // Tema: "system" | "light" | "dark"
    public string Theme { get; set; } = "system";

    // Sostegno al progetto: quante volte l'utente ha aperto un documento con
    // successo (per proporre il caffè al momento giusto, non a ogni apertura)
    // e se ha scelto di non vedere più l'invito.
    public int SuccessfulOpenCount { get; set; }
    public bool SupportPromptOptOut { get; set; }

    // Quante conversioni in blocco "grandi" (10+ documenti) sono state fatte:
    // serve solo a mostrare l'invito dopo un lavoro che ha davvero fatto
    // risparmiare tempo, non dopo pochi file.
    public int LargeConversionCount { get; set; }

    // Quando è stato mostrato l'ultimo invito al sostegno (di qualsiasi tipo):
    // evita di proporlo di nuovo troppo presto.
    public DateTime? LastSupportInviteUtc { get; set; }

    // Quanti documenti erano stati aperti all'ultimo invito: il successivo
    // arriva solo dopo altri 10 (0 nelle impostazioni delle versioni precedenti).
    public int SupportOpensAtLastInvite { get; set; }

    // true dopo aver già chiesto una volta la recensione nativa del Microsoft
    // Store: non si richiede una seconda volta.
    public bool ReviewRequested { get; set; }

    // Stile grafico del PDF di cortesia, uguale per tutti.
    // "classico" è il PDF di sempre, quello predefinito.
    public string InvoiceThemeId { get; set; } = "classico";

    // Ultimo schema di nome usato nella conversione in blocco: lo ritrovi uguale
    // la volta dopo, senza doverlo ricomporre.
    public string? BatchNamingPattern { get; set; }

    // Cartella dove la conversione in blocco mette i PDF: quella scelta
    // l'ultima volta, oppure (se vuota) la cartella "Apri P7M - PDF" in Documenti.
    public string? BatchDestinationFolder { get; set; }

    // Dove la conversione in blocco mette i risultati (valori di
    // Batch.OutputLocation): 0 = nella cartella qui sopra (predefinito, come
    // sempre), 1 = accanto ai file originali.
    public int BatchOutputLocation { get; set; }

    // true se la conversione in blocco salva anche il documento originale
    // contenuto nei file firmati (per le fatture l'XML). Spento di solito.
    public bool BatchAlsoSaveOriginal { get; set; }

    // true dopo il controllo (una volta sola) che associa anche .tsd e .m7m a
    // chi aveva già associato i .p7m ad Apri P7M (versione con installer).
    public bool SignedFileAssociationsCompleted { get; set; }

    // Rapporto della conversione: testo in alto (per esempio il nome dello studio)
    // e nome del file del logo copiato nella cartella dati dell'app. Facoltativi.
    public string? ReportHeaderText { get; set; }
    public string? ReportLogoFileName { get; set; }
}
