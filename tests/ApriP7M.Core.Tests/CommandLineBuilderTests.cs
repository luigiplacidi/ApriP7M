using ApriP7M.Core.Launch;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Se la finestra di conversione si chiude mentre arrivano altri file dal tasto
/// destro, l'app li passa a un nuovo avvio: la riga di comando deve tornare
/// identica quando Windows (o CommandLineSplitter) la divide.
/// </summary>
public class CommandLineBuilderTests
{
    [Theory]
    [InlineData("--converti", "--converti")]
    [InlineData(@"C:\a\f.p7m", @"C:\a\f.p7m")]
    [InlineData(@"C:\Le mie fatture\f 1.xml", @"""C:\Le mie fatture\f 1.xml""")]
    [InlineData(@"C:\Nuova cartella\", @"""C:\Nuova cartella\\""")]
    // Senza spazi niente virgolette, e senza virgolette la barra finale non dà problemi.
    [InlineData(@"E:\", @"E:\")]
    [InlineData(@"C:\a\b c\", @"""C:\a\b c\\""")]
    [InlineData("", @"""""")]
    [InlineData(@"\\server\condivisa\a b.p7m", @"""\\server\condivisa\a b.p7m""")]
    public void Quote_FollowsWindowsRules(string argument, string expected)
        => Assert.Equal(expected, CommandLineBuilder.Quote(argument));

    [Fact]
    public void Build_JoinsWithSpaces()
        => Assert.Equal(@"--converti ""C:\a b\f.p7m"" C:\c.zip", CommandLineBuilder.Build(["--converti", @"C:\a b\f.p7m", @"C:\c.zip"]));

    [Fact]
    public void Build_ThenSplit_GivesBackTheSameArguments()
    {
        string[] args =
        [
            "--converti",
            @"C:\Users\Mario Rossi\Documenti\fattura n° 1.xml.p7m",
            @"C:\Nuova cartella\",
            @"E:\",
            @"\\server\condivisa\a.p7m",
            @"C:\strano\a""b",
            "",
            "con\ttab"
        ];

        // Il primo elemento di una riga di comando è il programma: lo si mette davanti.
        var split = CommandLineSplitter.Split(@"""C:\Apri P7M\ApriP7M.App.exe"" " + CommandLineBuilder.Build(args));

        Assert.Equal([@"C:\Apri P7M\ApriP7M.App.exe", .. args], split);
    }

    [Fact]
    public void Build_ThenParse_GivesTheConvertRequest()
    {
        var line = @"""C:\Apri P7M\ApriP7M.App.exe"" " + CommandLineBuilder.Build(["--converti", @"C:\Nuova cartella\", @"E:\", @"C:\x y\f.p7m"]);

        var r = ConvertRequestCollector.Parse(CommandLineSplitter.Split(line));

        Assert.True(r.IsConvert);
        Assert.Equal([@"C:\Nuova cartella\", @"E:\", @"C:\x y\f.p7m"], r.Paths);
    }
}
