using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace ApriP7M.Core.Batch;

/// <summary>Tipo di una cella del foglio: testo, numero (importi) o data.</summary>
public enum XlsxCellKind { Text, Number, Date }

/// <summary>Una cella del foglio, con il suo tipo vero (non tutto testo).</summary>
public sealed record XlsxCell(XlsxCellKind Kind, string? Text = null, decimal? Number = null, DateOnly? Date = null);

/// <summary>
/// Scrive un foglio Excel (.xlsx) a mano, senza librerie: un solo foglio con la
/// riga d'intestazione in grassetto, bloccata in alto e con i filtri. Le date
/// sono date vere (seriale Excel, formato gg/mm/aaaa), gli importi numeri veri
/// (#.##0,00 nella lingua del computer) e i testi restano testi, anche se
/// iniziano con "=": sono stringhe e non formule, così un nome strano non può
/// diventare un calcolo. Funzione pura: nessun accesso al disco.
/// </summary>
public static class XlsxWriter
{
    private const int HeaderStyle = 1;
    private const int DateStyle = 2;
    private const int AmountStyle = 3;

    public static byte[] Write(string sheetName, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<XlsxCell>> rows)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", ContentTypes);
            Add(zip, "_rels/.rels", RootRels);
            Add(zip, "xl/workbook.xml", Workbook(sheetName, FilterRange(headers, rows)));
            Add(zip, "xl/_rels/workbook.xml.rels", WorkbookRels);
            Add(zip, "xl/styles.xml", Styles);
            Add(zip, "xl/worksheets/sheet1.xml", Sheet(headers, rows));
        }

        return stream.ToArray();
    }

    private static void Add(ZipArchive zip, string name, string xml)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = entry.Open();
        var bytes = new UTF8Encoding(false).GetBytes(xml);
        s.Write(bytes, 0, bytes.Length);
    }

    private const string Header = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";

    private const string ContentTypes = Header +
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
        "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
        "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
        "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
        "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
        "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
        "</Types>";

    private const string RootRels = Header +
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
        "</Relationships>";

    private const string WorkbookRels = Header +
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
        "</Relationships>";

    // Il nome nascosto _xlnm._FilterDatabase con l'intervallo del filtro: Excel
    // lo ricrea da solo, LibreOffice senza non mostra i filtri.
    private static string Workbook(string sheetName, string filterRange)
    {
        var name = SheetName(sheetName);
        var quoted = "'" + name.Replace("'", "''") + "'!" + filterRange;
        return Header +
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            "<sheets><sheet name=\"" + Escape(name) + "\" sheetId=\"1\" r:id=\"rId1\"/></sheets>" +
            "<definedNames><definedName name=\"_xlnm._FilterDatabase\" localSheetId=\"0\" hidden=\"1\">" +
            Escape(quoted) + "</definedName></definedNames></workbook>";
    }

    /// <summary>Intervallo del filtro, dall'intestazione all'ultima riga, con i $ ("$A$1:$L$4").</summary>
    private static string FilterRange(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<XlsxCell>> rows)
    {
        var lastColumn = ColumnName(Math.Max(1, headers.Count) - 1);
        var lastRow = (rows.Count + 1).ToString(CultureInfo.InvariantCulture);
        return "$A$1:$" + lastColumn + "$" + lastRow;
    }

    // 0 normale, 1 intestazione in grassetto, 2 data gg/mm/aaaa, 3 importo #,##0.00.
    private const string Styles = Header +
        "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
        "<numFmts count=\"2\"><numFmt numFmtId=\"164\" formatCode=\"dd/mm/yyyy\"/><numFmt numFmtId=\"165\" formatCode=\"#,##0.00\"/></numFmts>" +
        "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
        "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
        "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
        "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
        "<cellXfs count=\"4\">" +
        "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
        "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
        "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +
        "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +
        "</cellXfs>" +
        "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
        "</styleSheet>";

    private static string Sheet(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<XlsxCell>> rows)
    {
        var columns = Math.Max(1, headers.Count);
        var lastColumn = ColumnName(columns - 1);
        var lastRow = rows.Count + 1;

        var sb = new StringBuilder(Header);
        sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
        sb.Append("<sheetViews><sheetView workbookViewId=\"0\">");
        sb.Append("<pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/>");
        sb.Append("<selection pane=\"bottomLeft\" activeCell=\"A2\" sqref=\"A2\"/></sheetView></sheetViews>");
        sb.Append("<cols><col min=\"1\" max=\"").Append(columns).Append("\" width=\"18\" customWidth=\"1\"/></cols>");
        sb.Append("<sheetData>");

        sb.Append("<row r=\"1\">");
        for (var c = 0; c < headers.Count; c++)
        {
            AppendText(sb, ColumnName(c) + "1", headers[c], HeaderStyle);
        }
        sb.Append("</row>");

        for (var r = 0; r < rows.Count; r++)
        {
            var rowNumber = r + 2;
            sb.Append("<row r=\"").Append(rowNumber).Append("\">");
            var cells = rows[r];
            for (var c = 0; c < cells.Count; c++)
            {
                AppendCell(sb, ColumnName(c) + rowNumber.ToString(CultureInfo.InvariantCulture), cells[c]);
            }
            sb.Append("</row>");
        }

        sb.Append("</sheetData>");
        sb.Append("<autoFilter ref=\"A1:").Append(lastColumn).Append(lastRow.ToString(CultureInfo.InvariantCulture)).Append("\"/>");
        sb.Append("</worksheet>");
        return sb.ToString();
    }

    private static void AppendCell(StringBuilder sb, string reference, XlsxCell cell)
    {
        switch (cell.Kind)
        {
            case XlsxCellKind.Number when cell.Number is { } number:
                sb.Append("<c r=\"").Append(reference).Append("\" s=\"").Append(AmountStyle).Append("\"><v>")
                  .Append(number.ToString("0.############################", CultureInfo.InvariantCulture))
                  .Append("</v></c>");
                break;
            // Prima del 1° marzo 1900 il seriale di Excel è sbagliato (conta il
            // 29/02/1900, che non esiste) o negativo: la data resta testo.
            case XlsxCellKind.Date when cell.Date is { } early && early < FirstReliableDate:
                AppendText(sb, reference, early.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), 0);
                break;
            case XlsxCellKind.Date when cell.Date is { } date:
                var serial = date.DayNumber - new DateOnly(1899, 12, 30).DayNumber;
                sb.Append("<c r=\"").Append(reference).Append("\" s=\"").Append(DateStyle).Append("\"><v>")
                  .Append(serial.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                break;
            case XlsxCellKind.Text when !string.IsNullOrEmpty(cell.Text):
                AppendText(sb, reference, cell.Text, 0);
                break;
            // Cella vuota: non si scrive niente.
        }
    }

    private static readonly DateOnly FirstReliableDate = new(1900, 3, 1);

    // Stringa "inline": mai una formula, qualunque cosa contenga.
    private static void AppendText(StringBuilder sb, string reference, string text, int style)
    {
        sb.Append("<c r=\"").Append(reference).Append('"');
        if (style != 0)
        {
            sb.Append(" s=\"").Append(style).Append('"');
        }
        sb.Append(" t=\"inlineStr\"><is><t xml:space=\"preserve\">").Append(Escape(text)).Append("</t></is></c>");
    }

    private static string Escape(string text)
    {
        var clean = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];

            // Una coppia di surrogati (emoji e simili) è un carattere vero: resta.
            if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                clean.Append(ch).Append(text[i + 1]);
                i++;
                continue;
            }

            // Nell'XML 1.0 non sono ammessi i caratteri di controllo (tranne tab
            // e a capo), U+FFFE, U+FFFF e i surrogati spaiati: Excel non
            // aprirebbe il file.
            if (char.IsSurrogate(ch) || ch is '\uFFFE' or '\uFFFF')
            {
                continue;
            }

            if (ch >= 0x20 || ch is '\t' or '\n' or '\r')
            {
                clean.Append(ch);
            }
        }
        return SecurityElement.Escape(clean.ToString()) ?? "";
    }

    // Excel: massimo 31 caratteri e niente : \ / ? * [ ]
    private static string SheetName(string name)
    {
        var clean = new string(name.Where(c => !":\\/?*[]".Contains(c)).ToArray()).Trim();
        if (clean.Length == 0)
        {
            clean = "Foglio1";
        }
        return clean.Length > 31 ? clean[..31] : clean;
    }

    private static string ColumnName(int index)
    {
        var name = "";
        for (var n = index + 1; n > 0; n = (n - 1) / 26)
        {
            name = (char)('A' + (n - 1) % 26) + name;
        }
        return name;
    }
}
