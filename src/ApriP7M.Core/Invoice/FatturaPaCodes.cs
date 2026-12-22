namespace ApriP7M.Core.Invoice;

/// <summary>
/// Traduce i codici della FatturaPA (TD04, MP05, RT01...) in parole normali per
/// il PDF di cortesia. Un codice sconosciuto (o di una versione futura delle
/// specifiche) resta scritto così com'è: meglio il codice che niente.
/// </summary>
public static class FatturaPaCodes
{
    private static readonly Dictionary<string, string> DocumentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TD01"] = "Fattura",
        ["TD02"] = "Acconto o anticipo su fattura",
        ["TD03"] = "Acconto o anticipo su parcella",
        ["TD04"] = "Nota di credito",
        ["TD05"] = "Nota di debito",
        ["TD06"] = "Parcella",
        ["TD07"] = "Fattura semplificata",
        ["TD08"] = "Nota di credito semplificata",
        ["TD09"] = "Nota di debito semplificata",
        ["TD16"] = "Integrazione fattura reverse charge interno",
        ["TD17"] = "Integrazione o autofattura per acquisto di servizi dall'estero",
        ["TD18"] = "Integrazione per acquisto di beni intracomunitari",
        ["TD19"] = "Integrazione o autofattura per acquisto di beni (art. 17 c. 2)",
        ["TD20"] = "Autofattura per regolarizzazione e integrazione",
        ["TD21"] = "Autofattura per splafonamento",
        ["TD22"] = "Estrazione di beni da deposito IVA",
        ["TD23"] = "Estrazione di beni da deposito IVA con versamento dell'IVA",
        ["TD24"] = "Fattura differita",
        ["TD25"] = "Fattura differita (triangolazioni interne)",
        ["TD26"] = "Cessione di beni ammortizzabili e passaggi interni",
        ["TD27"] = "Fattura per autoconsumo o cessioni gratuite senza rivalsa",
        ["TD28"] = "Acquisti da San Marino con IVA"
    };

    private static readonly Dictionary<string, string> PaymentMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MP01"] = "Contanti",
        ["MP02"] = "Assegno",
        ["MP03"] = "Assegno circolare",
        ["MP04"] = "Contanti presso Tesoreria",
        ["MP05"] = "Bonifico",
        ["MP06"] = "Vaglia cambiario",
        ["MP07"] = "Bollettino bancario",
        ["MP08"] = "Carta di pagamento",
        ["MP09"] = "RID",
        ["MP10"] = "RID utenze",
        ["MP11"] = "RID veloce",
        ["MP12"] = "RiBa",
        ["MP13"] = "MAV",
        ["MP14"] = "Quietanza erario",
        ["MP15"] = "Giroconto su conti di contabilità speciale",
        ["MP16"] = "Domiciliazione bancaria",
        ["MP17"] = "Domiciliazione postale",
        ["MP18"] = "Bollettino di c/c postale",
        ["MP19"] = "SEPA Direct Debit",
        ["MP20"] = "SEPA Direct Debit CORE",
        ["MP21"] = "SEPA Direct Debit B2B",
        ["MP22"] = "Trattenuta su somme già riscosse",
        ["MP23"] = "PagoPA"
    };

    private static readonly Dictionary<string, string> PaymentConditions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TP01"] = "a rate",
        ["TP02"] = "in un'unica soluzione",
        ["TP03"] = "anticipo"
    };

    private static readonly Dictionary<string, string> WithholdingTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RT01"] = "Ritenuta persone fisiche",
        ["RT02"] = "Ritenuta persone giuridiche",
        ["RT03"] = "Contributo INPS",
        ["RT04"] = "Contributo ENASARCO",
        ["RT05"] = "Contributo ENPAM",
        ["RT06"] = "Altro contributo previdenziale"
    };

    // Solo la famiglia (N2, N3...): le sottovoci (N2.1, N3.5...) restano come codice.
    private static readonly Dictionary<string, string> Natures = new(StringComparer.OrdinalIgnoreCase)
    {
        ["N1"] = "esclusa (art. 15)",
        ["N2"] = "non soggetta",
        ["N3"] = "non imponibile",
        ["N4"] = "esente",
        ["N5"] = "regime del margine / IVA non esposta",
        ["N6"] = "inversione contabile (reverse charge)",
        ["N7"] = "IVA assolta in altro Stato UE"
    };

    /// <summary>"Nota di credito" per TD04; per un codice sconosciuto, il codice.</summary>
    public static string DocumentType(string? code) => Describe(DocumentTypes, code);

    /// <summary>true per la fattura ordinaria (TD01) o se il tipo manca.</summary>
    public static bool IsOrdinaryInvoice(string? code)
        => string.IsNullOrWhiteSpace(code) || code.Trim().Equals("TD01", StringComparison.OrdinalIgnoreCase);

    public static string PaymentMethod(string? code) => Describe(PaymentMethods, code);

    public static string PaymentConditionsLabel(string? code) => Describe(PaymentConditions, code);

    public static string WithholdingType(string? code) => Describe(WithholdingTypes, code);

    /// <summary>"N6.3 – inversione contabile (reverse charge)".</summary>
    public static string Nature(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return "";
        }

        var trimmed = code.Trim();
        var family = trimmed.Split('.')[0];
        return Natures.TryGetValue(family, out var label) ? $"{trimmed} – {label}" : trimmed;
    }

    private static string Describe(Dictionary<string, string> table, string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return "";
        }

        var trimmed = code.Trim();
        return table.TryGetValue(trimmed, out var label) ? label : trimmed;
    }
}
