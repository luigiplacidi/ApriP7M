#if WINDOWS
using Windows.Services.Store;
using Windows.System;
#endif

namespace ApriP7M.Store;

/// <summary>
/// Implementazione reale basata su <c>Windows.Services.Store.StoreContext</c>.
/// Funziona solo quando l'app gira come pacchetto installato dallo Store.
/// In sviluppo/non pacchettizzato usare <see cref="FakeStoreService"/>.
/// </summary>
public sealed class MicrosoftStoreService : IStoreService
{
    private const string ProductId = "9PN10B89Z7LR";

#if WINDOWS
    // Lazy: StoreContext.GetDefault() può lanciare se l'app non è installata
    // dal pacchetto Store (installer standalone). Non deve rompere il costruttore.
    private StoreContext? _context;
    private StoreContext Context
    {
        get
        {
            if (_context is null)
            {
                _context = StoreContext.GetDefault();

                // Ogni istanza del servizio aggancia da sé la finestra principale:
                // senza, in WinUI 3 i dialoghi dello Store non compaiono e lo Store
                // risponde con un errore.
                if (OwnerWindow != IntPtr.Zero)
                {
                    SetOwnerWindow(OwnerWindow);
                }
            }

            return _context;
        }
    }

    /// <summary>
    /// Handle della finestra principale, impostato una volta all'avvio: ogni
    /// istanza creata dopo lo usa per agganciare i dialoghi dello Store.
    /// </summary>
    public static IntPtr OwnerWindow { get; set; }

    /// <summary>
    /// Facoltativo ma consigliato: in WinUI 3 desktop i dialoghi dello
    /// Store sono modali e vanno agganciati all'hwnd della finestra principale, altrimenti
    /// possono non comparire. Da chiamare una volta all'avvio con l'handle della finestra.
    /// Se l'aggancio non è possibile non viene lanciata alcuna eccezione.
    /// </summary>
    public void SetOwnerWindow(IntPtr hwnd)
    {
        try
        {
            if (hwnd != IntPtr.Zero)
            {
                WinRT.Interop.InitializeWithWindow.Initialize(Context, hwnd);
            }
        }
        catch (Exception)
        {
            // Fuori dal pacchetto Store (o senza finestra valida) si ignora:
            // le chiamate allo Store falliranno in modo gestito invece di far cadere l'app.
        }
    }
#endif

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
#if WINDOWS
        try
        {
            var updates = await Context.GetAppAndOptionalStorePackageUpdatesAsync().AsTask(ct);
            var available = updates.Count > 0;
            return new UpdateCheckResult(available, available ? "disponibile" : null);
        }
        catch (Exception)
        {
            // Fuori dal pacchetto Store il controllo non è disponibile:
            // gli aggiornamenti passano dal sito ufficiale.
            return new UpdateCheckResult(false, null, CheckSucceeded: false);
        }
#else
        await Task.CompletedTask;
        return new UpdateCheckResult(false, null);
#endif
    }

    public async Task OpenStorePageForUpdateAsync()
    {
#if WINDOWS
        // Apre la pagina aggiornamenti dell'app nello Store. Nessun installer esterno.
        await Launcher.LaunchUriAsync(new Uri($"ms-windows-store://pdp/?ProductId={ProductId}"));
#else
        await Task.CompletedTask;
#endif
    }

    public async Task RequestReviewAsync()
    {
#if WINDOWS
        // Deep link alla finestra di recensione dello Store. Non usiamo
        // RequestRateAndReviewAppAsync: in WinUI 3 desktop richiede un hwnd
        // (InitializeWithWindow) e fuori dal pacchetto Store fallisce in
        // silenzio. Il deep link funziona sia per l'installazione Store sia
        // per l'installer standalone.
        await Launcher.LaunchUriAsync(new Uri($"ms-windows-store://review/?ProductId={ProductId}"));
#else
        await Task.CompletedTask;
#endif
    }

    public async Task RequestRateAndReviewAsync()
    {
#if WINDOWS
        try
        {
            // Dialogo nativo "vota e recensisci": a differenza del deep link di
            // RequestReviewAsync, richiede davvero l'hwnd della finestra
            // principale (agganciato sopra, in Context) e solo nel pacchetto
            // Store. Chi chiama decide quando (una volta sola) tramite SupportPrompts.
            await Context.RequestRateAndReviewAppAsync();
        }
        catch (Exception)
        {
            // Fuori dal pacchetto Store, o senza finestra agganciata: non deve
            // mai bloccare né far cadere l'app.
        }
#else
        await Task.CompletedTask;
#endif
    }
}

/// <summary>
/// Implementazione fittizia per sviluppo e test fuori dallo Store.
/// </summary>
public sealed class FakeStoreService : IStoreService
{
    private readonly bool _updateAvailable;

    /// <param name="updateAvailable">Simula un aggiornamento disponibile.</param>
    public FakeStoreService(bool updateAvailable = false) => _updateAvailable = updateAvailable;

    public Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
        => Task.FromResult(new UpdateCheckResult(_updateAvailable, _updateAvailable ? "2.0.0" : null));

    public Task OpenStorePageForUpdateAsync() => Task.CompletedTask;
    public Task RequestReviewAsync() => Task.CompletedTask;
    public Task RequestRateAndReviewAsync() => Task.CompletedTask;
}
