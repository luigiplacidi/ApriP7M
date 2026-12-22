using System.Text;

namespace ApriP7M.Core.Launch;

/// <summary>
/// Divide una riga di comando di Windows in argomenti con le regole di
/// CommandLineToArgvW (le stesse con cui .NET riempie
/// Environment.GetCommandLineArgs). Serve per gli avvii rediretti alla finestra
/// già aperta: lì arriva solo il testo grezzo, e un percorso con spazi tra
/// virgolette deve restare un argomento solo.
/// </summary>
/// <remarks>
/// Regole:
/// <list type="bullet">
/// <item>spazi e tabulazioni separano gli argomenti, tranne tra virgolette;</item>
/// <item>2n barre rovesciate prima di una virgoletta diventano n barre e la
/// virgoletta apre o chiude il tratto tra virgolette; 2n+1 barre diventano n
/// barre e una virgoletta vera; barre non seguite da virgoletta restano come
/// sono (i percorsi di rete "\\server" non cambiano);</item>
/// <item>il primo argomento si legge come il nome del programma: se inizia con
/// una virgoletta arriva fino alla virgoletta successiva, senza regole per le
/// barre;</item>
/// <item>"" dentro un tratto tra virgolette è una virgoletta vera (regola del
/// runtime C; nei percorsi di Windows le virgolette non possono comparire).</item>
/// </list>
/// </remarks>
public static class CommandLineSplitter
{
    public static IReadOnlyList<string> Split(string? commandLine)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(commandLine))
        {
            return result;
        }

        var text = commandLine;
        var i = SkipWhitespace(text, 0);
        if (i >= text.Length)
        {
            return result;
        }

        // Primo argomento: il nome del programma.
        if (text[i] == '"')
        {
            var close = text.IndexOf('"', i + 1);
            var end = close < 0 ? text.Length : close;
            result.Add(text[(i + 1)..end]);
            i = close < 0 ? text.Length : close + 1;
        }
        else
        {
            var start = i;
            while (i < text.Length && !IsWhitespace(text[i]))
            {
                i++;
            }

            result.Add(text[start..i]);
        }

        // Argomenti successivi.
        var current = new StringBuilder();
        while (true)
        {
            i = SkipWhitespace(text, i);
            if (i >= text.Length)
            {
                break;
            }

            current.Clear();
            var inQuotes = false;
            while (i < text.Length && (inQuotes || !IsWhitespace(text[i])))
            {
                var c = text[i];
                if (c == '\\')
                {
                    var backslashes = 0;
                    while (i < text.Length && text[i] == '\\')
                    {
                        backslashes++;
                        i++;
                    }

                    if (i < text.Length && text[i] == '"')
                    {
                        current.Append('\\', backslashes / 2);
                        if (backslashes % 2 == 1)
                        {
                            current.Append('"');
                            i++;
                        }

                        // Con un numero pari la virgoletta resta da leggere:
                        // apre o chiude il tratto al giro successivo.
                    }
                    else
                    {
                        current.Append('\\', backslashes);
                    }
                }
                else if (c == '"')
                {
                    if (inQuotes && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        current.Append('"');
                        i += 2;
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                        i++;
                    }
                }
                else
                {
                    current.Append(c);
                    i++;
                }
            }

            result.Add(current.ToString());
        }

        return result;
    }

    private static int SkipWhitespace(string text, int i)
    {
        while (i < text.Length && IsWhitespace(text[i]))
        {
            i++;
        }

        return i;
    }

    private static bool IsWhitespace(char c) => c is ' ' or '\t';
}
