using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using ApriP7M.Core.Batch;
using ApriP7M.Core.Invoice;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>L'elenco fatture in .xlsx: struttura, tipi delle celle e coerenza con il CSV.</summary>
public class XlsxWriterTests
{
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static InvoiceSummary SummaryOf(string supplier, string vat, string type, string date, string number,
        string? total, string taxable = "100.00", string tax = "22.00")
    {
        var totalElement = total is null ? "" : $"<ImportoTotaleDocumento>{total}</ImportoTotaleDocumento>";
        var xml = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <p:FatturaElettronica versione="FPR12" xmlns:p="http://ivaservizi.agenziaentrate.gov.it/docs/xsd/fatture/v1.2">
              <FatturaElettronicaHeader>
                <CedentePrestatore>
                  <DatiAnagrafici>
                    <IdFiscaleIVA><IdPaese>IT</IdPaese><IdCodice>{vat}</IdCodice></IdFiscaleIVA>
                    <Anagrafica><Denominazione>{supplier}</Denominazione></Anagrafica>
                  </DatiAnagrafici>
                </CedentePrestatore>
                <CessionarioCommittente>
                  <DatiAnagrafici><CodiceFiscale>RSSMRA80A01F205X</CodiceFiscale>
                    <Anagrafica><Nome>Mario</Nome><Cognome>Rossi</Cognome></Anagrafica>
                  </DatiAnagrafici>
                </CessionarioCommittente>
              </FatturaElettronicaHeader>
              <FatturaElettronicaBody>
                <DatiGenerali><DatiGeneraliDocumento>
                  <TipoDocumento>{type}</TipoDocumento><Divisa>EUR</Divisa><Data>{date}</Data><Numero>{number}</Numero>
                  {totalElement}
                </DatiGeneraliDocumento></DatiGenerali>
                <DatiBeniServizi>
                  <DettaglioLinee><NumeroLinea>1</NumeroLinea><Descrizione>x</Descrizione><PrezzoTotale>{taxable}</PrezzoTotale><AliquotaIVA>22.00</AliquotaIVA></DettaglioLinee>
                  <DatiRiepilogo><AliquotaIVA>22.00</AliquotaIVA><ImponibileImporto>{taxable}</ImponibileImporto><Imposta>{tax}</Imposta></DatiRiepilogo>
                </DatiBeniServizi>
              </FatturaElettronicaBody>
            </p:FatturaElettronica>
            """;
        return InvoiceSummary.FromInvoice(XmlInvoiceParser.Parse(Encoding.UTF8.GetBytes(xml)))!;
    }

    private static BatchConversionResult Run(bool canceled = false, params InvoiceSummary[] invoices)
        => new()
        {
            Items = [.. invoices.Select((inv, i) => BatchItemResult.Converted($"f{i}.xml", $"f{i}.pdf", $"f{i}.xml", inv))],
            Canceled = canceled
        };

    private static BatchConversionResult Typical() => Run(false,
        SummaryOf("Acme", "01234567890", "TD01", "2026-06-23", "1/2026", "122.00"),
        SummaryOf("Nota &amp; Co", "01234567890", "TD04", "2026-06-24", "NC1", "122.50", "100.41", "22.09"),
        SummaryOf("=CMD()", "09876543210", "TD01", "2026-06-25", "3", null));

    private static string Entry(byte[] xlsx, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static List<XElement> Cells(byte[] xlsx, int rowNumber)
        => XDocument.Parse(Entry(xlsx, "xl/worksheets/sheet1.xml"))
            .Descendants(Ns + "row").Single(r => (int)r.Attribute("r")! == rowNumber)
            .Elements(Ns + "c").ToList();

    private static XElement? At(byte[] xlsx, int row, int column)
        => Cells(xlsx, row).SingleOrDefault(c => (string?)c.Attribute("r") == (char)('A' + column) + row.ToString());

    private static string Text(XElement? c) => c is null ? "" : string.Concat(c.Descendants(Ns + "t").Select(t => t.Value));

    [Fact]
    public void Package_HasTheRequiredParts_AndSheetIsCalledFatture()
    {
        var bytes = InvoiceListXlsx.ToBytes(Typical());

        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var names = zip.Entries.Select(e => e.FullName).ToList();
        foreach (var part in new[] { "[Content_Types].xml", "_rels/.rels", "xl/workbook.xml",
                     "xl/_rels/workbook.xml.rels", "xl/styles.xml", "xl/worksheets/sheet1.xml" })
        {
            Assert.Contains(part, names);
            XDocument.Parse(Entry(bytes, part)); // XML valido
        }

        Assert.Equal("Fatture", XDocument.Parse(Entry(bytes, "xl/workbook.xml")).Descendants(Ns + "sheet").Single().Attribute("name")!.Value);
    }

    [Fact]
    public void FirstRow_HasTheSameHeadersAsTheCsv_AndIsBold()
    {
        var result = Typical();
        var bytes = InvoiceListXlsx.ToBytes(result);

        var csvHeader = BatchCsvExporter.ToCsv(result, onlyInvoices: true).Split("\r\n")[0].Split(';');
        var header = Cells(bytes, 1);
        Assert.Equal(csvHeader, header.Select(Text).ToArray());
        Assert.All(header, c => Assert.Equal("1", (string?)c.Attribute("s")));

        var styles = Entry(bytes, "xl/styles.xml");
        Assert.Contains("<b/>", styles);
    }

    [Fact]
    public void Date_IsAnExcelSerialWithDateStyle()
    {
        var bytes = InvoiceListXlsx.ToBytes(Typical());
        var date = At(bytes, 2, 0)!;

        Assert.Null(date.Attribute("t"));
        Assert.Equal("46196", date.Element(Ns + "v")!.Value);
        Assert.Equal("2", (string?)date.Attribute("s"));
        Assert.Contains("dd/mm/yyyy", Entry(bytes, "xl/styles.xml"));
    }

    [Fact]
    public void CreditNoteAmounts_AreNegativeNumbersWithAmountFormat()
    {
        var bytes = InvoiceListXlsx.ToBytes(Typical());

        Assert.Equal("-100.41", At(bytes, 3, 7)!.Element(Ns + "v")!.Value);
        Assert.Equal("-22.09", At(bytes, 3, 8)!.Element(Ns + "v")!.Value);
        Assert.Equal("-122.5", At(bytes, 3, 9)!.Element(Ns + "v")!.Value);
        Assert.Equal("3", (string?)At(bytes, 3, 9)!.Attribute("s"));
        Assert.Contains("#,##0.00", Entry(bytes, "xl/styles.xml"));
    }

    [Fact]
    public void VatAndNumber_StayText_WithLeadingZero()
    {
        var bytes = InvoiceListXlsx.ToBytes(Typical());

        Assert.Equal("inlineStr", (string?)At(bytes, 2, 2)!.Attribute("t"));
        Assert.EndsWith("01234567890", Text(At(bytes, 2, 2))); // "IT" + P.IVA: lo zero iniziale resta
        Assert.Equal("inlineStr", (string?)At(bytes, 2, 5)!.Attribute("t"));
        Assert.Equal("1/2026", Text(At(bytes, 2, 5)));
    }

    [Fact]
    public void SupplierStartingWithEquals_IsPlainText_NoFormulaAnywhere()
    {
        var bytes = InvoiceListXlsx.ToBytes(Typical());
        var sheet = Entry(bytes, "xl/worksheets/sheet1.xml");

        Assert.DoesNotContain("<f>", sheet);
        Assert.DoesNotContain("<f ", sheet);
        var cell = At(bytes, 4, 1)!;
        Assert.Equal("inlineStr", (string?)cell.Attribute("t"));
        Assert.Equal("=CMD()", Text(cell));
    }

    [Fact]
    public void HeaderRowIsFrozen_AndAutoFilterCoversTheRange()
    {
        var sheet = Entry(InvoiceListXlsx.ToBytes(Typical()), "xl/worksheets/sheet1.xml");
        var doc = XDocument.Parse(sheet);

        var pane = doc.Descendants(Ns + "pane").Single();
        Assert.Equal("1", pane.Attribute("ySplit")!.Value);
        Assert.Equal("frozen", pane.Attribute("state")!.Value);
        Assert.Equal("A1:N4", doc.Descendants(Ns + "autoFilter").Single().Attribute("ref")!.Value);
    }

    [Fact]
    public void FilterRange_HasTheHiddenDefinedName_ForLibreOffice()
    {
        var workbook = XDocument.Parse(Entry(InvoiceListXlsx.ToBytes(Typical()), "xl/workbook.xml"));

        var name = workbook.Descendants(Ns + "definedName").Single();
        Assert.Equal("_xlnm._FilterDatabase", name.Attribute("name")!.Value);
        Assert.Equal("0", name.Attribute("localSheetId")!.Value);
        Assert.Equal("1", name.Attribute("hidden")!.Value);
        Assert.Equal("'Fatture'!$A$1:$N$4", name.Value);

        // definedNames viene dopo sheets, come vuole lo schema.
        var order = workbook.Root!.Elements().Select(e => e.Name.LocalName).ToList();
        Assert.True(order.IndexOf("sheets") < order.IndexOf("definedNames"));
    }

    [Fact]
    public void FilterRange_SheetNameWithApostrophe_IsQuotedCorrectly()
    {
        var bytes = XlsxWriter.Write("L'elenco", ["A"], [new[] { new XlsxCell(XlsxCellKind.Text, "x") }]);

        var name = XDocument.Parse(Entry(bytes, "xl/workbook.xml")).Descendants(Ns + "definedName").Single();
        Assert.Equal("'L''elenco'!$A$1:$A$2", name.Value);
    }

    [Fact]
    public void Selection_StartsOnTheFirstDataCell()
    {
        var doc = XDocument.Parse(Entry(InvoiceListXlsx.ToBytes(Typical()), "xl/worksheets/sheet1.xml"));

        var selection = doc.Descendants(Ns + "selection").Single();
        Assert.Equal("bottomLeft", selection.Attribute("pane")!.Value);
        Assert.Equal("A2", selection.Attribute("activeCell")!.Value);
        Assert.Equal("A2", selection.Attribute("sqref")!.Value);
    }

    [Fact]
    public void CharactersNotAllowedInXml_AreRemoved()
    {
        // U+FFFE, U+FFFF e i surrogati spaiati rendono il file illeggibile per Excel.
        var text = "A\uFFFEB\uFFFFC\uD800D\uDC00E\uD83D\uDE00F";
        var bytes = XlsxWriter.Write("Fatture", ["Nome"], [new[] { new XlsxCell(XlsxCellKind.Text, text) }]);

        var sheet = Entry(bytes, "xl/worksheets/sheet1.xml");
        Assert.Equal("ABCDE\uD83D\uDE00F", Text(Cells(bytes, 2)[0]));
        Assert.DoesNotContain('\uFFFE', sheet);
        Assert.DoesNotContain('\uFFFF', sheet);
    }

    [Fact]
    public void DatesBeforeMarch1900_AreWrittenAsText()
    {
        // Excel conta il 29/02/1900, che non esiste: prima del 1° marzo 1900 il
        // seriale sarebbe sbagliato di un giorno (o negativo). Si scrive il testo.
        var rows = new List<IReadOnlyList<XlsxCell>>
        {
            new[] { new XlsxCell(XlsxCellKind.Date, Date: new DateOnly(1899, 12, 31)) },
            new[] { new XlsxCell(XlsxCellKind.Date, Date: new DateOnly(1900, 2, 28)) },
            new[] { new XlsxCell(XlsxCellKind.Date, Date: new DateOnly(1900, 3, 1)) },
            new[] { new XlsxCell(XlsxCellKind.Date, Date: new DateOnly(1, 1, 1)) }
        };
        var bytes = XlsxWriter.Write("Fatture", ["Data"], rows);

        var early = Cells(bytes, 2)[0];
        Assert.Equal("inlineStr", (string?)early.Attribute("t"));
        Assert.Equal("31/12/1899", Text(early));
        Assert.Equal("28/02/1900", Text(Cells(bytes, 3)[0]));
        Assert.Equal("01/01/0001", Text(Cells(bytes, 5)[0]));

        var march = Cells(bytes, 4)[0];
        Assert.Null(march.Attribute("t"));
        Assert.Equal("61", march.Element(Ns + "v")!.Value);
        Assert.Equal("2", (string?)march.Attribute("s"));
    }

    [Fact]
    public void SpecialAndAccentedCharacters_AreWrittenCorrectly()
    {
        var rows = new List<IReadOnlyList<XlsxCell>>
        {
            new[] { new XlsxCell(XlsxCellKind.Text, "Caffè & <Tè> \"x\" è\u0001") }
        };
        var bytes = XlsxWriter.Write("Fatture", ["Nome"], rows);

        Assert.Equal("Caffè & <Tè> \"x\" è", Text(Cells(bytes, 2)[0]));
    }

    [Fact]
    public void Notes_AreTheSameAsTheCsv()
    {
        var result = Typical();
        var bytes = InvoiceListXlsx.ToBytes(result);

        var csvRows = BatchCsvExporter.ToCsv(result, onlyInvoices: true)
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(r => r.Split(';')).ToList();
        Assert.Equal(3, csvRows.Count);
        for (var i = 0; i < csvRows.Count; i++)
        {
            Assert.Equal(csvRows[i][13], Text(At(bytes, i + 2, 13)));
            Assert.Equal(csvRows[i][11], Text(At(bytes, i + 2, 11)));
        }

        // Totale mancante: cella vuota (nessuna cella) e nota nel messaggio.
        Assert.Contains(BatchCsvExporter.TotalMissingNote, Text(At(bytes, 4, 13)));
        Assert.Null(At(bytes, 4, 9));
    }

    [Fact]
    public void Customer_ComesRightAfterTheSupplierVat_AsText()
    {
        var bytes = InvoiceListXlsx.ToBytes(Typical());

        var header = Cells(bytes, 1).Select(Text).ToArray();
        Assert.Equal(["Data", "Fornitore", "P.IVA fornitore", "Cliente", "P.IVA/C.F. cliente", "Numero"], header[..6]);
        // Il cliente delle fatture di prova non ha P.IVA: c'è il codice fiscale.
        Assert.Equal("Mario Rossi", Text(At(bytes, 2, 3)));
        Assert.Equal("inlineStr", (string?)At(bytes, 2, 4)!.Attribute("t"));
        Assert.Equal("RSSMRA80A01F205X", Text(At(bytes, 2, 4)));
    }

    [Fact]
    public void FileName_FollowsTheCsvConvention()
    {
        var d = new DateTime(2026, 12, 21);
        Assert.Equal("elenco-fatture-2026-12-21.xlsx", InvoiceListXlsx.SuggestFileName(d, partial: false));
        Assert.Equal("elenco-fatture-2026-12-21-parziale.xlsx", InvoiceListXlsx.SuggestFileName(d, partial: true));
        Assert.Equal("elenco-fatture-2026-12-21-parziale.xlsx", BatchCsvPolicy.XlsxFileName(Run(true), d));
    }
}
