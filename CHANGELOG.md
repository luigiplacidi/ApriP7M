# Changelog

Le novità di ogni versione di Apri P7M. Le release complete, con installer e
pacchetti, sono nella [pagina release](https://github.com/luigiplacidi/ApriP7M/releases).

## 2.0.1 — 23 dicembre 2026

- Sostenere Apri P7M è più facile da trovare, sempre con discrezione: nella
  Home c'è una riga con il link "Sostieni Apri P7M", e il piccolo invito a
  offrire un caffè compare dopo una stampa o un salvataggio (mai all'apertura
  di un documento). "Non mostrare più" li spegne per sempre
- Corretto: l'invito poteva non comparire mai, perché arrivava solo se si
  salvava esattamente al 3°, 13° o 23° documento aperto
- Testi e note per chi legge il codice più chiari; nessun cambiamento ai
  documenti, alle conversioni o alla privacy

## 2.0.0 — 22 dicembre 2026

Tutto gratis, senza limiti, e sempre sul tuo PC.

- **Chi ha firmato:** nell'anteprima una frase semplice dice chi ha firmato e
  se il documento è rimasto com'era dopo la firma. "Dettagli della firma"
  mostra date, certificato e marca temporale, letti dal file e senza
  connessione. Non è una verifica con valore legale
- **File .tsd e .m7m** (con marca temporale) e **.p7m in base64** si aprono
  come gli altri, e si vede la data della marca
- **Converti tanti documenti:** una cartella o lo ZIP delle fatture
  dell'Agenzia delle Entrate diventano PDF in una volta, senza limiti sul
  numero, accanto agli originali o in una cartella a scelta. Se qualche file
  non si converte, gli altri sono pronti lo stesso e l'esito dice cosa fare
- Nomi dei PDF chiari, anche con firmatario e data; note di credito con `NC_`
- **Elenco fatture per Excel** in `.xlsx` (o CSV) con date, importi,
  fornitore e cliente; **"Salva il rapporto"** in PDF o CSV, con un testo in
  alto e il logo dello studio
- Si salvano così come sono anche Word, Excel, immagini, disegni CAD e
  archivi .7z o .rar contenuti nei file firmati
- **Tasto destro "Converti in PDF con Apri P7M"** su file, .zip e cartelle.
  Nella versione Microsoft Store è subito nel menu di Windows 11, con
  l'icona, anche con centinaia di file insieme; con l'installer è sotto
  "Mostra altre opzioni"
- ZIP con più documenti: si passa dall'uno all'altro con "Precedente" e
  "Successivo"
- Colori più chiari: verde quando è andato bene, grigio per le informazioni,
  ocra solo quando c'è da guardare, rosso per i problemi seri
- Internet: l'app si collega da sola solo per controllare gli aggiornamenti,
  e si può spegnere in Impostazioni. I documenti non vengono mai inviati
- Dopo una chiusura improvvisa l'app mostra la nota tecnica per intero e la
  manda solo se lo decidi tu

## 1.0.12 — 15 settembre 2026

- Nuovo pulsante **"Salva allegati"** nell'anteprima: quando una fattura (o un
  altro documento) contiene allegati, ora puoi salvarli sul PC. Con un allegato
  apre "Salva con nome"; con più allegati li salva tutti nella cartella scelta
- L'estensione del file salvato è sempre corretta (dedotta dal formato quando il
  nome non ce l'ha), così l'allegato si apre subito col programma giusto
- Corretto il messaggio nel PDF di cortesia, che ora indica il pulsante da usare

## 1.0.11 — 9 settembre 2026

- I pulsanti per sostenere il progetto ora sono coerenti: "PayPal" e "Satispay"
  affiancati, con la frase "Offri un caffè" nel messaggio, sia nell'invito dopo
  l'apertura sia nella scheda "Sostieni il progetto"
- Le pagine privacy citano correttamente sia PayPal sia Satispay tra i servizi
  che gestiscono le donazioni volontarie

## 1.0.10 — 9 settembre 2026

- Ora è possibile sostenere il progetto anche con **Satispay**, oltre a PayPal,
  sia dalla scheda "Sostieni il progetto" sia dalla pagina donazioni del sito
- Dopo aver aperto qualche documento, l'app mostra un invito discreto e
  richiudibile a offrire un caffè: non è invadente, appare di rado e si può
  disattivare per sempre con un clic ("Non mostrare più")

## 1.0.9 — 6 agosto 2026

- Nell'anteprima dei PDF con più pagine, due pulsanti per andare avanti e
  indietro tra le pagine (suggerito da una recensione sullo Store)

## 1.0.8 — 6 agosto 2026

- Maggiore stabilità: un gestore globale degli errori evita le chiusure
  impreviste e registra un log locale minimizzato (nessun contenuto dei
  documenti) per diagnosticare i problemi che lo Store segnala come "unknown"
- Messaggio chiaro quando un file è troppo grande da aprire, invece di
  rischiare un esaurimento di memoria
- All'avvio, se è disponibile un aggiornamento, l'app lo comunica con le
  novità e un pulsante per aggiornare dal Microsoft Store

## 1.0.7 — 3 agosto 2026

- L'anteprima PDF ora appare anche nella versione Microsoft Store: in alcuni
  casi restava vuota pur avendo estratto il documento correttamente
- I file firmati più volte (un `.p7m` dentro un altro `.p7m`) vengono aperti
  fino al documento contenuto, invece di fermarsi al primo strato
- Un file firmato viene riconosciuto anche dal contenuto, non solo dal nome:
  così apre correttamente anche i `.p7m` rinominati
- Quando l'anteprima non è disponibile l'app lo dice chiaramente e il
  documento resta sempre salvabile sul PC

## 1.0.6 — 4 luglio 2026

- Il pacchetto Microsoft Store ora include il runtime .NET: sui PC senza
  .NET 10 l'app non chiede più di installare il Desktop Runtime al primo avvio

## 1.0.5 — 3 luglio 2026

- La pagina PayPal per le donazioni si apre in italiano
- La Cronologia si spiega da sola: vive finché l'app è aperta, si svuota alla
  chiusura, niente resta salvato su disco
- Testi senza gergo tecnico in tutta l'app: via "upload", "cloud", "log",
  "default" — ora dicono cosa succede in parole semplici

## 1.0.4 — 2 luglio 2026

- La reinstallazione sopra una versione esistente ora aggiorna senza bloccarsi,
  anche se nella cartella restano residui di una versione precedente
- Scegliendo una cartella non vuota, il setup propone la sottocartella
  dedicata `Apri P7M` invece di rifiutarla
- Niente più avviso di Windows ("È possibile che il programma non sia stato
  disinstallato correttamente") alla disinstallazione
- "Controlla aggiornamenti" mostra sempre l'esito: aggiornamento disponibile,
  già aggiornato, oppure spiega che con l'installer standalone le nuove
  versioni si scaricano dal sito
- Bandiera italiana visibile nella pagina Informazioni (Windows non mostra le
  emoji delle bandiere)
- Testi privacy allineati: "nessuna telemetria automatica"

## 1.0.3 — 2 luglio 2026

- Pubblicazione sul [Microsoft Store](https://apps.microsoft.com/store/detail/9PN10B89Z7LR)
- Il pulsante "Lascia una recensione" apre la scheda dello Store
  (prima falliva in silenzio)
- Il controllo aggiornamenti non va più in errore con l'installer standalone
- Nuovi test automatici delle promesse di prodotto: nessuna API di rete nel
  Core, estrazione P7M fedele byte per byte, PDF di cortesia, pulizia dei
  file temporanei, diagnostica disattivata di default

## 1.0.2 — 1 luglio 2026

- Firma "Fatto orgogliosamente in Italia"
- Correzioni ai link dell'installer pubblico

## 1.0.1 — 1 luglio 2026

- Corretta la disinstallazione della versione standalone

## 1.0.0 — 1 luglio 2026

- Prima release pubblica: apre `.p7m`, `.pdf.p7m`, `.xml`, `.xml.p7m` e `.zip`,
  estrae il documento originale e genera il PDF di cortesia delle fatture.
  Tutto in locale, senza upload.
