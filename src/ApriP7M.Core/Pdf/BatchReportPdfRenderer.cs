using System.Globalization;
using ApriP7M.Core.Batch;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ApriP7M.Core.Pdf;

/// <summary>
/// Il rapporto del giro come PDF da stampare: A4 orizzontale, intestazione
/// facoltativa (logo a sinistra, testo a destra), titolo, data e conteggi, una
/// tabella con una riga per documento e il piè di pagina con il numero di
/// pagina. Stile sobrio, come il tema predefinito delle fatture.
/// </summary>
public static class BatchReportPdfRenderer
{
    public const string Title = "Rapporto della conversione";

    /// <summary>
    /// L'avvertenza sulle firme, identica a quella del riquadro della firma:
    /// sotto il titolo nella prima pagina e nel piè di pagina di tutte. Il
    /// rapporto si stampa e si consegna: "La firma corrisponde: Sì" non deve
    /// sembrare una verifica con valore legale.
    /// </summary>
    public const string Notice = Signatures.SignatureSummary.Disclaimer;
    private const float MaxLogoHeight = 40;

    private static readonly string[] Columns =
        ["Esito", "File di partenza", "Documento creato", "Firmato da", "Data della firma", "La firma corrisponde", "Note"];

    private static readonly float[] ColumnWeights = [1.1f, 2.6f, 2.6f, 2.2f, 1.2f, 1.3f, 3f];

    public static byte[] Render(BatchReport report, string? headerText, byte[]? logo)
    {
        ArgumentNullException.ThrowIfNull(report);
        QuestPdfSetup.Ensure();

        // Un logo che non si può usare non fa fallire il rapporto: si salta.
        var usableLogo = logo is not null && ReportLogo.IsAcceptable(logo, out _) ? logo : null;
        try
        {
            return Build(report, headerText, usableLogo);
        }
        catch when (usableLogo is not null)
        {
            // Forma giusta ma contenuto che la libreria non legge: senza logo.
            return Build(report, headerText, null);
        }
    }

    private static byte[] Build(BatchReport report, string? headerText, byte[]? logo)
    {
        var theme = InvoiceTheme.Default;
        var header = string.IsNullOrWhiteSpace(headerText) ? null : headerText.Trim();

        var document = Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(1.5f, Unit.Centimetre);
            page.DefaultTextStyle(t => t.FontSize(9).FontFamily("Segoe UI", "Arial"));

            page.Header().Element(c => ComposeHeader(c, report, header, logo, theme));
            page.Content().PaddingTop(8).Element(c => ComposeTable(c, report, theme));
            page.Footer().Column(col =>
            {
                col.Item().AlignCenter().Text(Notice).FontSize(8).FontColor(theme.Muted);
                col.Item().AlignCenter().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(8).FontColor(theme.Muted));
                    t.Span("Pagina ");
                    t.CurrentPageNumber();
                    t.Span(" di ");
                    t.TotalPages();
                    t.Span(" · Creato con Apri P7M");
                });
            });
        }));

        // Anche nelle proprietà del file (Oggetto), dove si legge in chiaro.
        return document
            .WithMetadata(new DocumentMetadata { Title = Title, Subject = Notice, Creator = "Apri P7M" })
            .GeneratePdf();
    }

    private static void ComposeHeader(IContainer container, BatchReport report, string? header, byte[]? logo, InvoiceTheme theme)
    {
        container.Column(col =>
        {
            if (logo is not null || header is not null)
            {
                col.Item().PaddingBottom(8).Row(row =>
                {
                    if (logo is not null)
                    {
                        row.AutoItem().MaxHeight(MaxLogoHeight).Image(logo).FitHeight();
                    }

                    row.RelativeItem().AlignRight().AlignMiddle().Text(header ?? "")
                        .FontSize(14).Bold().FontColor(theme.Accent);
                });
            }

            col.Item().Text(Title).FontSize(18).Bold().FontColor(theme.Accent);

            var when = report.CreatedLocal.ToString("dd/MM/yyyy 'alle' HH:mm", CultureInfo.InvariantCulture);
            var line = $"Creato il {when}";
            if (!string.IsNullOrWhiteSpace(report.SourceLabel))
            {
                line += " · " + report.SourceLabel;
            }

            if (!string.IsNullOrWhiteSpace(report.CountsLine))
            {
                line += " · " + report.CountsLine;
            }

            col.Item().PaddingTop(2).Text(line).FontColor(theme.Muted);

            // Solo nella prima pagina: nelle altre c'è nel piè di pagina.
            col.Item().ShowOnce().PaddingTop(2).Text(Notice).FontColor(theme.Muted);
        });
    }

    private static void ComposeTable(IContainer container, BatchReport report, InvoiceTheme theme)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(cols =>
            {
                foreach (var w in ColumnWeights)
                {
                    cols.RelativeColumn(w);
                }
            });

            table.Header(h =>
            {
                foreach (var name in Columns)
                {
                    h.Cell().Background(theme.TableHeader).BorderBottom(1).BorderColor(theme.Border)
                        .Padding(4).Text(name).Bold();
                }
            });

            for (var i = 0; i < report.Rows.Count; i++)
            {
                var row = report.Rows[i];
                var shaded = i % 2 == 1;
                string?[] cells =
                    [row.Outcome, row.SourceFile, row.CreatedFile, row.SignedBy, row.SigningDate, row.SignatureMatches, row.Note];
                foreach (var cell in cells)
                {
                    var c = table.Cell().BorderBottom(0.5f).BorderColor(theme.BorderLight);
                    if (shaded)
                    {
                        c = c.Background(Colors.Grey.Lighten4);
                    }

                    c.Padding(4).Text(cell ?? "");
                }
            }
        });
    }
}
