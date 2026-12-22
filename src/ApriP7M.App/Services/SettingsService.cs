using System.Text.Json;
using ApriP7M.Core.Settings;

namespace ApriP7M.App.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _settingsPath;

    public SettingsService()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Apri P7M");

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch
        {
            // Cartella non creabile (permessi, profilo roaming non disponibile...):
            // si parte comunque con le impostazioni di default, come per un file
            // illeggibile. Load() non troverà il file e Save() fallirà in
            // silenzio più avanti, senza bloccare l'avvio.
        }

        _settingsPath = Path.Combine(folder, "settings.json");
    }

    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
        {
            return new AppSettings();
        }

        try
        {
            var json = File.ReadAllText(_settingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    // Le impostazioni si salvano da più punti dell'interfaccia: un lock evita
    // due scritture intrecciate sullo stesso file temporaneo.
    private readonly object _saveLock = new();

    /// <summary>
    /// Salva in modo atomico: prima su un file temporaneo, poi lo si sostituisce
    /// all'originale. Se l'app si chiude a metà, resta il file vecchio intero
    /// invece di uno troncato che al riavvio farebbe perdere tutte le scelte.
    /// Un errore di scrittura (disco pieno, file bloccato) non fa cadere l'app.
    /// </summary>
    public void Save(AppSettings settings)
    {
        try
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var temp = _settingsPath + ".tmp";

            lock (_saveLock)
            {
                File.WriteAllText(temp, json);
                File.Move(temp, _settingsPath, overwrite: true);
            }
        }
        catch
        {
            // Le impostazioni restano in memoria e si riproverà al prossimo salvataggio.
        }
    }
}
