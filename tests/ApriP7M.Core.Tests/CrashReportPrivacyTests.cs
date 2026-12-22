using ApriP7M.Core.Diagnostics;
using ApriP7M.Core.Privacy;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Il rapporto di crash e il registro degli errori non devono contenere nomi di
/// file, cartelle, nomi utente né valori letti dal documento (audit privacy I1).
/// </summary>
public class CrashReportPrivacyTests
{
    private static readonly DateTime When = new(2026, 10, 15, 9, 30, 0, DateTimeKind.Utc);

    [Theory]
    // Apostrofo nel nome utente: il pezzo dopo l'apostrofo restava.
    [InlineData(@"Could not find file 'C:\Users\D'Angelo\Documenti\fattura.xml'.", "Angelo", "Documenti", "fattura")]
    // Barre dritte e spazio nel nome utente: il cognome restava.
    [InlineData("Accesso negato a C:/Users/Mario Rossi/Desktop/x.pdf", "Mario", "Rossi", "Desktop")]
    [InlineData(@"Percorso \\server\condivisa\Contabilità\a.docx non raggiungibile", "server", "condivisa", "Contabilità")]
    // Estensioni fuori dall'elenco storico.
    [InlineData("Errore su fattura_cliente_Bianchi.docx", "Bianchi")]
    [InlineData("Errore su bilancio Verdi.odt", "Verdi")]
    [InlineData("Errore su posta_Neri.eml", "Neri")]
    // File con marca temporale e firme separate (2.0).
    [InlineData("Errore su contratto Rossi.tsd", "Rossi", "contratto")]
    [InlineData("Errore su atto_Bianchi.m7m", "Bianchi")]
    [InlineData("Errore su firma Verdi.p7s", "Verdi")]
    [InlineData("Errore su ATTO_NERI.TSD", "NERI")]
    // I messaggi .NET riportano il valore tra apici: una P.IVA, un nome...
    [InlineData("The input string 'IT01234567890' was not in a correct format.", "IT01234567890")]
    [InlineData("The given key \"Rossi Mario\" was not present in the dictionary.", "Rossi")]
    // Valore tra apici con un apostrofo dentro: spariva solo in parte.
    [InlineData("The input string 'D'Angelo' was not in a correct format.", "Angelo")]
    [InlineData("Cliente 'Dell'Orto SRL' non trovato", "Orto", "Dell", "SRL")]
    [InlineData("Valori 'D'Angelo' e 'Rossi' non validi", "Angelo", "Rossi")]
    // Cartelle con variabili d'ambiente non espanse.
    [InlineData(@"Accesso negato a %TEMP%\ApriP7M\anteprima-ab12\documento.pdf", "anteprima", "ApriP7M")]
    [InlineData(@"Accesso negato a %LOCALAPPDATA%\Apri P7M\crash.log", "Apri P7M", "crash")]
    [InlineData(@"Non posso scrivere in Studio Bianchi\fatture", "Bianchi")]
    // Indirizzi di posta.
    [InlineData("Indirizzo non valido: mario.rossi@studio-bianchi.it", "rossi", "bianchi")]
    public void Redact_RemovesNamesPathsAndValues(string input, params string[] forbidden)
    {
        var redacted = SafeLogger.Redact(input);

        foreach (var word in forbidden)
        {
            Assert.DoesNotContain(word, redacted, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Redact_KeepsTheTechnicalPartOfDotNetMessages()
    {
        var redacted = SafeLogger.Redact("The input string 'IT01234567890' was not in a correct format.");

        Assert.Contains("was not in a correct format", redacted);
    }

    [Fact]
    public void Redact_KeepsItalianApostrophesInOurOwnMessages()
    {
        // "l'app" e "dell'archivio" non sono valori tra apici: il testo resta leggibile.
        const string text = "Non riesco a leggere l'intestazione dell'archivio";

        Assert.Equal(text, SafeLogger.Redact(text));
    }

    [Fact]
    public void Redact_QuotedValueWithApostrophe_KeepsTheItalianAroundIt()
    {
        var redacted = SafeLogger.Redact("Non trovo l'azienda 'Dell'Orto SRL' nell'archivio dell'utente");

        Assert.Equal("Non trovo l'azienda '<valore>' nell'archivio dell'utente", redacted);
    }

    [Theory]
    [InlineData(@"Could not find file 'C:\Users\D'Angelo\Documenti\fattura.xml'.")]
    [InlineData("Cliente 'Dell'Orto SRL' non trovato")]
    [InlineData("The input string 'IT01234567890' was not in a correct format.")]
    [InlineData("Errore su bilancio Verdi.odt e C:/Users/Mario Rossi/x.pdf")]
    public void Redact_IsIdempotent(string input)
    {
        // SafeLogger lo applica due volte (Error → Write): il secondo passaggio non deve cambiare nulla.
        var once = SafeLogger.Redact(input);

        Assert.Equal(once, SafeLogger.Redact(once));
    }

    [Fact]
    public void Format_RemovesQuotedValuesFromMessageAndInnerMessage()
    {
        var ex = new InvalidOperationException(
            "esterna 'Rossi Mario'",
            new FormatException("The input string 'IT01234567890' was not in a correct format."));
        var text = CrashReport.Format(ex, "AppDomain", "1.1.0", "10.0.26100", When);

        Assert.DoesNotContain("IT01234567890", text);
        Assert.DoesNotContain("Rossi", text);
        Assert.Contains("FormatException (0x", text);
    }

    [Fact]
    public void RedactFrame_KeepsMethodAndLineButDropsSourcePath()
    {
        var frame = CrashReport.RedactFrame(@"at ApriP7M.Core.Pdf.Renderer.Build(String name) in C:\Users\Mario Rossi\src\Renderer.cs:line 42");

        Assert.Equal("at ApriP7M.Core.Pdf.Renderer.Build(String name) :line 42", frame);
    }

    [Fact]
    public void RedactFrame_WithoutSourcePath_IsUnchanged()
    {
        const string frame = "at ApriP7M.Core.Xml.Parser.Parse()";

        Assert.Equal(frame, CrashReport.RedactFrame(frame));
    }

    [Fact]
    public void FormatLogLine_HasTypeMessageAndFrame_WithoutPersonalData()
    {
        Exception ex;
        try
        {
            throw new FormatException("The input string 'IT01234567890' was not in a correct format.");
        }
        catch (Exception caught)
        {
            ex = caught;
        }

        var line = CrashReport.FormatLogLine("UI", ex, When);

        Assert.StartsWith("2026-10-15 09:30Z [UI] FormatException:", line);
        Assert.DoesNotContain("IT01234567890", line);
        Assert.Contains("ApriP7M.Core.Tests", line);
        Assert.DoesNotContain('\n', line);
    }

    [Fact]
    public void SanitizeLogLine_CleansLinesWrittenByOlderVersions()
    {
        var line = @"2026-10-14 08:00Z [UI] IOException: Could not find file 'C:\Users\D'Angelo\fattura.xml'. | at Foo.Bar() in C:\Users\D'Angelo\src\Foo.cs:line 7";

        var clean = CrashReport.SanitizeLogLine(line);

        Assert.DoesNotContain("Angelo", clean);
        Assert.DoesNotContain("fattura", clean);
        Assert.Contains("IOException", clean);
        Assert.Contains("at Foo.Bar()", clean);
    }

    [Fact]
    public void FormatUncleanExit_CleansRecentLogLines()
    {
        var recent = "2026-10-14 08:00Z [Task] FormatException: The input string 'IT01234567890' was not in a correct format.";

        var text = CrashReport.FormatUncleanExit("1.1.0", "10.0.26100", When, recent);

        Assert.Contains("Ultimi errori registrati", text);
        Assert.DoesNotContain("IT01234567890", text);
        Assert.Contains("FormatException", text);
    }
}
