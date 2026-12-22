using ApriP7M.Core.Ui;
using Xunit;

namespace ApriP7M.Core.Tests;

public class DocumentSetPositionTests
{
    [Fact]
    public void SingleDocumentIsNotShown()
        => Assert.False(new DocumentSetPosition(0, 1).IsMultiple);

    [Fact]
    public void LabelNamesPositionAndArchive()
        => Assert.Equal(
            "Documento 1 di 3 dall'archivio fatture.zip",
            new DocumentSetPosition(0, 3).Label("fatture.zip"));

    [Fact]
    public void LabelWithoutArchiveNameOmitsIt()
        => Assert.Equal("Documento 2 di 3", new DocumentSetPosition(1, 3).Label(null));

    [Fact]
    public void FirstHasNoPreviousLastHasNoNext()
    {
        var first = new DocumentSetPosition(0, 3);
        var last = new DocumentSetPosition(2, 3);
        Assert.False(first.HasPrevious);
        Assert.True(first.HasNext);
        Assert.True(last.HasPrevious);
        Assert.False(last.HasNext);
    }

    [Fact]
    public void OutOfRangeIndexIsClamped()
    {
        Assert.Equal(2, new DocumentSetPosition(9, 3).Index);
        Assert.Equal(0, new DocumentSetPosition(-4, 3).Index);
    }

    [Fact]
    public void EmptySetIsNotMultiple()
        => Assert.False(new DocumentSetPosition(0, 0).IsMultiple);
}
