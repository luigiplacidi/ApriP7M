# Privacy — Apri P7M

**I tuoi documenti restano sul tuo PC. Apri P7M non carica nulla online.**

Questo documento descrive come Apri P7M tratta i tuoi dati. In breve: non li tratta
fuori dal tuo computer.

## Principi

- **Nessun upload.** Nessun file (P7M, PDF, XML, ZIP, allegati) viene mai inviato
  online. Tutta l'elaborazione avviene in locale.
- **Funziona anche senza internet.** Aprire, leggere, salvare e convertire i
  documenti non richiede connessione.
- **Nessuna registrazione.** Nessun account, nessun login.
- **Nessuna telemetria automatica.** Nessun tracciamento dell'uso.
- **Nessun servizio in background.** L'app non si avvia con Windows e non installa
  servizi.
- **Nessun privilegio amministrativo** richiesto.

## Quando l'app si collega a internet

I documenti non vengono mai inviati. L'app si collega solo per:

| Cosa | Quando | Cosa viene inviato |
|---|---|---|
| Controllo aggiornamenti (Microsoft Store) | All'avvio, se attivo nelle Impostazioni, o su richiesta | Nessun dato personale: è Windows a chiedere allo Store |
| Elenco delle novità (`aprip7m.it/app/novita.json`) | Solo se esiste un aggiornamento | Una normale richiesta di lettura del file: è l'unica richiesta che l'app fa da sola |
| Link contenuti in un documento | Solo se ci clicchi e confermi | Si apre il link nel tuo browser |
| Link "Offri un caffè" (PayPal, Satispay) | Solo se ci clicchi | Si apre il sito nel tuo browser |
| Richiesta di recensione (solo versione Store) | Una volta sola | La mostra Windows, non l'app |
| Visualizzatore PDF (Microsoft Edge WebView2) | Per i propri aggiornamenti, come Edge | Gestito da Windows |

## Cosa resta salvato sul tuo PC

Nella cartella `%LOCALAPPDATA%\Apri P7M`:

- `settings.json`: le tue scelte (colori dell'app, stile del PDF, cartella e nomi
  per "Converti tanti documenti", controllo aggiornamenti, Dettagli per
  l'assistenza), il testo in alto del rapporto, e dei piccoli contatori che
  servono a non disturbarti: quante volte hai aperto un documento, quante
  conversioni grandi hai fatto, la data dell'ultimo invito a sostenere il
  progetto (e quanti documenti avevi aperto quel giorno), se hai scelto di non vedere più gli inviti e se l'app ha già
  chiesto la recensione. Sono solo numeri, date e scelte;
- il logo del rapporto, se ne scegli uno: l'app ne tiene una copia in questa
  cartella (`logo-rapporto.png` o `.jpg`), così non dipende da dove stava il file.
  Lo togli con "Togli il logo" in Impostazioni;
- `conversioni.json`: impronte (codici) che servono a non convertire due volte lo
  stesso documento. Sono impronte, non nomi leggibili, e non contengono dati
  delle fatture. Restano solo sul PC;
- `crash.log` e `crash-da-mandare.txt`: se l'app si chiude per un errore, una
  nota tecnica (vedi "Dopo un crash"). Resta sul PC e viene cancellata dopo la
  tua scelta.

La cronologia dei documenti aperti **non** viene salvata: si svuota quando chiudi
l'app. Il rapporto della conversione e l'Elenco fatture per Excel si salvano solo
quando lo scegli tu, nella cartella che indichi.

## Dati delle firme e delle marche temporali

Chi ha firmato, il codice fiscale, chi ha rilasciato il certificato, le date di
validità e la marca temporale (la data certa) si leggono **dal file stesso**, sul
tuo PC e **senza connessione**. L'app non consulta elenchi ufficiali né controlla
se un certificato è stato revocato: per questo non ha valore legale.

## File temporanei

Per mostrarti un documento l'app ne mette una copia temporanea in una cartella
dedicata sul tuo PC. La cancella quando chiudi il documento; se un programma la
tiene ancora aperta, la cancella al prossimo avvio.

## Log locali

L'app può scrivere log diagnostici **locali e minimizzati** per facilitare la
risoluzione dei problemi. I log:

- **non contengono mai** il contenuto dei documenti;
- **non contengono** nomi di file né nomi di cartelle;
- registrano solo informazioni tecniche (data, tipo e codice dell'errore, messaggio ripulito, punto del programma).

## Dettagli per l'assistenza (spenti di default)

In Impostazioni c'è un interruttore, **spento di default**. Se lo attivi, quando
un file non si apre puoi vedere una breve nota tecnica e copiarla. L'app non la
manda da sola.

Cosa non contiene mai: documenti, PDF, XML, P7M, ZIP o allegati; contenuto dei
file; nomi di file; nomi di cartelle; dati fiscali o personali.

Cosa può contenere: versione dell'app e di Windows, tipo di file generico (per
esempio "P7M"), dimensione del file in fascia (per esempio "1-5MB"), codice
dell'errore, fase, modulo, ora arrotondata e lingua.

## Dopo un crash

Se l'app si chiude per un errore, al riavvio ti mostra **per intero** la nota
tecnica e ti chiede se vuoi mandarla. Questo avviene **a prescindere**
dall'interruttore "Dettagli per l'assistenza". La nota contiene:

- la versione dell'app e di Windows e l'ora;
- da dove è partito l'errore e il suo tipo;
- il codice dell'errore;
- il messaggio dell'errore, ripulito da percorsi e nomi di file;
- le righe tecniche dello stack (i nomi dei punti del programma), senza i
  percorsi dei file;
- se la chiusura è stata improvvisa, anche le ultime righe del registro locale
  degli errori (`crash.log`), già ripulite da nomi e percorsi.

Non contiene documenti, il loro contenuto, nomi di file o di cartelle. **Non parte
mai da sola**: parte solo se premi "Manda per email" (si apre il tuo programma di
posta e l'email la invii tu) o se la copi tu con "Copia i dettagli". Con
qualsiasi scelta, compreso "Non mandare", la nota viene cancellata. Il registro
`crash.log` tiene una riga per errore, con gli stessi limiti.

## Aggiornamenti

Nella versione del **Microsoft Store** gli aggiornamenti arrivano dallo Store.
Nella versione con installer si scaricano da aprip7m.it o dalle release GitHub del
progetto. Il controllo aggiornamenti non invia documenti, nomi di file o dati
personali.

## Domande

Per dubbi sulla privacy, scrivi a info@aprip7m.it oppure segnalalo su GitHub.
