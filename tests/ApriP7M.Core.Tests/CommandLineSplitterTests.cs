using ApriP7M.Core.Launch;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Il testo grezzo di un avvio rediretto (ILaunchActivatedEventArgs.Arguments)
/// va diviso come fa Windows (CommandLineToArgvW), altrimenti un percorso con
/// spazi diventerebbe due "file" inesistenti.
/// </summary>
public class CommandLineSplitterTests
{
    [Fact]
    public void Empty_IsNoArguments()
    {
        Assert.Empty(CommandLineSplitter.Split(""));
        Assert.Empty(CommandLineSplitter.Split("   \t "));
        Assert.Empty(CommandLineSplitter.Split(null));
    }

    [Fact]
    public void QuotedPathWithSpaces_IsOneArgument()
    {
        var args = CommandLineSplitter.Split(@"--converti ""C:\Users\Mario Rossi\Documenti\fattura 1.xml.p7m""");

        Assert.Equal(["--converti", @"C:\Users\Mario Rossi\Documenti\fattura 1.xml.p7m"], args);
    }

    [Fact]
    public void QuotedProgramPathFirst_IsKeptWhole()
    {
        var args = CommandLineSplitter.Split(@"""C:\Users\mario\AppData\Local\Programs\Apri P7M\ApriP7M.App.exe"" --converti ""D:\Scansioni 2026\atto.pdf.p7m""");

        Assert.Equal(
            [@"C:\Users\mario\AppData\Local\Programs\Apri P7M\ApriP7M.App.exe", "--converti", @"D:\Scansioni 2026\atto.pdf.p7m"],
            args);
    }

    [Fact]
    public void BackslashesNotBeforeAQuote_AreLiteral()
    {
        var args = CommandLineSplitter.Split(@"--converti \\server\condivisa\a.p7m C:\a\b");

        Assert.Equal(["--converti", @"\\server\condivisa\a.p7m", @"C:\a\b"], args);
    }

    [Fact]
    public void SpacesAndTabsBetweenArguments_AreSeparators()
    {
        var args = CommandLineSplitter.Split("--converti  \t \"C:\\a b\\c.zip\"   ");

        Assert.Equal(["--converti", @"C:\a b\c.zip"], args);
    }

    [Fact]
    public void EmptyQuotedArgument_IsKeptAsEmpty()
    {
        // Come CommandLineToArgvW: "" è un argomento vuoto (poi lo scarta Parse).
        var args = CommandLineSplitter.Split(@"--converti """" C:\x.zip");

        Assert.Equal(["--converti", "", @"C:\x.zip"], args);
    }

    [Theory]
    // 2n barre + virgoletta → n barre, la virgoletta apre/chiude.
    [InlineData(@"a ""b\\"" c", new[] { "a", @"b\", "c" })]
    // 2n+1 barre + virgoletta → n barre e una virgoletta vera.
    [InlineData(@"a b\""c d", new[] { "a", @"b""c", "d" })]
    [InlineData(@"a ""b\\\""c"" d", new[] { "a", @"b\""c", "d" })]
    // Virgolette in mezzo a una parola: uniscono, non separano.
    [InlineData(@"a ""C:\Nuova cartella""\f.p7m", new[] { "a", @"C:\Nuova cartella\f.p7m" })]
    // Una barra seguita da virgoletta la rende vera: \" non apre un tratto tra virgolette.
    [InlineData(@"a C:\""Nuova b", new[] { "a", @"C:""Nuova", "b" })]
    public void BackslashAndQuoteRules_FollowWindows(string commandLine, string[] expected)
        => Assert.Equal(expected, CommandLineSplitter.Split(commandLine));

    [Fact]
    public void FirstArgument_IsReadLikeAProgramName()
    {
        // Per il primo elemento (il programma) Windows non tratta \" come
        // virgoletta: si chiude alla prima virgoletta.
        var args = CommandLineSplitter.Split(@"""C:\cartella\"" --converti x");

        Assert.Equal([@"C:\cartella\", "--converti", "x"], args);
    }

    [Fact]
    public void SplitThenParse_GivesTheConvertRequest()
    {
        var r = ConvertRequestCollector.Parse(CommandLineSplitter.Split(@"""C:\Apri P7M\ApriP7M.App.exe"" --converti ""C:\Mie fatture\f 1.xml"""));

        Assert.True(r.IsConvert);
        Assert.Equal([@"C:\Mie fatture\f 1.xml"], r.Paths);
    }
}
