using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ApriP7M.Core.Pdf;

/// <summary>
/// Aspetto grafico del PDF di cortesia della fattura: colori <b>e</b>
/// impaginazione (<see cref="InvoiceLayout"/>). Sono tinte sobrie e
/// istituzionali: il PDF resta un documento che si gira al commercialista o al
/// cliente, non un depliant.
///
/// <para>
/// <see cref="Classico"/> riproduce <b>esattamente</b> i colori e il layout
/// storici dell'app ed è il tema predefinito: chi non sceglie nulla continua a
/// vedere il PDF di sempre, identico a prima.
/// </para>
/// </summary>
public sealed record InvoiceTheme(
    string Id,
    string Name,
    Color Accent,
    Color TableHeader,
    Color Muted,
    Color Border,
    Color BorderLight,
    InvoiceLayout Layout = InvoiceLayout.Standard)
{
    /// <summary>Il PDF di sempre: azzurro sobrio su grigi neutri. Predefinito.</summary>
    public static readonly InvoiceTheme Classico = new(
        "classico", "Classico",
        Accent: Colors.Blue.Darken2,
        TableHeader: Colors.Grey.Lighten3,
        Muted: Colors.Grey.Darken1,
        Border: Colors.Grey.Lighten1,
        BorderLight: Colors.Grey.Lighten2);

    /// <summary>Blu più profondo, con intestazioni di tabella appena azzurrate.</summary>
    public static readonly InvoiceTheme BluIstituzionale = new(
        "blu", "Blu istituzionale",
        Accent: Colors.Blue.Darken4,
        TableHeader: Colors.Blue.Lighten5,
        Muted: Colors.BlueGrey.Darken1,
        Border: Colors.Blue.Lighten3,
        BorderLight: Colors.Blue.Lighten4);

    /// <summary>Verde scuro, leggibile e discreto.</summary>
    public static readonly InvoiceTheme Verde = new(
        "verde", "Verde",
        Accent: Colors.Green.Darken3,
        TableHeader: Colors.Green.Lighten5,
        Muted: Colors.Grey.Darken1,
        Border: Colors.Green.Lighten3,
        BorderLight: Colors.Green.Lighten4);

    /// <summary>Scala di grigi: massima sobrieta', ottimo anche stampato in bianco e nero.</summary>
    public static readonly InvoiceTheme Antracite = new(
        "antracite", "Antracite",
        Accent: Colors.Grey.Darken4,
        TableHeader: Colors.Grey.Lighten3,
        Muted: Colors.Grey.Darken2,
        Border: Colors.Grey.Darken1,
        BorderLight: Colors.Grey.Lighten2);

    // ----------------------------------------------------------------------
    // Temi con impaginazione alternativa: stesse tinte sobrie, struttura di
    // pagina diversa. Riusano le tavolozze già definite sopra così che una
    // correzione di colore valga per tutte le varianti.
    // ----------------------------------------------------------------------

    /// <summary>Testata a banda piena blu, resto della pagina come lo standard.</summary>
    public static readonly InvoiceTheme FasciaBlu = BluIstituzionale with
    {
        Id = "fascia-blu",
        Name = "Fascia blu",
        Layout = InvoiceLayout.Fascia
    };

    /// <summary>Testata a banda piena in grigio scuro: sobria anche stampata in bianco e nero.</summary>
    public static readonly InvoiceTheme FasciaAntracite = Antracite with
    {
        Id = "fascia-antracite",
        Name = "Fascia antracite",
        Layout = InvoiceLayout.Fascia
    };

    /// <summary>Tabelle dense in scala di grigi, per fatture con molte righe.</summary>
    public static readonly InvoiceTheme TabellareAntracite = Antracite with
    {
        Id = "tabellare-antracite",
        Name = "Tabellare antracite",
        Layout = InvoiceLayout.Tabellare
    };

    /// <summary>Tabelle dense con righe alternate appena verdi.</summary>
    public static readonly InvoiceTheme TabellareVerde = Verde with
    {
        Id = "tabellare-verde",
        Name = "Tabellare verde",
        Layout = InvoiceLayout.Tabellare
    };

    /// <summary>Impaginazione stretta e senza colore: solo grigi e righe sottili.</summary>
    public static readonly InvoiceTheme CompattoEssenziale = new(
        "compatto-essenziale", "Compatto essenziale",
        Accent: Colors.Grey.Darken3,
        TableHeader: Colors.Grey.Lighten3,
        Muted: Colors.Grey.Darken1,
        Border: Colors.Grey.Lighten1,
        BorderLight: Colors.Grey.Lighten2,
        Layout: InvoiceLayout.Compatto);

    /// <summary>Versione compatta della tavolozza blu, per documenti lunghi.</summary>
    public static readonly InvoiceTheme CompattoBlu = BluIstituzionale with
    {
        Id = "compatto-blu",
        Name = "Compatto blu",
        Layout = InvoiceLayout.Compatto
    };

    /// <summary>Tutti i temi disponibili, nell'ordine in cui vanno mostrati.</summary>
    public static IReadOnlyList<InvoiceTheme> All { get; } =
    [
        Classico, BluIstituzionale, Verde, Antracite,
        FasciaBlu, FasciaAntracite,
        TabellareVerde, TabellareAntracite,
        CompattoEssenziale, CompattoBlu
    ];

    /// <summary>Tema predefinito quando l'utente non ne ha scelto uno.</summary>
    public static InvoiceTheme Default => Classico;

    /// <summary>
    /// Ritrova un tema dal suo identificatore salvato nelle impostazioni.
    /// Un id sconosciuto (o mancante) non e' un errore: si torna al Classico.
    /// </summary>
    public static InvoiceTheme FromId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return Default;
        }

        foreach (var theme in All)
        {
            if (string.Equals(theme.Id, id.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return theme;
            }
        }

        return Default;
    }
}
