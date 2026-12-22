using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ApriP7M.App.Services;

public sealed record FileAssociationOption(string Extension, string ProgId, string DisplayName);

public static class FileAssociationService
{
    public static readonly FileAssociationOption P7m = new(".p7m", "ApriP7M.p7m", "File firmato P7M");
    public static readonly FileAssociationOption Xml = new(".xml", "ApriP7M.xml", "Documento XML");
    public static readonly FileAssociationOption Zip = new(".zip", "ApriP7M.zip", "Archivio ZIP");
    public static readonly FileAssociationOption Tsd = new(".tsd", "ApriP7M.tsd", "File con marca temporale TSD");
    public static readonly FileAssociationOption M7m = new(".m7m", "ApriP7M.m7m", "File con marca temporale M7M");

    /// <summary>
    /// File firmati: il .p7m e i file con marca temporale che lo contengono
    /// (.tsd, .m7m) si associano insieme, con un solo interruttore.
    /// </summary>
    public static readonly IReadOnlyList<FileAssociationOption> SignedFiles = [P7m, Tsd, M7m];

    public static void RemoveObsoleteAssociations()
    {
        if (IsAssociated(Zip))
        {
            Unregister(Zip);
            NotifyShellAssociationChanged();
        }
    }

    /// <summary>true solo se tutti i tipi indicati si aprono con Apri P7M.</summary>
    public static bool AreAssociated(IReadOnlyList<FileAssociationOption> options) => options.All(IsAssociated);

    /// <summary>
    /// Associa o libera insieme più tipi (l'interruttore dei file firmati),
    /// avvisando Esplora file una volta sola alla fine.
    /// </summary>
    public static void SetAssociations(IReadOnlyList<FileAssociationOption> options, bool enabled)
    {
        foreach (var option in options)
        {
            Apply(option, enabled);
        }

        NotifyShellAssociationChanged();
    }

    /// <summary>
    /// Dalla 2.0 i file firmati si associano insieme (.p7m, .tsd, .m7m). Chi
    /// aveva già scelto Apri P7M per i .p7m riceve, una volta sola, anche .tsd
    /// e .m7m. Solo nella versione con installer: il pacchetto (Store) dichiara
    /// le sue associazioni nel manifest. Restituisce true se le impostazioni
    /// sono cambiate e vanno salvate.
    /// </summary>
    public static bool CompleteSignedFileAssociationsOnce(ApriP7M.Core.Settings.AppSettings settings)
    {
        if (settings.SignedFileAssociationsCompleted || IsPackaged())
        {
            return false;
        }

        settings.SignedFileAssociationsCompleted = true;
        if (IsAssociated(P7m) && !AreAssociated(SignedFiles))
        {
            SetAssociations(SignedFiles, enabled: true);
        }

        return true;
    }

    public static bool IsPackaged()
    {
        try
        {
            return Windows.ApplicationModel.Package.Current is not null;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static bool IsAssociated(FileAssociationOption option)
    {
        using var extension = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + option.Extension);
        return string.Equals(extension?.GetValue("") as string, option.ProgId, StringComparison.OrdinalIgnoreCase);
    }

    public static void SetAssociation(FileAssociationOption option, bool enabled)
    {
        Apply(option, enabled);
        NotifyShellAssociationChanged();
    }

    private static void Apply(FileAssociationOption option, bool enabled)
    {
        if (enabled)
        {
            Register(option);
        }
        else
        {
            Unregister(option);
        }
    }

    private static void Register(FileAssociationOption option)
    {
        var appExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(appExe) || !File.Exists(appExe))
        {
            throw new InvalidOperationException("Impossibile trovare l'eseguibile di Apri P7M.");
        }

        using (var extension = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + option.Extension))
        {
            extension?.SetValue("", option.ProgId);
        }

        using (var prog = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + option.ProgId))
        {
            prog?.SetValue("", option.DisplayName);
        }

        using (var icon = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + option.ProgId + @"\DefaultIcon"))
        {
            icon?.SetValue("", "\"" + appExe + "\",0");
        }

        using (var command = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + option.ProgId + @"\shell\open\command"))
        {
            command?.SetValue("", "\"" + appExe + "\" \"%1\"");
        }
    }

    private static void Unregister(FileAssociationOption option)
    {
        using (var extension = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + option.Extension, writable: true))
        {
            if (extension is not null &&
                string.Equals(extension.GetValue("") as string, option.ProgId, StringComparison.OrdinalIgnoreCase))
            {
                extension.DeleteValue("", throwOnMissingValue: false);
            }
        }

        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + option.ProgId, throwOnMissingSubKey: false);
    }

    private static void NotifyShellAssociationChanged()
        => SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
