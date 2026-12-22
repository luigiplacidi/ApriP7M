namespace ApriP7M.Core.Ui;

/// <summary>
/// Piccoli aiuti per le frasi con un numero. L'articolo dipende da come si
/// pronuncia il numero: "i 2 documenti", ma "gli 8 documenti" e "gli 11 documenti".
/// </summary>
public static class ItalianCountText
{
    /// <summary>"i" oppure "gli" davanti a un numero (plurale maschile).</summary>
    public static string DefiniteArticle(int count)
    {
        var digits = Math.Abs(count).ToString(System.Globalization.CultureInfo.InvariantCulture);

        // otto, ottanta, ottocento, ottomila...: tutti i numeri che iniziano per 8.
        // undici, undicimila, undici milioni: "11" seguito da gruppi di tre cifre.
        var startsWithVowelSound = digits[0] == '8'
            || (digits.StartsWith("11", StringComparison.Ordinal) && digits.Length % 3 == 2);
        return startsWithVowelSound ? "gli" : "i";
    }

    /// <summary>"gli 8 documenti", "i 2 documenti".</summary>
    public static string Plural(int count, string noun) => $"{DefiniteArticle(count)} {count} {noun}";
}
