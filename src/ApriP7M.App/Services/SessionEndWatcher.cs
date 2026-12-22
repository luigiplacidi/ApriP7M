using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;

namespace ApriP7M.App.Services;

/// <summary>
/// Riconosce lo spegnimento, il riavvio o la disconnessione di Windows (anche
/// con l'Avvio rapido attivo) come chiusura normale, non come crash: in questi
/// casi Windows può terminare il processo senza passare dall'evento Closed
/// della finestra, e la sessione sembrerebbe rimasta "aperta" al prossimo
/// avvio. Il subclass della finestra (SetWindowSubclass di comctl32)
/// intercetta i messaggi WM_QUERYENDSESSION/WM_ENDSESSION, che Windows manda
/// prima di chiudere, e segna la sessione come chiusa.
/// Non deve mai far cadere l'app: qualunque problema nel collegare il
/// subclass viene ignorato (al peggio si torna al comportamento di prima), e
/// il messaggio va sempre passato al gestore successivo (DefSubclassProc),
/// altrimenti Windows o altre parti dell'app che si aspettano quella finestra
/// smetterebbero di funzionare.
/// </summary>
internal static class SessionEndWatcher
{
    private const uint WM_QUERYENDSESSION = 0x0011;
    private const uint WM_ENDSESSION = 0x0016;
    private static readonly nint SubclassId = 1;

    // Il delegate va tenuto in un campo statico: se esistesse solo come
    // argomento passato a SetWindowSubclass, il garbage collector potrebbe
    // liberarlo mentre Windows lo chiama ancora (crash nativo, non gestito).
    private static readonly SubclassProc Callback = WndProc;

    private delegate nint SubclassProc(nint hWnd, uint msg, nint wParam, nint lParam, nint uIdSubclass, nint dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(nint hWnd, SubclassProc pfnSubclass, nint uIdSubclass, nint dwRefData);

    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(nint hWnd, SubclassProc pfnSubclass, nint uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint hWnd, uint msg, nint wParam, nint lParam);

    /// <summary>Da chiamare in MainWindow dopo InitializeComponent.</summary>
    public static void Attach(Window window)
    {
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            SetWindowSubclass(hwnd, Callback, SubclassId, 0);
        }
        catch
        {
            // Mai bloccare l'avvio per un problema di subclass.
        }
    }

    /// <summary>Da chiamare alla chiusura della finestra, per pulizia.</summary>
    public static void Detach(Window window)
    {
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            RemoveWindowSubclass(hwnd, Callback, SubclassId);
        }
        catch
        {
            // best effort
        }
    }

    private static nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam, nint uIdSubclass, nint dwRefData)
    {
        if (msg == WM_QUERYENDSESSION || msg == WM_ENDSESSION)
        {
            try
            {
                CrashLogService.MarkSessionEnd();
            }
            catch
            {
                // best effort
            }
        }

        // Sempre, qualunque sia il messaggio: altri gestori di questa finestra
        // (Windows compreso) devono continuare a riceverlo.
        return DefSubclassProc(hWnd, msg, wParam, lParam);
    }
}
