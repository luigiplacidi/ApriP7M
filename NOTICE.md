# Note su licenze di terze parti

Apri P7M (codice proprio) è distribuito sotto licenza [Source Available](LICENSE).
Utilizza le seguenti librerie di terze parti:

| Libreria | Licenza | Uso |
|---|---|---|
| BouncyCastle.Cryptography | MIT | Parsing CMS/PKCS#7/CAdES (estrazione contenuto P7M) |
| QuestPDF | Community License | Generazione del PDF di cortesia dalle fatture |
| CommunityToolkit.Mvvm | MIT | Pattern MVVM nella UI |
| Microsoft.WindowsAppSDK / WinUI 3 | MIT | Interfaccia nativa Windows |
| Microsoft.Web.WebView2 (SDK) | BSD-3-Clause | Anteprima locale PDF/HTML |
| .NET runtime (incluso nei pacchetti) | MIT | Esecuzione dell'app |

Il **runtime di Microsoft Edge WebView2** non è incluso nei pacchetti: è quello
già presente in Windows, con la licenza di Microsoft.

Testi completi delle licenze:
- BouncyCastle.Cryptography — Copyright (c) 2000-2024 The Legion of the Bouncy
  Castle Inc. (https://www.bouncycastle.org), licenza MIT:
  <https://www.bouncycastle.org/about/license/>
- CommunityToolkit.Mvvm — Copyright (c) .NET Foundation and Contributors, licenza MIT:
  <https://github.com/CommunityToolkit/dotnet/blob/main/License.md>
- Windows App SDK — Copyright (c) Microsoft Corporation, licenza MIT:
  <https://github.com/microsoft/WindowsAppSDK/blob/main/LICENSE>
- WebView2 SDK — Copyright (c) Microsoft Corporation, licenza BSD-3-Clause:
  <https://www.nuget.org/packages/Microsoft.Web.WebView2/License>
- .NET runtime — Copyright (c) .NET Foundation and Contributors, licenza MIT:
  <https://github.com/dotnet/runtime/blob/main/LICENSE.TXT>

## QuestPDF — nota sulla licenza

QuestPDF usa la **Community License**. È **gratuita**, anche per uso commerciale,
per: privati, no-profit, istituti accademici e aziende con **fatturato annuo
inferiore a 1.000.000 USD**. L'idoneità è su auto-certificazione in buona fede.

Apri P7M — app gratuita di un privato, source available, sostenuta solo da donazioni
facoltative — ha ricavi molto al di sotto della
soglia e **rientra pienamente** nella Community License: la libreria non ha costi.

Se in futuro il progetto superasse la soglia (1M USD/anno), ci sono **90 giorni**
per acquistare una licenza Professional/Enterprise. In alternativa, è disponibile
a costo zero un fallback senza dipendenze esterne: generare il PDF stampando in
locale un HTML della fattura, via
`CoreWebView2.PrintToPdfAsync()` (WebView2, già incluso).

Termini aggiornati: <https://www.questpdf.com/license/community.html>.
