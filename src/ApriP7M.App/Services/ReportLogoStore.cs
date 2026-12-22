using ApriP7M.Core.Pdf;

namespace ApriP7M.App.Services;

/// <summary>
/// Il logo del rapporto vive in una copia nella cartella dati dell'app
/// (logo-rapporto.png o .jpg): così non dipende da dove stava il file scelto.
/// </summary>
internal static class ReportLogoStore
{
    private static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Apri P7M");

    public static string PathFor(string fileName) => Path.Combine(Folder, Path.GetFileName(fileName));

    /// <summary>I byte del logo salvato, o null se non c'è più o non si legge.</summary>
    public static byte[]? TryRead(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        try
        {
            var path = PathFor(fileName);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Copia il logo scelto come logo-rapporto.png/.jpg (l'estensione dai byte,
    /// non dal nome) e toglie quello di prima. Restituisce il nome del file, o
    /// null con il motivo in <paramref name="problem"/>.
    /// </summary>
    public static string? Save(byte[] bytes, out string? problem)
    {
        if (!ReportLogo.IsAcceptable(bytes, out problem))
        {
            return null;
        }

        var name = "logo-rapporto" + ReportLogo.ExtensionFor(bytes);
        string? temp = null;
        try
        {
            Directory.CreateDirectory(Folder);
            // Prima il nuovo file intero in un temporaneo, poi si sostituisce: il
            // logo di prima non si tocca finché il nuovo non è al sicuro.
            temp = PathFor(name) + ".tmp";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, PathFor(name), overwrite: true);

            // Se prima c'era un logo dell'altro tipo (png/jpg), ora non serve più.
            var other = name.EndsWith(".png", StringComparison.Ordinal) ? "logo-rapporto.jpg" : "logo-rapporto.png";
            try
            {
                File.Delete(PathFor(other));
            }
            catch
            {
                // Resta un file inutile, ma il logo nuovo è a posto.
            }

            return name;
        }
        catch
        {
            if (temp is not null)
            {
                try
                {
                    File.Delete(temp);
                }
                catch
                {
                    // Un temporaneo che non si cancella non cambia l'esito.
                }
            }

            problem = "Non è stato possibile salvare il logo. Riprova.";
            return null;
        }
    }

    public static void Remove()
    {
        foreach (var name in new[] { "logo-rapporto.png", "logo-rapporto.jpg" })
        {
            try
            {
                File.Delete(PathFor(name));
            }
            catch
            {
                // Un file che non si cancella non blocca il resto.
            }
        }
    }
}
