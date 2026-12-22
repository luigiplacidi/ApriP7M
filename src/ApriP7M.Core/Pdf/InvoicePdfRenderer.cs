using ApriP7M.Core.Invoice;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ApriP7M.Core.Pdf;

/// <summary>
/// Genera una copia leggibile di cortesia (PDF) a partire dal modello di una
/// fattura elettronica.
///
/// Il PDF prodotto NON è il documento fiscalmente rilevante: lo è il file XML
/// originale. Questo avviso compare anche nel PDF stesso.
///
/// <para>
/// Il tema decide colori e <see cref="InvoiceLayout">impaginazione</see>. Il
/// layout <see cref="InvoiceLayout.Standard"/> è quello storico e le sue misure
/// sono fissate in <see cref="LayoutMetrics.Standard"/>: con quelle misure, e
/// senza le varianti facoltative (banda, righe alternate, intestazioni marcate,
/// riquadri stretti), l'albero degli elementi è identico a quello di sempre.
/// </para>
/// </summary>
public static class InvoicePdfRenderer
{
    private const string Stage = "Pdf.InvoicePdfRenderer";

    public const string CourtesyNotice =
        "Il PDF generato è una copia leggibile di cortesia. " +
        "Il documento fiscalmente rilevante resta il file XML originale.";

    static InvoicePdfRenderer()
    {
        QuestPdfSetup.Ensure();
    }

    public static byte[] Render(InvoiceModel invoice, InvoiceTheme? theme = null)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        // Nessun tema scelto = il PDF di sempre, identico a prima.
        var activeTheme = theme ?? InvoiceTheme.Default;
        var metrics = LayoutMetrics.For(activeTheme.Layout);

        try
        {
            var document = Document.Create(container =>
            {
                foreach (var doc in invoice.Documents)
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4);
                        page.Margin(metrics.PageMargin, Unit.Centimetre);
                        page.DefaultTextStyle(t => t.FontSize(metrics.BaseFontSize).FontFamily("Segoe UI", "Arial"));

                        page.Header().Element(c => ComposeHeader(c, invoice, doc, activeTheme, metrics));
                        page.Content().Element(c => ComposeContent(c, invoice, doc, activeTheme, metrics));
                        page.Footer().Element(c => ComposeFooter(c, activeTheme, metrics));
                    });
                }
            });

            return document.GeneratePdf();
        }
        catch (Exception ex)
        {
            throw new ApriP7MException(ErrorCode.PdfRenderFailed,
                "Non è stato possibile generare il PDF leggibile della fattura.", Stage, ex);
        }
    }

    /// <summary>
    /// Misure e varianti dell'impaginazione. Tenerle tutte qui evita numeri
    /// sparsi nel renderer e rende evidente cosa distingue un layout dall'altro.
    /// </summary>
    private sealed record LayoutMetrics(
        float PageMargin,          // in centimetri
        float BaseFontSize,
        float SmallFontSize,       // etichette dei riquadri anagrafici
        float TitleFontSize,
        float TableFontSize,
        float CellPadding,
        float PartyPadding,
        float BlockSpacing,
        float FooterPadding,
        float FooterFontSize,
        bool BandHeader,           // testata con banda piena a colore pieno
        bool ZebraRows,            // righe di tabella alternate
        bool StrongTableHeader,    // intestazioni di tabella marcate
        bool NarrowParties)        // riquadri cedente/cessionario piu' stretti
    {
        /// <summary>Le misure storiche: non vanno toccate, sono il PDF di sempre.</summary>
        public static readonly LayoutMetrics Standard = new(
            PageMargin: 1.5f,
            BaseFontSize: 9,
            SmallFontSize: 8,
            TitleFontSize: 14,
            TableFontSize: 8,
            CellPadding: 4,
            PartyPadding: 8,
            BlockSpacing: 10,
            FooterPadding: 6,
            FooterFontSize: 7.5f,
            BandHeader: false,
            ZebraRows: false,
            StrongTableHeader: false,
            NarrowParties: false);

        public static LayoutMetrics For(InvoiceLayout layout) => layout switch
        {
            // Solo la testata cambia: la banda piena sostituisce titolo e filetto.
            InvoiceLayout.Fascia => Standard with { BandHeader = true },

            // Righe piu' fitte, alternate e con intestazioni piene.
            InvoiceLayout.Tabellare => Standard with
            {
                TitleFontSize = 13,
                TableFontSize = 7.5f,
                CellPadding = 3,
                BlockSpacing = 8,
                ZebraRows = true,
                StrongTableHeader = true
            },

            // Tutto ridotto per stare in una pagina.
            InvoiceLayout.Compatto => Standard with
            {
                PageMargin = 1.0f,
                BaseFontSize = 8,
                SmallFontSize = 7,
                TitleFontSize = 12,
                TableFontSize = 7,
                CellPadding = 2.5f,
                PartyPadding = 5,
                BlockSpacing = 6,
                FooterPadding = 4,
                FooterFontSize = 7,
                NarrowParties = true
            },

            _ => Standard
        };
    }

    private static void ComposeHeader(IContainer container, InvoiceModel invoice, InvoiceDocument doc, InvoiceTheme theme, LayoutMetrics metrics)
    {
        if (metrics.BandHeader)
        {
            ComposeBandHeader(container, doc, theme, metrics);
            return;
        }

        container.Column(col =>
        {
            col.Item().Text(Title(doc))
                .FontSize(metrics.TitleFontSize).Bold().FontColor(theme.Accent);

            col.Item().PaddingBottom(4).Text(t =>
            {
                t.Span("Documento ").FontColor(theme.Muted);
                t.Span($"{doc.DocumentType} n. {doc.Number}").SemiBold();
                t.Span($"  del {InvoiceDateFormat.ToItalian(doc.Date)}").FontColor(theme.Muted);
            });

            col.Item().LineHorizontal(1).LineColor(theme.Border);
        });
    }

    /// <summary>
    /// Testata a banda piena: titolo e riferimenti del documento su fondo
    /// accento, in chiaro. Sostituisce il filetto orizzontale.
    /// </summary>
    private static void ComposeBandHeader(IContainer container, InvoiceDocument doc, InvoiceTheme theme, LayoutMetrics metrics)
    {
        container.Background(theme.Accent).Padding(10).Column(col =>
        {
            col.Item().Text(Title(doc))
                .FontSize(metrics.TitleFontSize).Bold().FontColor(Colors.White);

            col.Item().PaddingTop(2).Text(t =>
            {
                t.Span($"{doc.DocumentType} n. {doc.Number}")
                    .SemiBold().FontColor(Colors.White);
                t.Span($"  del {InvoiceDateFormat.ToItalian(doc.Date)}").FontColor(Colors.Grey.Lighten3);
            });
        });
    }

    /// <summary>
    /// Titolo del PDF. Per la fattura ordinaria resta quello di sempre; per gli
    /// altri tipi dice cos'è davvero: una nota di credito intitolata "Fattura"
    /// faceva pensare a un importo da pagare invece che da ricevere.
    /// </summary>
    private static string Title(InvoiceDocument doc)
        => FatturaPaCodes.IsOrdinaryInvoice(doc.DocumentType)
            ? "Fattura elettronica — copia di cortesia"
            : $"{FatturaPaCodes.DocumentType(doc.DocumentType)} — copia di cortesia";

    private static void ComposeContent(IContainer container, InvoiceModel invoice, InvoiceDocument doc, InvoiceTheme theme, LayoutMetrics metrics)
    {
        container.PaddingVertical(8).Column(col =>
        {
            col.Spacing(metrics.BlockSpacing);

            // Cedente / Cessionario
            col.Item().Row(row =>
            {
                if (metrics.NarrowParties)
                {
                    // Riquadri piu' stretti: lo spazio avanzato resta bianco a
                    // destra, così le anagrafiche occupano meno altezza.
                    row.RelativeItem(5).Element(c => PartyBox(c, "Cedente / Prestatore", invoice.Supplier, theme, metrics));
                    row.ConstantItem(8);
                    row.RelativeItem(5).Element(c => PartyBox(c, "Cessionario / Committente", invoice.Customer, theme, metrics));
                    row.RelativeItem(2);
                }
                else
                {
                    row.RelativeItem().Element(c => PartyBox(c, "Cedente / Prestatore", invoice.Supplier, theme, metrics));
                    row.ConstantItem(12);
                    row.RelativeItem().Element(c => PartyBox(c, "Cessionario / Committente", invoice.Customer, theme, metrics));
                }
            });

            // Righe
            if (doc.Lines.Count > 0)
            {
                col.Item().Text("Dettaglio").SemiBold();
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(28);   // n.
                        c.RelativeColumn(5);    // descrizione
                        c.RelativeColumn();     // q.tà
                        c.RelativeColumn();     // prezzo
                        c.RelativeColumn();     // IVA
                        c.RelativeColumn();     // totale
                    });

                    table.Header(h =>
                    {
                        HeaderCell(h, "#", theme, metrics);
                        HeaderCell(h, "Descrizione", theme, metrics);
                        HeaderCell(h, "Q.tà", theme, metrics);
                        HeaderCell(h, "Prezzo", theme, metrics);
                        HeaderCell(h, "IVA %", theme, metrics);
                        HeaderCell(h, "Totale", theme, metrics);
                    });

                    var index = 0;
                    foreach (var line in doc.Lines)
                    {
                        var shaded = IsShaded(metrics, index);
                        BodyCell(table, line.LineNumber, theme, metrics, shaded);
                        BodyCell(table, line.Description, theme, metrics, shaded);
                        BodyCell(table, line.Quantity, theme, metrics, shaded);
                        BodyCell(table, line.UnitPrice, theme, metrics, shaded);
                        BodyCell(table, line.VatRate, theme, metrics, shaded);
                        BodyCell(table, line.TotalPrice, theme, metrics, shaded);
                        index++;
                    }
                });
            }

            // Riepilogo IVA + totale
            if (doc.VatSummaries.Count > 0)
            {
                col.Item().PaddingTop(6).Text("Riepilogo IVA").SemiBold();
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn();
                        c.RelativeColumn();
                        c.RelativeColumn();
                    });
                    table.Header(h =>
                    {
                        HeaderCell(h, "Aliquota %", theme, metrics);
                        HeaderCell(h, "Imponibile", theme, metrics);
                        HeaderCell(h, "Imposta", theme, metrics);
                    });
                    var index = 0;
                    foreach (var v in doc.VatSummaries)
                    {
                        var shaded = IsShaded(metrics, index);
                        // La natura (N2, N6...) spiega perché l'IVA è zero:
                        // compare solo se c'è, altrimenti la cella è quella di sempre.
                        var rate = string.IsNullOrWhiteSpace(v.Nature)
                            ? v.VatRate
                            : $"{v.VatRate} ({FatturaPaCodes.Nature(v.Nature)})";
                        BodyCell(table, rate, theme, metrics, shaded);
                        BodyCell(table, v.TaxableAmount, theme, metrics, shaded);
                        BodyCell(table, v.Tax, theme, metrics, shaded);
                        index++;
                    }
                });
            }

            if (!string.IsNullOrWhiteSpace(doc.TotalAmount))
            {
                col.Item().AlignRight().Text(t =>
                {
                    t.Span("Totale documento: ").SemiBold();
                    t.Span($"{doc.TotalAmount} {doc.Currency}").Bold().FontSize(metrics.BaseFontSize + 2);
                });
            }

            // Dati per chi paga o registra: ogni blocco solo se la fattura lo
            // contiene. Senza questi dati il PDF resta identico a quello di sempre.
            ComposeAdditionalData(col, doc, theme, metrics);
            ComposePayments(col, doc, theme, metrics);

            if (invoice.Attachments.Count > 0)
            {
                col.Item().PaddingTop(6).Text(
                    $"Allegati presenti nella fattura: {invoice.Attachments.Count}. " +
                    "Per salvarli sul PC usa il pulsante \"Salva allegati\" in Apri P7M.")
                    .FontColor(theme.Muted).Italic();
            }
        });
    }

    /// <summary>Ritenute, cassa previdenziale, bollo, split payment e causale.</summary>
    private static void ComposeAdditionalData(ColumnDescriptor col, InvoiceDocument doc, InvoiceTheme theme, LayoutMetrics metrics)
    {
        var rows = new List<(string Label, string Value)>();

        foreach (var w in doc.Withholdings)
        {
            var label = FatturaPaCodes.WithholdingType(w.Type);
            var detail = string.IsNullOrWhiteSpace(w.Rate) ? "" : $" (aliquota {w.Rate}%)";
            rows.Add((string.IsNullOrWhiteSpace(label) ? "Ritenuta" : label, $"{w.Amount} {doc.Currency}{detail}".Trim()));
        }

        foreach (var p in doc.PensionFunds)
        {
            var detail = string.IsNullOrWhiteSpace(p.Rate) ? "" : $" (aliquota {p.Rate}%)";
            var fund = string.IsNullOrWhiteSpace(p.Type) ? "" : $" {p.Type}";
            rows.Add(($"Contributo cassa previdenziale{fund}", $"{p.Amount} {doc.Currency}{detail}".Trim()));
        }

        if (!string.IsNullOrWhiteSpace(doc.StampDutyAmount))
        {
            rows.Add(("Imposta di bollo", doc.StampDutyAmount == "sì"
                ? "assolta in modo virtuale"
                : $"{doc.StampDutyAmount} {doc.Currency}".Trim()));
        }

        if (doc.VatSummaries.Any(v => v.Chargeability.Equals("S", StringComparison.OrdinalIgnoreCase)))
        {
            rows.Add(("IVA", "scissione dei pagamenti (split payment): l'IVA la versa il cliente, non il fornitore"));
        }

        if (doc.Reasons.Count > 0)
        {
            rows.Add(("Causale", string.Join(" ", doc.Reasons)));
        }

        if (rows.Count == 0)
        {
            return;
        }

        col.Item().PaddingTop(6).Text("Altri dati del documento").SemiBold();
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2);
                c.RelativeColumn(5);
            });

            var index = 0;
            foreach (var (label, value) in rows)
            {
                var shaded = IsShaded(metrics, index);
                BodyCell(table, label, theme, metrics, shaded);
                BodyCell(table, value, theme, metrics, shaded);
                index++;
            }
        });
    }

    /// <summary>Modalità, scadenza, importo e coordinate per il pagamento.</summary>
    private static void ComposePayments(ColumnDescriptor col, InvoiceDocument doc, InvoiceTheme theme, LayoutMetrics metrics)
    {
        var details = doc.Payments.SelectMany(p => p.Details.Select(d => (Terms: p, Detail: d))).ToList();
        if (details.Count == 0)
        {
            return;
        }

        var conditions = doc.Payments
            .Select(p => FatturaPaCodes.PaymentConditionsLabel(p.Conditions))
            .FirstOrDefault(c => c.Length > 0);

        col.Item().PaddingTop(6).Text(t =>
        {
            t.Span("Pagamento").SemiBold();
            if (!string.IsNullOrWhiteSpace(conditions))
            {
                t.Span($"  ({conditions})").FontColor(theme.Muted);
            }
        });

        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2);   // modalità
                c.RelativeColumn(2);   // scadenza
                c.RelativeColumn(2);   // importo
                c.RelativeColumn(5);   // coordinate
            });

            table.Header(h =>
            {
                HeaderCell(h, "Modalità", theme, metrics);
                HeaderCell(h, "Scadenza", theme, metrics);
                HeaderCell(h, "Importo", theme, metrics);
                HeaderCell(h, "Coordinate", theme, metrics);
            });

            var index = 0;
            foreach (var (_, d) in details)
            {
                var shaded = IsShaded(metrics, index);
                var coordinates = string.Join("\n", new[]
                {
                    string.IsNullOrWhiteSpace(d.Iban) ? "" : $"IBAN {d.Iban}",
                    d.Bank,
                    string.IsNullOrWhiteSpace(d.Beneficiary) ? "" : $"Beneficiario: {d.Beneficiary}"
                }.Where(s => !string.IsNullOrWhiteSpace(s)));

                BodyCell(table, FatturaPaCodes.PaymentMethod(d.Method), theme, metrics, shaded);
                BodyCell(table, InvoiceDateFormat.ToItalian(d.DueDate), theme, metrics, shaded);
                BodyCell(table, string.IsNullOrWhiteSpace(d.Amount) ? "" : $"{d.Amount} {doc.Currency}".Trim(), theme, metrics, shaded);
                BodyCell(table, coordinates, theme, metrics, shaded);
                index++;
            }
        });
    }

    private static void PartyBox(IContainer container, string title, Party party, InvoiceTheme theme, LayoutMetrics metrics)
    {
        container.Border(1).BorderColor(theme.Border).Padding(metrics.PartyPadding).Column(col =>
        {
            col.Item().Text(title).FontSize(metrics.SmallFontSize).FontColor(theme.Muted).SemiBold();
            col.Item().Text(party.Name).SemiBold();
            if (!string.IsNullOrWhiteSpace(party.VatNumber))
            {
                col.Item().Text($"P.IVA {party.VatNumber}");
            }
            if (!string.IsNullOrWhiteSpace(party.FiscalCode))
            {
                col.Item().Text($"C.F. {party.FiscalCode}");
            }
            if (!string.IsNullOrWhiteSpace(party.Address))
            {
                col.Item().Text(party.Address).FontColor(theme.Muted);
            }
        });
    }

    private static void ComposeFooter(IContainer container, InvoiceTheme theme, LayoutMetrics metrics)
    {
        container.BorderTop(1).BorderColor(theme.Border).PaddingTop(metrics.FooterPadding).Column(col =>
        {
            col.Item().Text(CourtesyNotice)
                .FontSize(metrics.FooterFontSize).FontColor(theme.Muted).Italic();
            col.Item().AlignRight().Text(t =>
            {
                var small = metrics.FooterFontSize - 0.5f;
                // Colore fisso, uguale per tutti i temi: è quello storico del PDF
                // di sempre e non deve cambiare (promessa pubblica).
                t.Span("Generato con Apri P7M — ").FontSize(small).FontColor(Colors.Grey.Medium);
                t.CurrentPageNumber().FontSize(small);
                t.Span(" / ").FontSize(small);
                t.TotalPages().FontSize(small);
            });
        });
    }

    /// <summary>Nel layout tabellare le righe pari restano bianche, le dispari ombreggiate.</summary>
    private static bool IsShaded(LayoutMetrics metrics, int rowIndex)
        => metrics.ZebraRows && rowIndex % 2 == 1;

    private static void HeaderCell(QuestPDF.Fluent.TableCellDescriptor h, string text, InvoiceTheme theme, LayoutMetrics metrics)
    {
        if (metrics.StrongTableHeader)
        {
            // Intestazione piena: fondo accento e testo chiaro, per staccare
            // dalle molte righe che seguono.
            h.Cell().Background(theme.Accent).Padding(metrics.CellPadding)
                .Text(text).Bold().FontSize(metrics.TableFontSize).FontColor(Colors.White);
            return;
        }

        h.Cell().Background(theme.TableHeader).Padding(metrics.CellPadding)
            .Text(text).SemiBold().FontSize(metrics.TableFontSize);
    }

    private static void BodyCell(QuestPDF.Fluent.TableDescriptor table, string text, InvoiceTheme theme, LayoutMetrics metrics, bool shaded = false)
    {
        IContainer cell = table.Cell();
        if (shaded)
        {
            cell = cell.Background(theme.BorderLight);
        }

        cell.BorderBottom(0.5f).BorderColor(theme.BorderLight).Padding(metrics.CellPadding)
            .Text(text ?? "").FontSize(metrics.TableFontSize);
    }
}
