using System.Text;

namespace ApriP7M.Core.Launch;

/// <summary>
/// Il contrario di <see cref="CommandLineSplitter"/>: scrive una riga di
/// comando che Windows (CommandLineToArgvW) divide di nuovo negli stessi
/// argomenti. Serve quando la finestra di conversione si chiude mentre arrivano
/// altri file dal tasto destro: l'app li passa a un nuovo avvio invece di
/// perderli.
/// </summary>
public static class CommandLineBuilder
{
    /// <summary>Argomenti (senza il programma) separati da uno spazio, ognuno tra virgolette se serve.</summary>
    public static string Build(IEnumerable<string> arguments)
        => string.Join(" ", arguments.Select(Quote));

    /// <summary>
    /// Un argomento così com'è se non ha spazi né virgolette; altrimenti tra
    /// virgolette, raddoppiando le barre rovesciate che precedono una
    /// virgoletta o la virgoletta di chiusura (così "E:\" resta "E:\").
    /// </summary>
    public static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0)
        {
            return argument;
        }

        var text = new StringBuilder(argument.Length + 2);
        text.Append('"');

        var i = 0;
        while (true)
        {
            var backslashes = 0;
            while (i < argument.Length && argument[i] == '\\')
            {
                backslashes++;
                i++;
            }

            if (i == argument.Length)
            {
                // Prima della virgoletta di chiusura le barre si raddoppiano.
                text.Append('\\', backslashes * 2);
                break;
            }

            if (argument[i] == '"')
            {
                // Barre raddoppiate più una che rende vera la virgoletta.
                text.Append('\\', backslashes * 2 + 1);
                text.Append('"');
            }
            else
            {
                text.Append('\\', backslashes);
                text.Append(argument[i]);
            }

            i++;
        }

        text.Append('"');
        return text.ToString();
    }
}
