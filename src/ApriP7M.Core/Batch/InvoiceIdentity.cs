using ApriP7M.Core.Invoice;

namespace ApriP7M.Core.Batch;

/// <summary>
/// Identità di una fattura, indipendente dal file che la contiene: partita IVA
/// (o, se manca, codice fiscale) del fornitore + tipo documento + numero +
/// data + P.IVA (o codice fiscale, o niente) del cliente. È ciò che la rende
/// unica, quindi la stessa fattura arrivata
/// da due file (lo XML accanto allo ZIP dell'Agenzia, una cartella copiata, uno
/// ZIP riscaricato) ha la stessa identità, e due fatture diverse no.
///
/// <para>
/// Un lotto ha un'identità per ogni corpo. Se a un corpo manca uno dei dati il
/// documento non ha identità (lista vuota): nel dubbio non lo si considera mai
/// un doppione, e vale solo la chiave del file come prima. Lo stesso per i
/// documenti che non sono fatture (PDF, p7m qualsiasi).
/// </para>
///
/// <para>
/// Funzione pura. Le chiavi contengono dati della fattura: chi le salva (la
/// storia delle conversioni) ne tiene solo un'impronta.
/// </para>
/// </summary>
public static class InvoiceIdentity
{
    private const string Prefix = "fattura|";

    /// <summary>Identità delle fatture del documento, una per corpo, senza ripetizioni.</summary>
    public static IReadOnlyList<string> Keys(InvoiceSummary? summary)
    {
        if (summary is null)
        {
            return [];
        }

        IReadOnlyList<InvoiceSummary> bodies = summary.Bodies.Count > 0 ? summary.Bodies : [summary];
        var keys = new List<string>(bodies.Count);

        foreach (var body in bodies)
        {
            var key = KeyOf(body);
            if (key is null)
            {
                return [];
            }

            if (!keys.Contains(key))
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    private static string? KeyOf(InvoiceSummary body)
    {
        var supplier = Normalize(body.SupplierVatNumber);
        if (supplier.Length == 0)
        {
            supplier = Normalize(body.SupplierTaxCode);
        }

        var number = Normalize(body.Number);
        var date = InvoiceFileNaming.DateOnly(body.Date);

        if (supplier.Length == 0 || number.Length == 0 || date.Length == 0)
        {
            return null;
        }

        // Il cliente rende la chiave più stretta, per ogni tipo di documento.
        // Serve soprattutto alle autofatture (TD16–TD20, TD28): il cedente è il
        // fornitore estero originale, ma numero e data li assegna il cliente,
        // quindi due clienti diversi possono avere la "stessa" TD17 n. 1 del
        // 31 gennaio per la stessa fattura di Amazon EU. Vuoto è ammesso.
        var customer = Normalize(body.CustomerVatNumber);
        if (customer.Length == 0)
        {
            customer = Normalize(body.CustomerTaxCode);
        }

        return Prefix + supplier + "|" + Normalize(body.DocumentType) + "|" + number + "|" + date + "|" + customer;
    }

    // Spazi e maiuscole non fanno una fattura diversa.
    private static string Normalize(string? value)
        => string.Concat((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
}
