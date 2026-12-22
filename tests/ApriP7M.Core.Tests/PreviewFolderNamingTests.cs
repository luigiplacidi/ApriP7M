using ApriP7M.Core.Privacy;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Le cartelle temporanee dell'anteprima portano l'identificativo del processo
/// che le ha create: una seconda copia dell'app non cancella quelle della prima.
/// </summary>
public class PreviewFolderNamingTests
{
    private static readonly DateTime Now = new(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid SomeGuid = Guid.Parse("0123456789abcdef0123456789abcdef");

    [Fact]
    public void NewName_HasPrefixPidAndGuid()
        => Assert.Equal("anteprima-4321-0123456789abcdef0123456789abcdef", PreviewFolderNaming.NewName(4321, SomeGuid));

    [Fact]
    public void FolderOfAnotherLiveProcess_IsKept()
    {
        var name = PreviewFolderNaming.NewName(4321, SomeGuid);

        Assert.False(PreviewFolderNaming.ShouldDelete(name, 999, _ => true, Now.AddMinutes(-5), Now, Started(Now.AddHours(-1))));
    }

    [Fact]
    public void FolderOfADeadProcess_IsDeleted()
    {
        var name = PreviewFolderNaming.NewName(4321, SomeGuid);

        Assert.True(PreviewFolderNaming.ShouldDelete(name, 999, _ => false, Now.AddMinutes(-5), Now));
    }

    [Fact]
    public void FolderOfThisProcess_IsKept()
    {
        var name = PreviewFolderNaming.NewName(999, SomeGuid);

        Assert.False(PreviewFolderNaming.ShouldDelete(name, 999, _ => false, Now.AddDays(-3), Now));
    }

    private static Func<int, DateTime?> Started(DateTime? when) => _ => when;

    [Fact]
    public void OldFolderOfALiveProcess_IsKept_WhenTheProcessStartedBeforeIt()
    {
        // Una copia aperta da tre giorni, con la sua cartella ancora in uso: non si tocca.
        var name = PreviewFolderNaming.NewName(4321, SomeGuid);

        Assert.False(PreviewFolderNaming.ShouldDelete(
            name, 999, _ => true, Now.AddHours(-30), Now, Started(Now.AddDays(-3))));
    }

    [Fact]
    public void FolderOfALiveProcess_IsKept_WhenItsStartIsUnknown()
    {
        var name = PreviewFolderNaming.NewName(4321, SomeGuid);

        Assert.False(PreviewFolderNaming.ShouldDelete(
            name, 999, _ => true, Now.AddHours(-30), Now, Started(null)));
    }

    [Fact]
    public void FolderWhosePidWasReused_IsDeleted()
    {
        // Il processo con quel numero è partito dopo la cartella: non è quello che l'ha creata.
        var name = PreviewFolderNaming.NewName(4321, SomeGuid);

        Assert.True(PreviewFolderNaming.ShouldDelete(
            name, 999, _ => true, Now.AddHours(-30), Now, Started(Now.AddHours(-2))));
    }

    [Theory]
    [InlineData("anteprima-12345")]
    [InlineData("anteprima-vecchia")]
    [InlineData("anteprima-0123456789abcdef0123456789abcde")]      // 31 cifre
    [InlineData("anteprima-0123456789abcdef0123456789abcdeg")]     // non esadecimale
    [InlineData("anteprima-12-0123456789abcdef0123456789abcde")]
    [InlineData("anteprima-abc-0123456789abcdef0123456789abcdef")]
    [InlineData("anteprima-12-0123456789abcdef0123456789abcdef-extra")]
    [InlineData("anteprima-")]
    public void FolderNotInOurFormat_IsNeverTouched(string name)
        => Assert.False(PreviewFolderNaming.ShouldDelete(name, 999, _ => false, Now.AddDays(-9), Now));

    [Fact]
    public void FolderInTheOldFormat_IsDeleted()
        => Assert.True(PreviewFolderNaming.ShouldDelete("anteprima-0123456789abcdef0123456789abcdef", 999, _ => true, Now, Now));

    [Fact]
    public void UnrelatedFolder_IsNeverTouched()
        => Assert.False(PreviewFolderNaming.ShouldDelete("documenti", 999, _ => false, Now.AddDays(-9), Now));
}
