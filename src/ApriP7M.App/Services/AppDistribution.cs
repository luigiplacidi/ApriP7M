namespace ApriP7M.App.Services;

/// <summary>
/// Da dove viene questa copia dell'app: Microsoft Store o installer dal sito.
/// Cambia solo come arrivano gli aggiornamenti.
/// </summary>
public static class AppDistribution
{
    /// <summary>Vero solo se l'app è un pacchetto firmato dal Microsoft Store.</summary>
    public static bool IsPackagedStoreApp
    {
        get
        {
            try
            {
                return Windows.ApplicationModel.Package.Current.SignatureKind
                    == Windows.ApplicationModel.PackageSignatureKind.Store;
            }
            catch
            {
                return false;
            }
        }
    }
}
