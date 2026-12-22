using System.Text.RegularExpressions;
using System.Xml.Linq;
using ApriP7M.Core.Launch;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Voce del tasto destro nel menu breve di Windows 11 (versione Store): la DLL
/// C++ (src\ApriP7M.ShellMenu\ShellMenu.cpp) e il manifesto del pacchetto
/// devono dire le stesse cose, e dirle come la versione con installer
/// (<see cref="ContextVerbPlan"/>). Un Clsid diverso farebbe sparire la voce
/// senza nessun errore visibile.
/// </summary>
public class ShellMenuManifestTests
{
    private static readonly XNamespace Desktop4 = "http://schemas.microsoft.com/appx/manifest/desktop/windows10/4";
    private static readonly XNamespace Desktop5 = "http://schemas.microsoft.com/appx/manifest/desktop/windows10/5";
    private static readonly XNamespace Com = "http://schemas.microsoft.com/appx/manifest/com/windows10";

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "ApriP7M.App", "Package.appxmanifest")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine([dir!.FullName, .. parts]);
    }

    private static XDocument Manifest() => XDocument.Load(RepoFile("src", "ApriP7M.App", "Package.appxmanifest"));

    private static string Cpp() => File.ReadAllText(RepoFile("src", "ApriP7M.ShellMenu", "ShellMenu.cpp"));

    private static Guid CppClsid()
    {
        // Il commento subito sopra la costante, non un GUID qualsiasi del file.
        var match = Regex.Match(Cpp(), @"//\s*\{([0-9A-Fa-f-]{36})\}\s*\r?\n\s*constexpr CLSID CLSID_ConvertiCommand");
        Assert.True(match.Success, "Clsid non trovato nel commento di ShellMenu.cpp");
        return Guid.Parse(match.Groups[1].Value);
    }

    private static IEnumerable<XElement> MenuItemTypes(XDocument manifest)
        => manifest.Descendants(Desktop4 + "FileExplorerContextMenus").Elements()
            .Where(e => e.Name == Desktop4 + "ItemType" || e.Name == Desktop5 + "ItemType");

    [Fact]
    public void ManifestVerbsAndComClass_UseTheClsidOfTheDll()
    {
        var manifest = Manifest();
        var clsid = CppClsid();

        var verbs = MenuItemTypes(manifest).Elements().ToList();
        Assert.NotEmpty(verbs);
        Assert.All(verbs, v => Assert.Equal(clsid, Guid.Parse((string)v.Attribute("Clsid")!)));

        var comClass = Assert.Single(manifest.Descendants(Com + "Class"));
        Assert.Equal(clsid, Guid.Parse((string)comClass.Attribute("Id")!));
        Assert.Equal("ApriP7M.ShellMenu.dll", (string?)comClass.Attribute("Path"));
    }

    [Fact]
    public void CppClsidBytes_MatchTheComment()
    {
        // Il commento {…} e la costante con i numeri devono essere lo stesso Clsid.
        var match = Regex.Match(Cpp(),
            @"CLSID_ConvertiCommand\s*=\s*\{\s*0x([0-9a-fA-F]+),\s*0x([0-9a-fA-F]+),\s*0x([0-9a-fA-F]+),\s*\{([^}]*)\}");
        Assert.True(match.Success, "Costante CLSID_ConvertiCommand non trovata");

        var tail = match.Groups[4].Value.Split(',').Select(b => Convert.ToByte(b.Trim(), 16)).ToArray();
        Assert.Equal(8, tail.Length);
        var fromBytes = new Guid(
            Convert.ToUInt32(match.Groups[1].Value, 16),
            Convert.ToUInt16(match.Groups[2].Value, 16),
            Convert.ToUInt16(match.Groups[3].Value, 16),
            tail[0], tail[1], tail[2], tail[3], tail[4], tail[5], tail[6], tail[7]);

        Assert.Equal(CppClsid(), fromBytes);
    }

    [Fact]
    public void ShortMenu_CoversTheSameTargetsAsTheInstaller()
    {
        var types = MenuItemTypes(Manifest()).Select(e => (string)e.Attribute("Type")!).ToList();
        Assert.Equal(ContextVerbPlan.ContextVerbTargets.OrderBy(t => t), types.OrderBy(t => t));
    }

    [Fact]
    public void Folders_AreDeclaredWithDesktop5()
    {
        // "Directory" esiste solo nello schema desktop5: con desktop4 Windows
        // ignorerebbe la voce sulle cartelle senza errori.
        var directory = Assert.Single(MenuItemTypes(Manifest()), e => (string?)e.Attribute("Type") == "Directory");
        Assert.Equal(Desktop5 + "ItemType", directory.Name);
    }

    [Fact]
    public void Dll_LaunchesTheAppOfTheManifest()
    {
        // La DLL avvia "<famiglia>!App" e prende l'icona da ApriP7M.App.exe:
        // se uno dei due cambiasse, la voce non aprirebbe l'app o resterebbe senza icona.
        XNamespace foundation = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        var application = Assert.Single(Manifest().Descendants(foundation + "Application"));
        var cpp = Cpp();
        Assert.Contains($"AppId[] = L\"{(string)application.Attribute("Id")!}\"", cpp);

        var csproj = File.ReadAllText(RepoFile("src", "ApriP7M.App", "ApriP7M.App.csproj"));
        Assert.DoesNotContain("<AssemblyName>", csproj);
        Assert.Contains("AppExe[] = L\"ApriP7M.App.exe\"", cpp);
    }

    [Fact]
    public void Dll_UsesTheSameTextAndSwitchAsTheApp()
    {
        var cpp = Cpp();
        Assert.Contains($"MenuText[] = L\"{ContextVerbPlan.MenuText}\"", cpp);
        Assert.Contains($"ConvertSwitch[] = L\"{ConvertRequestCollector.ConvertSwitch}\"", cpp);
    }
}
