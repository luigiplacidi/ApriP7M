using System.Globalization;
using System.Text;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Il rapporto del giro in CSV: stesso formato tecnico dell'elenco fatture
/// (UTF-8 con BOM, punto e virgola, righe a capo CRLF, formule neutralizzate).
/// </summary>
public static class BatchReportCsv
{
    private static readonly string[] Header =
    [
        "Esito", "File di partenza", "Documento creato", "Firmato da",
        "Data della firma", "La firma corrisponde", "Note"
    ];

    /// <summary>Ultima riga del CSV, dopo la tabella.</summary>
    public const string NoteLine = "Nota: " + Signatures.SignatureSummary.Disclaimer;

    public static byte[] ToBytes(BatchReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var builder = new StringBuilder();
        AppendRow(builder, Header);
        foreach (var row in report.Rows)
        {
            AppendRow(builder,
            [
                row.Outcome, row.SourceFile, row.CreatedFile ?? "", row.SignedBy ?? "",
                row.SigningDate ?? "", row.SignatureMatches ?? "", row.Note ?? ""
            ]);
        }

        // L'avvertenza sulle firme, uguale a quella del riquadro della firma:
        // dopo una riga vuota, in fondo alla tabella, dove Excel la mostra.
        builder.Append(BatchCsvExporter.NewLine);
        AppendRow(builder, [NoteLine]);

        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(builder.ToString());
        var bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);
        return bytes;
    }

    /// <summary>Per esempio <c>rapporto-conversione-2026-12-21.csv</c>.</summary>
    public static string SuggestFileName(DateTime d)
        => "rapporto-conversione-" + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv";

    private static void AppendRow(StringBuilder builder, IReadOnlyList<string> fields)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(BatchCsvExporter.Separator);
            }

            builder.Append(BatchCsvExporter.Escape(fields[i]));
        }

        builder.Append(BatchCsvExporter.NewLine);
    }
}
