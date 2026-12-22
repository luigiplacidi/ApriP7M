using ApriP7M.Core.Batch;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// La riga sotto "Converti" dice anche dove andranno i PDF, con il nome breve
/// della cartella, e se ci sarà l'elenco per Excel.
/// </summary>
public class BatchDestinationTextTests
{
    private const string Documents = @"C:\Users\Anna\Documents";

    [Fact]
    public void Folder_SaysItsShortName()
        => Assert.Equal("I PDF andranno in: Documenti › Apri P7M - PDF.",
            BatchDestinationText.Describe(OutputLocation.Folder, "Documenti › Apri P7M - PDF", withExcelList: false));

    [Fact]
    public void Folder_WithExcelList()
        => Assert.Equal("I PDF andranno in: Fatture, con l'elenco per Excel.",
            BatchDestinationText.Describe(OutputLocation.Folder, "Fatture", withExcelList: true));

    [Fact]
    public void NextToOriginals()
        => Assert.Equal("I PDF andranno accanto ai file originali.",
            BatchDestinationText.Describe(OutputLocation.NextToOriginals, null, withExcelList: false));

    [Fact]
    public void NextToOriginals_WithExcelList_IgnoresTheFolder()
        => Assert.Equal("I PDF andranno accanto ai file originali, con l'elenco per Excel.",
            BatchDestinationText.Describe(OutputLocation.NextToOriginals, "Fatture", withExcelList: true));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void FolderNotChosenYet_SaysNothing(string? folder)
        => Assert.Null(BatchDestinationText.Describe(OutputLocation.Folder, folder, withExcelList: true));

    [OnlyOnWindowsTheory]
    [InlineData(@"C:\Users\Anna\Documents\Apri P7M - PDF", "Documenti › Apri P7M - PDF")]
    [InlineData(@"C:\Users\Anna\Documents\Apri P7M - PDF\", "Documenti › Apri P7M - PDF")]
    [InlineData(@"c:\users\anna\documents\Studio\2026", "Documenti › Studio › 2026")]
    [InlineData(@"C:\Users\Anna\Documents", "Documenti")]
    [InlineData(@"C:\Users\Anna\Desktop\Fatture", "Fatture")]
    [InlineData(@"C:\Users\Anna\Documents2\Fatture", "Fatture")]
    [InlineData(@"E:\Fatture 2026\", "Fatture 2026")]
    [InlineData(@"E:\", @"E:\")]
    [InlineData(@"\\server\condivisa\pdf", "pdf")]
    public void ShortFolderName(string folder, string expected)
        => Assert.Equal(expected, BatchDestinationText.ShortFolderName(folder, Documents));

    [OnlyOnWindowsTheory]
    [InlineData(null)]
    [InlineData("")]
    public void ShortFolderName_WithoutDocuments_UsesTheLastName(string? documents)
        => Assert.Equal("Apri P7M - PDF", BatchDestinationText.ShortFolderName(@"C:\Users\Anna\Documents\Apri P7M - PDF", documents));
}
