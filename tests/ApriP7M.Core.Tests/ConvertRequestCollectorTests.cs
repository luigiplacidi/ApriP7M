using System.Diagnostics.CodeAnalysis;
using ApriP7M.Core.Launch;
using Xunit;

namespace ApriP7M.Core.Tests;

public class ConvertRequestCollectorTests
{
    [Fact] public void Parse_NoArgs_IsNormalStart() => Assert.Equal(new LaunchRequest(false, []), ConvertRequestCollector.Parse([]), LaunchRequestComparer.Instance);
    [Fact] public void Parse_SingleFile_IsOpen() { var r = ConvertRequestCollector.Parse([@"C:\a\f.p7m"]); Assert.False(r.IsConvert); Assert.Equal([@"C:\a\f.p7m"], r.Paths); }
    [Fact] public void Parse_ConvertWithManyPaths() { var r = ConvertRequestCollector.Parse(["--converti", @"C:\a\1.p7m", @"C:\a\cartella"]); Assert.True(r.IsConvert); Assert.Equal(2, r.Paths.Count); }
    [Fact] public void Parse_ConvertSwitchIsCaseInsensitive_AndIgnoresEmpty() { var r = ConvertRequestCollector.Parse(["--CONVERTI", "", @"C:\x.zip"]); Assert.True(r.IsConvert); Assert.Equal([@"C:\x.zip"], r.Paths); }
    [Fact] public void Merge_ThirtyFilesFromThirtyLaunches_IsOneListWithoutDuplicates() {
        IReadOnlyList<string> list = [];
        for (int i = 0; i < 30; i++) list = ConvertRequestCollector.Merge(list, [$@"C:\cartella\f{i}.p7m", @"C:\cartella\f0.p7m"]);
        Assert.Equal(30, list.Count); }

    [Fact]
    public void Parse_NormalOpen_KeepsOnlyTheFirstPath_SkippingBlanks()
    {
        var r = ConvertRequestCollector.Parse(["  ", @"C:\a\f.p7m", @"C:\a\g.p7m"]);

        Assert.False(r.IsConvert);
        Assert.Equal([@"C:\a\f.p7m"], r.Paths);
    }

    [Fact]
    public void Parse_IgnoresWhatComesBeforeTheSwitch()
    {
        // Nel testo grezzo di un'attivazione rediretta può esserci anche il
        // percorso del programma: non è un file da convertire.
        var r = ConvertRequestCollector.Parse([@"C:\Programmi\Apri P7M\ApriP7M.App.exe", "--converti", @"C:\a\1.p7m"]);

        Assert.True(r.IsConvert);
        Assert.Equal([@"C:\a\1.p7m"], r.Paths);
    }

    [Fact]
    public void Parse_SwitchAlone_IsConvertWithNoPaths()
    {
        var r = ConvertRequestCollector.Parse(["--converti"]);

        Assert.True(r.IsConvert);
        Assert.Empty(r.Paths);
    }

    [Fact]
    public void Parse_RepeatedSwitch_IsNotAPath()
    {
        var r = ConvertRequestCollector.Parse(["--converti", @"C:\a\1.p7m", "--converti", @"C:\a\2.p7m"]);

        Assert.Equal([@"C:\a\1.p7m", @"C:\a\2.p7m"], r.Paths);
    }

    [Theory]
    // Esplora file passa una cartella con la barra finale ("%1" → "C:\cartella\"):
    // per le regole di Windows \" è una virgoletta vera, e il percorso arriva come C:\cartella".
    [InlineData("C:\\Users\\mario\\prova-batch\"", "C:\\Users\\mario\\prova-batch\\")]
    [InlineData("E:\"", "E:\\")]
    public void Parse_TrailingQuote_IsTheBackslashOfAFolder(string received, string expected)
    {
        var convert = ConvertRequestCollector.Parse(["--converti", received]);
        var open = ConvertRequestCollector.Parse([received]);

        Assert.Equal([expected], convert.Paths);
        Assert.Equal([expected], open.Paths);
    }

    [Theory]
    [InlineData(@"--converti ""C:\Users\mario\prova-batch\""", @"C:\Users\mario\prova-batch\")]
    [InlineData(@"""C:\Apri P7M\ApriP7M.App.exe"" --converti ""E:\""", @"E:\")]
    public void SplitThenParse_FolderWithTrailingBackslash_IsKept(string commandLine, string expected)
    {
        var r = ConvertRequestCollector.Parse(CommandLineSplitter.Split(commandLine));

        Assert.True(r.IsConvert);
        Assert.Equal([expected], r.Paths);
    }

    [OnlyOnWindowsFact]
    public void Merge_KeepsTheOrderOfArrival()
    {
        var list = ConvertRequestCollector.Merge([@"C:\b\2.p7m"], [@"C:\a\1.p7m", @"C:\c\3.zip"]);

        Assert.Equal([@"C:\b\2.p7m", @"C:\a\1.p7m", @"C:\c\3.zip"], list);
    }

    [OnlyOnWindowsFact]
    public void Merge_SamePathWrittenDifferently_IsOneItem()
    {
        // Maiuscole, "..", barre in avanti o finali: per Windows è lo stesso file/cartella.
        var list = ConvertRequestCollector.Merge(
            [@"C:\Cartella\F.p7m", @"C:\Cartella\Sotto"],
            [@"c:\cartella\f.P7M", @"C:\Cartella\x\..\F.p7m", "C:/Cartella/F.p7m", @"C:\Cartella\Sotto\"]);

        Assert.Equal([@"C:\Cartella\F.p7m", @"C:\Cartella\Sotto"], list);
    }

    [OnlyOnWindowsFact]
    public void Merge_IgnoresBlankAndInvalidPaths()
    {
        var list = ConvertRequestCollector.Merge([], ["", "   ", "C:\\a\0b.p7m", @"C:\a\ok.p7m"]);

        Assert.Equal([@"C:\a\ok.p7m"], list);
    }

    [OnlyOnWindowsFact]
    public void Merge_DriveRootKeepsItsBackslash()
    {
        var list = ConvertRequestCollector.Merge([], [@"D:\", "D:/"]);

        Assert.Equal([@"D:\"], list);
    }
}

/// <summary>Due richieste sono uguali se dicono la stessa cosa (stesso tipo, stessi percorsi nello stesso ordine).</summary>
internal sealed class LaunchRequestComparer : IEqualityComparer<LaunchRequest>
{
    public static readonly LaunchRequestComparer Instance = new();

    public bool Equals(LaunchRequest? x, LaunchRequest? y)
        => ReferenceEquals(x, y)
           || x is not null && y is not null && x.IsConvert == y.IsConvert && x.Paths.SequenceEqual(y.Paths, StringComparer.Ordinal);

    public int GetHashCode([DisallowNull] LaunchRequest obj) => HashCode.Combine(obj.IsConvert, obj.Paths.Count);
}
