using ApriP7M.Core.Launch;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Chiavi che l'installer scrive in HKCU per la voce "Converti in PDF con Apri
/// P7M" del tasto destro. Qui si controlla solo il piano: nessun test scrive
/// nel registro vero.
/// </summary>
public class ContextVerbPlanTests
{
    private const string Exe = @"C:\Users\mario\AppData\Local\Programs\Apri P7M\ApriP7M.App.exe";

    [Fact]
    public void Targets_AreTheFileTypesAndFolders()
        => Assert.Equal([".p7m", ".xml", ".zip", ".tsd", ".m7m", "Directory"], ContextVerbPlan.ContextVerbTargets);

    [Theory]
    [InlineData(".p7m", @"Software\Classes\SystemFileAssociations\.p7m\shell\ApriP7M.Converti")]
    [InlineData(".zip", @"Software\Classes\SystemFileAssociations\.zip\shell\ApriP7M.Converti")]
    [InlineData("Directory", @"Software\Classes\Directory\shell\ApriP7M.Converti")]
    public void VerbKey_IsOnTheTypeNotOnTheAssociation(string target, string expected)
        => Assert.Equal(expected, ContextVerbPlan.VerbKeyPath(target));

    [OnlyOnWindowsFact]
    public void Register_WritesTextIconMultiSelectAndCommand_ForEveryTarget()
    {
        var keys = ContextVerbPlan.BuildRegistration(Exe);

        // Per ogni destinazione: la voce e il suo comando.
        Assert.Equal(ContextVerbPlan.ContextVerbTargets.Count * 2, keys.Count);

        foreach (var target in ContextVerbPlan.ContextVerbTargets)
        {
            var verbPath = ContextVerbPlan.VerbKeyPath(target);
            var verb = Assert.Single(keys, k => k.Path == verbPath);
            Assert.Equal("Converti in PDF con Apri P7M", Value(verb, ""));
            Assert.Equal(Exe, Value(verb, "Icon"));
            Assert.Equal("Document", Value(verb, "MultiSelectModel"));

            var command = Assert.Single(keys, k => k.Path == verbPath + @"\command");
            Assert.Equal("\"" + Exe + "\" --converti \"%1\"", Value(command, ""));
        }
    }

    [OnlyOnWindowsFact]
    public void Command_UsesTheSameSwitchTheAppReads()
    {
        Assert.Equal(ConvertRequestCollector.ConvertSwitch, ContextVerbPlan.ConvertSwitch);

        var command = ContextVerbPlan.BuildRegistration(Exe).First(k => k.Path.EndsWith(@"\command", StringComparison.Ordinal));
        var request = ConvertRequestCollector.Parse(CommandLineSplitter.Split(command.Values[0].Data.Replace("%1", @"C:\Le mie fatture\f 1.xml.p7m")));
        Assert.True(request.IsConvert);
        Assert.Equal([@"C:\Le mie fatture\f 1.xml.p7m"], request.Paths);
    }

    [OnlyOnWindowsFact]
    public void Register_NeverTouchesTheDefaultAssociations()
    {
        // Le associazioni predefinite (Software\Classes\.p7m, i ProgId) restano
        // a chi le ha scelte: la voce si aggiunge solo sotto SystemFileAssociations e Directory.
        var keys = ContextVerbPlan.BuildRegistration(Exe);

        Assert.All(keys, k => Assert.True(
            k.Path.StartsWith(@"Software\Classes\SystemFileAssociations\", StringComparison.Ordinal)
            || k.Path.StartsWith(@"Software\Classes\Directory\shell\", StringComparison.Ordinal),
            k.Path));
        Assert.All(keys, k => Assert.Contains(@"\shell\ApriP7M.Converti", k.Path));
    }

    [Fact]
    public void Unregister_RemovesEveryVerbKey()
        => Assert.Equal(
            ContextVerbPlan.ContextVerbTargets.Select(ContextVerbPlan.VerbKeyPath),
            ContextVerbPlan.VerbKeyPaths());

    [Fact]
    public void Unregister_PrunesOnlyParentsThatWeMayHaveCreated_DeepestFirst()
    {
        var parents = ContextVerbPlan.ParentKeysToPruneIfEmpty();

        Assert.Contains(@"Software\Classes\SystemFileAssociations\.p7m\shell", parents);
        Assert.Contains(@"Software\Classes\SystemFileAssociations\.p7m", parents);
        Assert.Contains(@"Software\Classes\Directory\shell", parents);
        // Mai la chiave Directory né SystemFileAssociations in sé.
        Assert.DoesNotContain(@"Software\Classes\Directory", parents);
        Assert.DoesNotContain(@"Software\Classes\SystemFileAssociations", parents);
        Assert.True(
            parents.ToList().IndexOf(@"Software\Classes\SystemFileAssociations\.p7m\shell")
            < parents.ToList().IndexOf(@"Software\Classes\SystemFileAssociations\.p7m"));
    }

    [Fact]
    public void Register_RejectsAMissingProgramPath()
    {
        Assert.Throws<ArgumentException>(() => ContextVerbPlan.BuildRegistration(""));
        Assert.Throws<ArgumentException>(() => ContextVerbPlan.BuildRegistration("ApriP7M.App.exe"));
    }

    private static string? Value(ContextVerbKey key, string name)
        => key.Values.SingleOrDefault(v => v.Name == name)?.Data;
}
