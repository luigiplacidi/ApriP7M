using ApriP7M.Core.Launch;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// "Apri la cartella" dopo un salvataggio: Esplora file si apre con il file
/// selezionato. Il percorso va sempre tra virgolette e nessun testo può
/// uscirne per diventare un altro argomento.
/// </summary>
public class ExplorerSelectTests
{
    [OnlyOnWindowsTheory]
    [InlineData(@"C:\Users\Anna\Documents\fattura.pdf")]
    [InlineData(@"C:\Users\Anna\Documenti con spazi\Fattura n. 3 (copia).pdf")]
    [InlineData(@"\\server\condivisa\fattura & ricevuta.pdf")]
    [InlineData(@"E:\perché è così; ok.xml")]
    public void FullPath_IsQuoted(string path)
        => Assert.Equal($"/select,\"{path}\"", ExplorerSelect.Arguments(path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("fattura.pdf")]
    [InlineData(@"cartella\fattura.pdf")]
    [InlineData(@"C:fattura.pdf")]
    [InlineData(@"\fattura.pdf")]
    public void PathThatIsNotComplete_GivesNothing(string? path)
        => Assert.Null(ExplorerSelect.Arguments(path));

    [Theory]
    [InlineData("C:\\a\" /e,\"C:\\Windows")]
    [InlineData("C:\\a\nb.pdf")]
    [InlineData("C:\\a\tb.pdf")]
    [InlineData("C:\\a\0b.pdf")]
    public void QuotesOrControlCharacters_GiveNothing(string path)
        => Assert.Null(ExplorerSelect.Arguments(path));

    [Theory]
    [InlineData(@"C:\Users\Anna\Documents\")]
    [InlineData(@"E:\")]
    public void FolderEndingWithABackslash_GivesNothing(string path)
        => Assert.Null(ExplorerSelect.Arguments(path));
}
