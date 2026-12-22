using ApriP7M.Core.Batch;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Dove finiscono i risultati di "Converti tanti documenti": nella cartella
/// scelta (come sempre) oppure accanto a ogni file di partenza; i documenti
/// di uno ZIP in una cartella nuova accanto allo ZIP.
/// </summary>
public class OutputPlacementTests
{
    [OnlyOnWindowsFact]
    public void NextToOriginals_PlainFile_GoesInItsFolder() =>
        Assert.Equal(@"C:\Clienti\Rossi", OutputPlacement.FolderFor(OutputLocation.NextToOriginals, @"C:\Doc\Apri P7M - PDF", @"C:\Clienti\Rossi\contratto.pdf.p7m", false));

    [OnlyOnWindowsFact]
    public void NextToOriginals_FromZip_GoesInZipNamedFolder() =>
        Assert.Equal(@"C:\Download\fatture - documenti", OutputPlacement.FolderFor(OutputLocation.NextToOriginals, @"C:\X", @"C:\Download\fatture.zip", true));

    [Fact]
    public void Folder_AlwaysDestination() =>
        Assert.Equal(@"C:\X", OutputPlacement.FolderFor(OutputLocation.Folder, @"C:\X", @"C:\Clienti\a.p7m", false));

    [Fact]
    public void Folder_FromZip_AlsoDestination() =>
        Assert.Equal(@"C:\X", OutputPlacement.FolderFor(OutputLocation.Folder, @"C:\X", @"C:\Download\fatture.zip", true));

    [OnlyOnWindowsFact]
    public void NextToOriginals_SignedZip_FolderNameWithoutExtensions() =>
        // "fatture.zip.p7m" non deve dare "fatture.zip - documenti".
        Assert.Equal(@"C:\Download\fatture - documenti", OutputPlacement.FolderFor(OutputLocation.NextToOriginals, @"C:\X", @"C:\Download\fatture.zip.p7m", true));

    [OnlyOnWindowsFact]
    public void NextToOriginals_ZipWithoutName_UsesFallbackName() =>
        Assert.Equal(@"C:\Download\archivio - documenti", OutputPlacement.FolderFor(OutputLocation.NextToOriginals, @"C:\X", @"C:\Download\.zip", true));

    // --- Dove si apre "Apri la cartella dei PDF" (e va l'elenco per Excel) ---

    private static BatchConversionResult Converted(params (string Source, string Output)[] items)
        => new() { Items = [.. items.Select(i => BatchItemResult.Converted(i.Source, i.Output, null, null))] };

    private static readonly Func<string, bool> NoFolders = _ => false;

    [Fact]
    public void ResultsFolder_InAFolder_IsTheDestination() =>
        Assert.Equal(@"C:\X", OutputPlacement.ResultsFolder(OutputLocation.Folder, @"C:\X", @"C:\In",
            [@"C:\In\a.xml"], Converted((@"C:\In\a.xml", @"C:\X\a.pdf")), NoFolders));

    [Fact]
    public void ResultsFolder_NextTo_ChosenFolder_IsThatFolder() =>
        Assert.Equal(@"C:\In", OutputPlacement.ResultsFolder(OutputLocation.NextToOriginals, @"C:\X", @"C:\In",
            [@"C:\In\a.xml", @"C:\In\fatture.zip"], Converted((@"C:\In\fatture.zip", @"C:\In\fatture - documenti\a.pdf")), NoFolders));

    [OnlyOnWindowsFact]
    public void ResultsFolder_NextTo_SingleZip_IsTheDocumentsFolderNextToIt() =>
        Assert.Equal(@"C:\Download\fatture - documenti", OutputPlacement.ResultsFolder(OutputLocation.NextToOriginals, @"C:\X", null,
            [@"C:\Download\fatture.zip"], Converted((@"C:\Download\fatture.zip", @"C:\Download\fatture - documenti\a.pdf")), NoFolders));

    [OnlyOnWindowsFact]
    public void ResultsFolder_NextTo_SingleZipAllAlreadyDone_FolderFromBefore() =>
        Assert.Equal(@"C:\Download\fatture - documenti", OutputPlacement.ResultsFolder(OutputLocation.NextToOriginals, @"C:\X", null,
            [@"C:\Download\fatture.zip"], new BatchConversionResult { Items = [] },
            folder => folder == @"C:\Download\fatture - documenti"));

    [OnlyOnWindowsFact]
    public void ResultsFolder_NextTo_SingleZipNothingWritten_NoFolder_IsTheZipFolder() =>
        Assert.Equal(@"C:\Download", OutputPlacement.ResultsFolder(OutputLocation.NextToOriginals, @"C:\X", null,
            [@"C:\Download\fatture.zip"], new BatchConversionResult { Items = [] }, NoFolders));

    [OnlyOnWindowsFact]
    public void ResultsFolder_NextTo_SingleSignedFile_IsItsFolder() =>
        Assert.Equal(@"C:\Clienti", OutputPlacement.ResultsFolder(OutputLocation.NextToOriginals, @"C:\X", null,
            [@"C:\Clienti\contratto.pdf.p7m"], Converted((@"C:\Clienti\contratto.pdf.p7m", @"C:\Clienti\contratto.pdf")),
            _ => true));

    [OnlyOnWindowsFact]
    public void ResultsFolder_NextTo_ManyFiles_IsTheFolderOfTheFirst() =>
        Assert.Equal(@"C:\Download", OutputPlacement.ResultsFolder(OutputLocation.NextToOriginals, @"C:\X", null,
            [@"C:\Download\fatture.zip", @"C:\Download\b.xml"],
            Converted((@"C:\Download\fatture.zip", @"C:\Download\fatture - documenti\a.pdf")), NoFolders));
}
