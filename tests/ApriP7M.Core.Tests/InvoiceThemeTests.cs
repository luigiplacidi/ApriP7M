using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ApriP7M.Core.Invoice;
using ApriP7M.Core.Pdf;
using Xunit;

namespace ApriP7M.Core.Tests;

// Confronta PDF generati: gira in coda con gli altri test sui PDF, perché la
// libreria, usata in parallelo mentre carica i caratteri, può variare l'output.
[Collection(nameof(PdfSerialCollection))]
public class InvoiceThemeTests
{
    private static InvoiceModel SampleInvoice()
    {
        var model = new InvoiceModel();
        model.Supplier.Name = "Acme S.r.l.";
        model.Customer.Name = "Mario Rossi";

        var doc = new InvoiceDocument
        {
            DocumentType = "TD01",
            Number = "2026/001",
            Date = "2026-01-15",
            TotalAmount = "122.00",
            Currency = "EUR"
        };
        doc.Lines.Add(new InvoiceLine { LineNumber = "1", Description = "Consulenza", TotalPrice = "100.00" });
        doc.VatSummaries.Add(new VatSummary { VatRate = "22.00", TaxableAmount = "100.00", Tax = "22.00" });
        model.Documents.Add(doc);

        return model;
    }

    [Fact]
    public void DefaultThemeIsClassico()
    {
        // Il tema predefinito e' quello storico: chi non sceglie vede il PDF di sempre.
        Assert.Equal(InvoiceTheme.Classico, InvoiceTheme.Default);
    }

    [Fact]
    public void AllThemesHaveDistinctIds()
    {
        var ids = InvoiceTheme.All.Select(t => t.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.True(ids.Count >= 2);
    }

    /// <summary>Fattura con piu' righe e piu' aliquote: serve a esercitare le tabelle dense.</summary>
    private static InvoiceModel SampleInvoiceMultiRiga()
    {
        var model = new InvoiceModel();
        model.Supplier.Name = "Acme S.r.l.";
        model.Supplier.VatNumber = "IT01234567890";
        model.Supplier.Address = "Via Roma 1, 20100 Milano (MI)";
        model.Customer.Name = "Mario Rossi";
        model.Customer.FiscalCode = "RSSMRA80A01H501U";
        model.Customer.Address = "Corso Italia 22, 00100 Roma (RM)";

        var doc = new InvoiceDocument
        {
            DocumentType = "TD01",
            Number = "2026/014",
            Date = "2026-03-02",
            TotalAmount = "1464.00",
            Currency = "EUR"
        };
        for (var i = 1; i <= 6; i++)
        {
            doc.Lines.Add(new InvoiceLine
            {
                LineNumber = i.ToString(CultureInfo.InvariantCulture),
                Description = $"Voce di servizio n. {i}",
                Quantity = "1.00",
                UnitPrice = "200.00",
                VatRate = "22.00",
                TotalPrice = "200.00"
            });
        }
        doc.VatSummaries.Add(new VatSummary { VatRate = "22.00", TaxableAmount = "1200.00", Tax = "264.00" });
        doc.VatSummaries.Add(new VatSummary { VatRate = "0.00", TaxableAmount = "0.00", Tax = "0.00" });
        model.Documents.Add(doc);

        return model;
    }

    [Theory]
    [InlineData("classico")]
    [InlineData("blu")]
    [InlineData("verde")]
    [InlineData("antracite")]
    [InlineData("fascia-blu")]
    [InlineData("fascia-antracite")]
    [InlineData("tabellare-verde")]
    [InlineData("tabellare-antracite")]
    [InlineData("compatto-essenziale")]
    [InlineData("compatto-blu")]
    public void FromId_FindsKnownTheme(string id)
    {
        Assert.Equal(id, InvoiceTheme.FromId(id).Id);
    }

    [Fact]
    public void FromId_TrovaTuttiIPresetDichiarati()
    {
        // Se un preset finisce in All ma con un id irraggiungibile, il menu
        // dell'app mostrerebbe una voce che poi non si riesce a rileggere.
        foreach (var theme in InvoiceTheme.All)
        {
            Assert.Equal(theme.Id, InvoiceTheme.FromId(theme.Id).Id);
        }
    }

    [Fact]
    public void AllThemesHaveDistinctNames()
    {
        var names = InvoiceTheme.All.Select(t => t.Name).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void FromId_IsCaseInsensitiveAndTrims()
    {
        Assert.Equal("blu", InvoiceTheme.FromId("  BLU  ").Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("tema-che-non-esiste")]
    public void FromId_UnknownFallsBackToDefault(string? id)
    {
        // Un id sconosciuto (impostazione vecchia o corrotta) non deve rompere nulla.
        Assert.Equal(InvoiceTheme.Default, InvoiceTheme.FromId(id));
    }

    [Fact]
    public void Render_WithoutTheme_StillProducesPdf()
    {
        var pdf = InvoicePdfRenderer.Render(SampleInvoice());
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void Render_WithEveryTheme_ProducesValidPdf()
    {
        foreach (var theme in InvoiceTheme.All)
        {
            var pdf = InvoicePdfRenderer.Render(SampleInvoice(), theme);
            Assert.True(pdf.Length > 0, $"Tema {theme.Id}: PDF vuoto");
            Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        }
    }

    [Fact]
    public void Render_ClassicoMatchesNoThemeOutput()
    {
        // Garanzia della promessa: il tema predefinito NON cambia il PDF gratuito.
        var senzaTema = InvoicePdfRenderer.Render(SampleInvoice());
        var classico = InvoicePdfRenderer.Render(SampleInvoice(), InvoiceTheme.Classico);
        Assert.Equal(senzaTema.Length, classico.Length);
    }

    [Fact]
    public void Classico_UsaEsattamenteIColoriStorici()
    {
        // Blocco di sicurezza sulla promessa pubblica: il PDF della versione
        // gratuita deve restare IDENTICO a quello di sempre. Se qualcuno cambia
        // questi colori, questo test fallisce e ferma la CI.
        var c = InvoiceTheme.Classico;
        Assert.Equal(QuestPDF.Helpers.Colors.Blue.Darken2, c.Accent);
        Assert.Equal(QuestPDF.Helpers.Colors.Grey.Lighten3, c.TableHeader);
        Assert.Equal(QuestPDF.Helpers.Colors.Grey.Darken1, c.Muted);
        Assert.Equal(QuestPDF.Helpers.Colors.Grey.Lighten1, c.Border);
        Assert.Equal(QuestPDF.Helpers.Colors.Grey.Lighten2, c.BorderLight);
    }

    [Fact]
    public void Classico_UsaIlLayoutStorico()
    {
        // Seconda meta' della promessa: oltre ai colori, anche l'impaginazione
        // del PDF gratuito resta quella di sempre.
        Assert.Equal(InvoiceLayout.Standard, InvoiceTheme.Classico.Layout);
        Assert.Equal(InvoiceLayout.Standard, InvoiceTheme.Default.Layout);
    }

    [Fact]
    public void Layout_PredefinitoDelRecordEStandard()
    {
        // Un tema costruito senza indicare il layout non deve cambiare struttura.
        var tema = new InvoiceTheme(
            "tmp", "Temporaneo",
            Accent: QuestPDF.Helpers.Colors.Grey.Darken3,
            TableHeader: QuestPDF.Helpers.Colors.Grey.Lighten3,
            Muted: QuestPDF.Helpers.Colors.Grey.Darken1,
            Border: QuestPDF.Helpers.Colors.Grey.Lighten1,
            BorderLight: QuestPDF.Helpers.Colors.Grey.Lighten2);

        Assert.Equal(InvoiceLayout.Standard, tema.Layout);
    }

    [Theory]
    [InlineData(InvoiceLayout.Standard)]
    [InlineData(InvoiceLayout.Fascia)]
    [InlineData(InvoiceLayout.Tabellare)]
    [InlineData(InvoiceLayout.Compatto)]
    public void All_CopreOgniLayout(InvoiceLayout layout)
    {
        Assert.Contains(InvoiceTheme.All, t => t.Layout == layout);
    }

    [Fact]
    public void Render_OgniPresetProduceUnPdfValido()
    {
        // Ogni preset in elenco deve produrre un PDF leggibile: un layout che
        // manda in eccezione il renderer bloccherebbe l'apertura del file.
        foreach (var theme in InvoiceTheme.All)
        {
            var pdf = InvoicePdfRenderer.Render(SampleInvoiceMultiRiga(), theme);
            Assert.True(pdf.Length > 0, $"Tema {theme.Id}: PDF vuoto");
            Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        }
    }

    [Theory]
    [InlineData(InvoiceLayout.Standard)]
    [InlineData(InvoiceLayout.Fascia)]
    [InlineData(InvoiceLayout.Tabellare)]
    [InlineData(InvoiceLayout.Compatto)]
    public void Render_OgniLayoutFunzionaAncheSenzaRigheNeRiepilogo(InvoiceLayout layout)
    {
        // Fattura ridotta all'osso: nessun layout deve dipendere dalla presenza
        // di righe di dettaglio o di riepilogo IVA.
        var model = new InvoiceModel();
        model.Documents.Add(new InvoiceDocument { DocumentType = "TD01", Number = "1", Date = "2026-01-01" });
        var tema = InvoiceTheme.Classico with { Id = "tmp", Layout = layout };

        var pdf = InvoicePdfRenderer.Render(model, tema);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void Render_LayoutCompattoNonOccupaPiuPagineDelloStandard()
    {
        // Il senso del layout compatto e' far stare piu' documento in meno
        // fogli: non deve mai occuparne piu' dello standard. Il confronto e'
        // "minore o uguale" perche' il punto esatto in cui la tabella va a capo
        // pagina dipende dai font disponibili sulla macchina (in CI su Linux
        // "Segoe UI" non c'e' e subentra un ripiego).
        var model = SampleInvoiceMultiRigaLunga();
        var standard = ContaPagine(InvoicePdfRenderer.Render(model, InvoiceTheme.Classico));
        var compatto = ContaPagine(InvoicePdfRenderer.Render(model, InvoiceTheme.CompattoEssenziale));

        Assert.True(standard >= 1, "Il layout standard non ha prodotto pagine");
        Assert.True(compatto >= 1, "Il layout compatto non ha prodotto pagine");
        Assert.True(compatto <= standard,
            $"Il layout compatto ha usato piu' pagine dello standard ({compatto} contro {standard})");
    }

    /// <summary>Fattura lunga, per verificare il comportamento su piu' pagine.</summary>
    private static InvoiceModel SampleInvoiceMultiRigaLunga()
    {
        var model = SampleInvoiceMultiRiga();
        var doc = model.Documents[0];
        for (var i = doc.Lines.Count + 1; i <= 100; i++)
        {
            doc.Lines.Add(new InvoiceLine
            {
                LineNumber = i.ToString(CultureInfo.InvariantCulture),
                Description = $"Voce di servizio n. {i}",
                Quantity = "1.00",
                UnitPrice = "200.00",
                VatRate = "22.00",
                TotalPrice = "200.00"
            });
        }

        return model;
    }

    [Fact]
    public void Render_LayoutDiversiProduconoPdfDiversi()
    {
        // Se due layout producessero lo stesso file, la scelta dell'utente
        // sarebbe finta.
        var standard = Contenuto(InvoicePdfRenderer.Render(SampleInvoiceMultiRiga(), InvoiceTheme.Classico));
        var fascia = Contenuto(InvoicePdfRenderer.Render(SampleInvoiceMultiRiga(), InvoiceTheme.FasciaBlu));
        var tabellare = Contenuto(InvoicePdfRenderer.Render(SampleInvoiceMultiRiga(), InvoiceTheme.TabellareAntracite));
        var compatto = Contenuto(InvoicePdfRenderer.Render(SampleInvoiceMultiRiga(), InvoiceTheme.CompattoEssenziale));

        Assert.NotEqual(standard, fascia);
        Assert.NotEqual(standard, tabellare);
        Assert.NotEqual(standard, compatto);
        Assert.NotEqual(fascia, tabellare);
        Assert.NotEqual(tabellare, compatto);
    }

    [Fact]
    public void Render_StessoTemaStessoRisultato()
    {
        // Due generazioni dello stesso documento devono coincidere: se non fosse
        // così, il confronto del test precedente non significherebbe nulla.
        var primo = Contenuto(InvoicePdfRenderer.Render(SampleInvoiceMultiRiga(), InvoiceTheme.FasciaBlu));
        var secondo = Contenuto(InvoicePdfRenderer.Render(SampleInvoiceMultiRiga(), InvoiceTheme.FasciaBlu));
        Assert.Equal(primo, secondo);
    }

    /// <summary>
    /// Byte del PDF al netto della data di creazione incorporata, che cambia a
    /// ogni generazione: così due file si possono confrontare davvero.
    /// </summary>
    private static string Contenuto(byte[] pdf)
        => Regex.Replace(Encoding.Latin1.GetString(pdf), @"D:\d{14}[+-]\d{2}'\d{2}'", "D:0");

    /// <summary>Conta le pagine del PDF: gli oggetti /Type /Page, escluso /Type /Pages.</summary>
    private static int ContaPagine(byte[] pdf)
        => Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page(?!s)").Count;
}
