using ApriP7M.Core.Diagnostics;
using Xunit;

namespace ApriP7M.Core.Tests;

public class CrashReportTests
{
    private static readonly DateTime When = new(2026, 10, 15, 9, 30, 0, DateTimeKind.Utc);

    private static Exception Thrown(Func<Exception> make)
    {
        try
        {
            throw make();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    [Fact]
    public void Format_HasVersionTypeAndHResult()
    {
        var ex = Thrown(() => new InvalidOperationException("stato non valido"));
        var text = CrashReport.Format(ex, "UI", "1.1.0", "10.0.26100", When);

        Assert.Contains("Apri P7M 1.1.0", text);
        Assert.Contains("Windows 10.0.26100", text);
        Assert.Contains("origine: UI", text);
        Assert.Contains("InvalidOperationException (0x80131509)", text);
        Assert.Contains("stato non valido", text);
        Assert.Contains("at ", text);
    }

    [Fact]
    public void Format_RemovesPathsFromMessageAndStack()
    {
        var ex = Thrown(() => new IOException(@"Impossibile leggere C:\Users\Mario Rossi\Desktop\fattura.xml"));
        var text = CrashReport.Format(ex, "UI", "1.1.0", "10.0.26100", When);

        Assert.DoesNotContain("Mario Rossi", text);
        Assert.DoesNotContain("fattura.xml", text);
        Assert.DoesNotContain(@"C:\", text);
    }

    [Fact]
    public void Format_IncludesInnerExceptionAndCapsStack()
    {
        var ex = Thrown(() => new InvalidOperationException("esterna", new FormatException("interna")));
        var text = CrashReport.Format(ex, "AppDomain", "1.1.0", "10.0.26100", When);

        Assert.Contains("causa: FormatException", text);
        Assert.Contains("interna", text);
        Assert.True(text.Split('\n').Count(l => l.TrimStart().StartsWith("at ")) <= CrashReport.MaxStackLines * 2);
    }

    [Fact]
    public void Format_NullException_StillUseful()
    {
        var text = CrashReport.Format(null, "AppDomain", "1.1.0", "10.0.26100", When);
        Assert.Contains("eccezione sconosciuta", text);
    }

    [Fact]
    public void FormatUncleanExit_SaysNoDetails()
    {
        var text = CrashReport.FormatUncleanExit("1.1.0", "10.0.26100", When);
        Assert.Contains("senza passare dalla chiusura normale", text);
        Assert.Contains("Apri P7M 1.1.0", text);
    }

    [Fact]
    public void FormatUncleanExit_WithoutRecentLog_OmitsTheSection()
    {
        var text = CrashReport.FormatUncleanExit("1.1.0", "10.0.26100", When);
        Assert.DoesNotContain("Ultimi errori registrati", text);
    }

    [Fact]
    public void FormatUncleanExit_WithRecentLog_IncludesIt()
    {
        var text = CrashReport.FormatUncleanExit("1.1.0", "10.0.26100", When, "riga uno\nriga due");
        Assert.Contains("Ultimi errori registrati:\nriga uno\nriga due", text);
    }
}
