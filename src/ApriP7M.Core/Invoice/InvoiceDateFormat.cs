using System.Globalization;

namespace ApriP7M.Core.Invoice;

/// <summary>
/// Date della fattura come le legge chi la riceve: gg/mm/aaaa. Nel file XML sono
/// aaaa-mm-gg, a volte con il fuso (2026-09-15+02:00): del fuso non serve nulla.
/// Vale solo per ciò che si mostra (PDF e titoli): CSV e nomi dei file hanno il loro formato.
/// </summary>
public static class InvoiceDateFormat
{
    /// <summary>Se il testo non è una data riconoscibile lo restituisce com'è.</summary>
    public static string ToItalian(string? raw)
    {
        var value = (raw ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return string.Empty;
        }

        // Solo la parte della data: il fuso viene scartato, senza conversioni
        // che potrebbero spostare il giorno.
        var datePart = value.Length >= 10 ? value[..10] : value;
        var rest = value.Length > 10 ? value[10..] : string.Empty;
        var restIsZone = rest.Length == 0 || rest == "Z" ||
            (rest.Length == 6 && (rest[0] is '+' or '-') && rest[3] == ':');

        return restIsZone && DateTime.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed)
            ? parsed.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : value;
    }
}
