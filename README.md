<p align="center">
  <img src="assets/github-banner.png" alt="Apri P7M" width="100%">
</p>

<h1 align="center">Apri P7M</h1>

<p align="center">
  <strong>Apri, leggi e converti. Tutto resta sul tuo PC.</strong>
</p>

<p align="center">
  App gratuita per Windows che apre i file <code>.p7m</code>, le fatture elettroniche XML e i file con marca temporale e li trasforma in PDF leggibili, <strong>senza caricare niente su internet</strong>.
  <br>
  <strong>Fatto orgogliosamente in Italia 🇮🇹</strong>
</p>

<p align="center">
  <a href="https://apps.microsoft.com/detail/9pn10b89z7lr?hl=it-IT&gl=IT"><img src="https://img.shields.io/badge/Microsoft%20Store-disponibile-blue?logo=microsoft" alt="Disponibile sul Microsoft Store"></a>
  <a href="https://aprip7m.it"><img src="https://img.shields.io/badge/sito-aprip7m.it-2563eb" alt="Sito Apri P7M"></a>
  <a href="https://github.com/luigiplacidi/ApriP7M/releases/latest"><img src="https://img.shields.io/github/v/release/luigiplacidi/ApriP7M?label=release&color=0f9d58" alt="Ultima release"></a>
  <img src="https://img.shields.io/github/downloads/luigiplacidi/ApriP7M/total?label=download&color=555" alt="Download totali">
</p>

<p align="center">
  <a href="https://github.com/luigiplacidi/ApriP7M/actions/workflows/build.yml"><img src="https://img.shields.io/github/actions/workflow/status/luigiplacidi/ApriP7M/build.yml?branch=main&label=build" alt="Stato build"></a>
  <img src="https://img.shields.io/badge/licenza-source%20available-green" alt="Source available">
  <img src="https://img.shields.io/badge/.NET-10%20LTS-512BD4?logo=dotnet" alt=".NET 10">
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6?logo=windows" alt="Windows 10 e 11">
</p>

---

## I tuoi documenti restano sul tuo PC

Apri P7M nasce da un problema reale: aprire i file `.p7m` ricevuti via PEC, dal
Comune o dall'avvocato senza installare programmi complicati, senza legarsi a un
fornitore di firma digitale e senza caricare documenti personali su siti online.

Apri il file, e il documento è lì: lo leggi, lo stampi o lo salvi in PDF. Senza
registrazione e senza abbonamenti. I documenti si aprono anche senza internet.

> **I tuoi file restano sul tuo computer. Apri P7M non carica nulla online.**

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/app-fattura-dark.png">
    <img src="assets/app-fattura.png" alt="Apri P7M mostra una fattura elettronica firmata come PDF leggibile; sopra, la spunta verde con il nome di chi ha firmato e i pulsanti Stampa e Salva" width="760">
  </picture>
</p>

## Download

La versione consigliata è quella del **Microsoft Store**: si installa più
facilmente, gli aggiornamenti li gestisce Windows e il pacchetto è firmato dallo Store.

- **Microsoft Store:** <https://apps.microsoft.com/detail/9pn10b89z7lr?hl=it-IT&gl=IT>
- **Sito ufficiale:** <https://aprip7m.it>
- **Installer standalone (.exe):**
  <https://github.com/luigiplacidi/ApriP7M/releases/latest/download/Apri.P7M.Setup.x64.exe>
- **Tutte le release:** <https://github.com/luigiplacidi/ApriP7M/releases>

L'installer standalone è una procedura guidata di Windows: fa scegliere la
cartella di installazione, crea il collegamento sul desktop, può associare i file
`.p7m` (insieme a `.tsd` e `.m7m`) e `.xml`, e avvia l'app al termine. Aggiunge
anche la voce del tasto destro su file, `.zip` e cartelle (su Windows 11 sotto "Mostra altre opzioni"). Gli archivi `.zip`
restano apribili dall'app, ma non vengono associati, per non prendere il posto del
gestore ZIP di Windows.

## Cosa fa

Per chi ha un file da aprire:

- 📂 Apre i file `.p7m`, `.pdf.p7m`, `.xml.p7m`, `.xml` e `.zip`, i file con marca temporale `.tsd` e `.m7m` e i `.p7m` in base64
- 🧾 Trasforma le fatture elettroniche XML in un **PDF leggibile di cortesia**, con dieci stili a scelta
- ✍️ Dice **chi ha firmato** e se il documento è rimasto com'era dopo la firma; "Dettagli della firma" mostra date, certificato e marca temporale
- 🖨️ Stampa il documento o lo salva sul PC, insieme al file originale estratto
- 🗜️ Apre gli archivi `.zip` con più documenti, da scorrere con "Precedente" e "Successivo"
- 📎 Salva gli **allegati contenuti nelle fatture**, uno alla volta o tutti insieme
- 📐 Salva così come sono anche Word, Excel, immagini, disegni CAD (`.dwg`, `.dxf`…) e archivi `.7z` o `.rar` contenuti nei file firmati

Per chi converte tante fatture (studi, commercialisti, uffici):

- 📁 **Converti tanti documenti:** scegli una cartella, o lo ZIP scaricato dall'Agenzia delle Entrate, e li trasformi tutti in PDF in una volta, senza limiti sul numero
- 🏷️ Nomi dei PDF chiari, per esempio `2026-01-15_Acme-Srl_2026-001.pdf`; le note di credito iniziano con `NC_`
- 📊 **Elenco fatture per Excel** in `.xlsx` (o CSV) con date, importi, fornitore e cliente
- 📝 **Rapporto** di cosa è stato fatto, in PDF da stampare o in CSV, con un testo in alto e il tuo logo
- 🖱️ Tasto destro **"Converti in PDF con Apri P7M"** sui file `.p7m`, `.xml`, `.tsd` e `.m7m`, sugli `.zip` e sulle cartelle; nella versione Store è subito nel menu di Windows 11, con l'icona, anche con tanti file insieme
- ✅ Se qualche file non si converte, gli altri sono pronti lo stesso: l'esito elenca i file non convertiti con il motivo e cosa fare

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/app-esito-dark.png">
    <img src="assets/app-esito.png" alt="Esito di Converti tanti documenti: tutti i PDF pronti accanto agli originali, con i pulsanti per aprire la cartella, salvare l'elenco per Excel e il rapporto" width="760">
  </picture>
</p>

> ℹ️ **Sulle fatture:** il PDF generato è una **copia leggibile di cortesia**, senza
> valore fiscale. Il documento valido ai fini fiscali resta **il file originale**
> (l'XML o il `.p7m` firmato).

## Cosa NON fa (per scelta)

Apri P7M **non** firma documenti e **non** fa una verifica della firma con valore
legale: legge dal file chi ha firmato e riporta quello che dichiara il certificato
("Firma qualificata (secondo il certificato)"), ma non controlla elenchi ufficiali,
catene di certificati né revoche. Per il valore legale usa il programma del tuo
certificatore, cioè di chi ti ha dato la firma digitale.

Apri P7M inoltre **non** invia PEC, **non** gestisce la conservazione sostitutiva,
**non** richiede login, **non** manda informazioni su come la usi, **non** resta
accesa quando la chiudi e **non** parte da sola con Windows.

## Privacy

La privacy è il cuore del progetto:

- ❌ Nessun file caricato online
- ❌ Nessuna informazione su come usi l'app
- ❌ Nessun account
- ✅ I documenti si aprono anche senza internet
- ✅ Copie temporanee cancellate quando chiudi il documento
- ✅ Segnalazioni di errore mai inviate da sole: dopo una chiusura improvvisa l'app ti mostra la nota tecnica per intero (senza documenti, nomi di file o cartelle) e parte solo se premi tu

**Quando l'app si collega a internet.** Da sola, solo per gli aggiornamenti: quando
la apri chiede al Microsoft Store se c'è una versione nuova e, se c'è, scarica
l'elenco delle novità da aprip7m.it. Non invia documenti né nomi di file. L'opzione
è accesa all'inizio e si spegne in Impostazioni, alla voce "Controlla gli
aggiornamenti all'avvio". I link (offri un caffè, recensione, link nei PDF) si
aprono nel browser solo se ci clicchi tu.

Tutti i dettagli sono nella pagina Privacy dell'app e su
<https://aprip7m.it/privacy-app/>.

## Stack tecnico

| Componente | Tecnologia |
|---|---|
| Runtime | .NET 10 (LTS) |
| UI | WinUI 3 + Windows App SDK 2.2 (Fluent Design, tema chiaro/scuro) |
| CMS / PKCS#7 / CAdES / marca temporale | BouncyCastle (estrazione del contenuto e lettura dei dati della firma, **non** verifica con valore legale) |
| Fattura XML → PDF | Lettura dell'XML + QuestPDF |
| Anteprima | WebView2 (solo visualizzatore locale) |
| Distribuzione | Microsoft Store (MSIX) + installer standalone |

## Struttura del repository

```
src/
  ApriP7M.App/        WinUI 3: interfaccia, ViewModel, View
  ApriP7M.Core/       Logica pura, senza UI (estrazione P7M, firme, fatture, conversioni)
  ApriP7M.Installer/  Installer standalone (.exe)
  ApriP7M.Store/      Integrazione Microsoft Store (aggiornamenti, recensioni)
tests/
  ApriP7M.Core.Tests/
```

## Build

> ⚠️ La build dell'app richiede **Windows 11** con .NET 10 SDK e il workload
> Windows App SDK. La libreria `ApriP7M.Core` è cross-platform e testabile ovunque.

```powershell
dotnet restore
dotnet build -c Release
dotnet test tests/ApriP7M.Core.Tests
```

I test includono le **verifiche delle promesse di prodotto**
([`ProductPromisesTests`](tests/ApriP7M.Core.Tests/ProductPromisesTests.cs)):
nessuna API di rete nella logica, estrazione P7M fedele byte per byte, PDF di
cortesia con l'avviso sul valore fiscale, pulizia dei file temporanei,
diagnostica disattivata di serie. Chiunque può eseguirli e controllare.

## Aggiornamenti

Se installi dal **Microsoft Store**, gli aggiornamenti arrivano automaticamente
dal canale normale di Windows. Se usi l'installer standalone, scarica le nuove
versioni solo dal sito ufficiale o dalle release GitHub del progetto.

Le novità di ogni versione sono nel [CHANGELOG](CHANGELOG.md).

## Contribuire

Le contribuzioni sono benvenute: vedi [CONTRIBUTING.md](CONTRIBUTING.md).
Per segnalazioni di sicurezza, [SECURITY.md](SECURITY.md).

## Licenza

Il codice è **source available**: puoi leggerlo, studiarlo, compilarlo per test
personali, proporre modifiche e segnalare problemi. Non è una licenza open source
OSI e non autorizza la redistribuzione commerciale o la pubblicazione di versioni
modificate senza permesso scritto. La vendita dell'app, degli installer, dei
pacchetti o di versioni derivate è vietata senza autorizzazione scritta. Vedi
[LICENSE](LICENSE).

---

<p align="center"><em>Creato per mia moglie. Fatto orgogliosamente in Italia 🇮🇹. Condiviso con chiunque abbia litigato almeno una volta con un file .p7m.</em></p>
