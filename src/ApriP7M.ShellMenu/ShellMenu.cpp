// Voce "Converti in PDF con Apri P7M" nel menu del tasto destro di Windows 11
// (il menu breve, non solo "Mostra altre opzioni"), per la versione Store.
//
// Windows mette nel menu breve solo le voci che hanno un gestore
// IExplorerCommand: le voci dichiarate come verbi del manifesto (uap3:Verb)
// finiscono solo nel menu completo, e senza icona. Questa piccola DLL è quel
// gestore. Il manifesto la dichiara (desktop4:FileExplorerContextMenus +
// com:SurrogateServer): Windows la carica in un processo dllhost separato,
// non dentro Esplora file, quindi un suo errore non blocca Esplora file.
//
// Cosa fa: dà il testo e l'icona della voce e, quando la premi, avvia
// Apri P7M con "--converti" e i percorsi scelti, come fa la voce del
// programma di installazione. Se i file sono tanti, li divide in più avvii:
// l'app riunisce tutti gli avvii di conversione in una sola finestra
// (Program.cs e ConvertActivation.cs). Nessun limite di 15 file.
//
// Non legge i file, non scrive niente, non usa la rete.

#include <windows.h>
#include <shobjidl_core.h>
#include <shlwapi.h>
#include <appmodel.h>
#include <string>
#include <vector>
#include <new>

#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "kernel32.lib")

namespace
{
    // Deve coincidere con il Clsid del manifesto (Package.appxmanifest).
    // {723BBA99-9DB6-411D-966E-985BCE4096B1}
    constexpr CLSID CLSID_ConvertiCommand =
        { 0x723bba99, 0x9db6, 0x411d, { 0x96, 0x6e, 0x98, 0x5b, 0xce, 0x40, 0x96, 0xb1 } };

    // Uguale a ContextVerbPlan.MenuText e al testo del manifesto.
    constexpr wchar_t MenuText[] = L"Converti in PDF con Apri P7M";

    // Uguale a ConvertRequestCollector.ConvertSwitch.
    constexpr wchar_t ConvertSwitch[] = L"--converti";

    // Programma dell'app nel pacchetto (Executable del manifesto) e Id dell'Application.
    constexpr wchar_t AppExe[] = L"ApriP7M.App.exe";
    constexpr wchar_t AppId[] = L"App";

    // Lunghezza massima degli argomenti di un avvio: la riga di comando di
    // Windows arriva a 32767 caratteri, si resta ben sotto.
    constexpr size_t MaxArgumentsLength = 24000;

    HMODULE g_module = nullptr;
    LONG g_objects = 0;
    LONG g_locks = 0;

    // Cartella della DLL, cioè la cartella del pacchetto installato.
    std::wstring ModuleDirectory()
    {
        std::wstring path(MAX_PATH, L'\0');
        for (;;)
        {
            const DWORD length = GetModuleFileNameW(g_module, path.data(), static_cast<DWORD>(path.size()));
            if (length == 0)
            {
                return {};
            }

            if (length < path.size())
            {
                path.resize(length);
                break;
            }

            path.resize(path.size() * 2);
        }

        const size_t slash = path.find_last_of(L'\\');
        return slash == std::wstring::npos ? std::wstring{} : path.substr(0, slash);
    }

    // "Famiglia!App" dell'app. Di norma il processo dllhost ha l'identità del
    // pacchetto; altrimenti la si ricava dal nome della cartella del pacchetto
    // (C:\Program Files\WindowsApps\<nome completo del pacchetto>).
    std::wstring AppUserModelId()
    {
        wchar_t family[PACKAGE_FAMILY_NAME_MAX_LENGTH + 1] = {};
        UINT32 length = ARRAYSIZE(family);
        if (GetCurrentPackageFamilyName(&length, family) != ERROR_SUCCESS)
        {
            const std::wstring directory = ModuleDirectory();
            const size_t slash = directory.find_last_of(L'\\');
            const std::wstring fullName = slash == std::wstring::npos ? directory : directory.substr(slash + 1);
            length = ARRAYSIZE(family);
            if (fullName.empty() || PackageFamilyNameFromFullName(fullName.c_str(), &length, family) != ERROR_SUCCESS)
            {
                return {};
            }
        }

        return std::wstring(family) + L"!" + AppId;
    }

    // Un percorso tra virgolette per la riga di comando. Le barre prima della
    // virgoletta finale vanno raddoppiate ("D:\" diventa "D:\\"), altrimenti
    // \" sarebbe una virgoletta vera. In un percorso di Windows non ci sono
    // virgolette.
    std::wstring Quote(const std::wstring& path)
    {
        size_t trailing = 0;
        while (trailing < path.size() && path[path.size() - 1 - trailing] == L'\\')
        {
            trailing++;
        }

        std::wstring quoted;
        quoted.reserve(path.size() + trailing + 2);
        quoted += L'"';
        quoted += path;
        quoted.append(trailing, L'\\');
        quoted += L'"';
        return quoted;
    }

    // Divide i percorsi in righe di argomenti "--converti "a" "b" …", ognuna
    // sotto MaxArgumentsLength (un percorso da solo ci sta sempre).
    std::vector<std::wstring> BuildArgumentLines(const std::vector<std::wstring>& paths)
    {
        std::vector<std::wstring> lines;
        std::wstring line = ConvertSwitch;
        bool hasPath = false;

        for (const auto& path : paths)
        {
            const std::wstring quoted = Quote(path);
            if (hasPath && line.size() + 1 + quoted.size() > MaxArgumentsLength)
            {
                lines.push_back(line);
                line = ConvertSwitch;
                hasPath = false;
            }

            line += L' ';
            line += quoted;
            hasPath = true;
        }

        if (hasPath)
        {
            lines.push_back(line);
        }

        return lines;
    }

    std::vector<std::wstring> FileSystemPaths(IShellItemArray* items)
    {
        std::vector<std::wstring> paths;
        DWORD count = 0;
        if (items == nullptr || FAILED(items->GetCount(&count)))
        {
            return paths;
        }

        paths.reserve(count);
        for (DWORD i = 0; i < count; i++)
        {
            IShellItem* item = nullptr;
            if (FAILED(items->GetItemAt(i, &item)) || item == nullptr)
            {
                continue;
            }

            PWSTR path = nullptr;
            // Solo file e cartelle veri: niente "Questo PC", librerie o simili.
            // Un percorso con una virgoletta (possibile solo su file system
            // insoliti) romperebbe la riga di comando: si scarta.
            if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path != nullptr)
            {
                if (wcschr(path, L'"') == nullptr)
                {
                    paths.emplace_back(path);
                }

                CoTaskMemFree(path);
            }

            item->Release();
        }

        return paths;
    }

    class ConvertiCommand final : public IExplorerCommand
    {
    public:
        ConvertiCommand() { InterlockedIncrement(&g_objects); }
        ~ConvertiCommand() { InterlockedDecrement(&g_objects); }

        ConvertiCommand(const ConvertiCommand&) = delete;
        ConvertiCommand& operator=(const ConvertiCommand&) = delete;

        // IUnknown
        IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
        {
            if (ppv == nullptr)
            {
                return E_POINTER;
            }

            if (riid == IID_IUnknown || riid == __uuidof(IExplorerCommand))
            {
                *ppv = static_cast<IExplorerCommand*>(this);
                AddRef();
                return S_OK;
            }

            *ppv = nullptr;
            return E_NOINTERFACE;
        }

        IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&m_refs); }

        IFACEMETHODIMP_(ULONG) Release() override
        {
            const LONG refs = InterlockedDecrement(&m_refs);
            if (refs == 0)
            {
                delete this;
            }

            return refs;
        }

        // IExplorerCommand
        IFACEMETHODIMP GetTitle(IShellItemArray*, LPWSTR* name) override
        {
            if (name == nullptr)
            {
                return E_POINTER;
            }

            return SHStrDupW(MenuText, name);
        }

        IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override
        {
            if (icon == nullptr)
            {
                return E_POINTER;
            }

            *icon = nullptr;
            try
            {
                const std::wstring directory = ModuleDirectory();
                if (directory.empty())
                {
                    return E_FAIL;
                }

                // L'icona dell'app (prima icona del programma).
                const std::wstring resource = directory + L"\\" + AppExe + L",0";
                return SHStrDupW(resource.c_str(), icon);
            }
            catch (...)
            {
                return E_OUTOFMEMORY;
            }
        }

        IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tip) override
        {
            if (tip == nullptr)
            {
                return E_POINTER;
            }

            *tip = nullptr;
            return E_NOTIMPL;
        }

        IFACEMETHODIMP GetCanonicalName(GUID* name) override
        {
            if (name == nullptr)
            {
                return E_POINTER;
            }

            *name = CLSID_ConvertiCommand;
            return S_OK;
        }

        // I tipi di file su cui compare li sceglie il manifesto. Qui si nasconde
        // solo se nessun elemento è un vero file su disco (per esempio un .p7m
        // dentro uno ZIP aperto in Esplora file, o un telefono collegato): un
        // clic che non fa niente sembrerebbe un guasto. Si leggono solo gli
        // attributi già noti a Esplora file, non i file.
        IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
        {
            if (state == nullptr)
            {
                return E_POINTER;
            }

            *state = ECS_ENABLED;
            SFGAOF attributes = 0;
            if (items != nullptr &&
                SUCCEEDED(items->GetAttributes(SIATTRIBFLAGS_OR, SFGAO_FILESYSTEM, &attributes)) &&
                (attributes & SFGAO_FILESYSTEM) == 0)
            {
                *state = ECS_HIDDEN;
            }

            return S_OK;
        }

        IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
        {
            IApplicationActivationManager* manager = nullptr;
            try
            {
                const std::vector<std::wstring> paths = FileSystemPaths(items);
                if (paths.empty())
                {
                    return S_OK;
                }

                const std::wstring appUserModelId = AppUserModelId();
                if (appUserModelId.empty())
                {
                    return E_FAIL;
                }

                HRESULT hr = CoCreateInstance(CLSID_ApplicationActivationManager, nullptr, CLSCTX_LOCAL_SERVER,
                                              IID_PPV_ARGS(&manager));
                if (FAILED(hr))
                {
                    return hr;
                }

                // L'app nasce da un clic dell'utente: può venire in primo piano.
                CoAllowSetForegroundWindow(manager, nullptr);

                // Un avvio non riuscito non deve far perdere i file degli altri:
                // si prova con tutti e si restituisce il primo errore.
                HRESULT firstError = S_OK;
                for (const auto& line : BuildArgumentLines(paths))
                {
                    DWORD processId = 0;
                    const HRESULT launched = manager->ActivateApplication(appUserModelId.c_str(), line.c_str(), AO_NONE, &processId);
                    if (FAILED(launched) && SUCCEEDED(firstError))
                    {
                        firstError = launched;
                    }
                }

                manager->Release();
                return firstError;
            }
            catch (...)
            {
                if (manager != nullptr)
                {
                    manager->Release();
                }

                return E_OUTOFMEMORY;
            }
        }

        IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
        {
            if (flags == nullptr)
            {
                return E_POINTER;
            }

            *flags = ECF_DEFAULT;
            return S_OK;
        }

        IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override
        {
            if (commands == nullptr)
            {
                return E_POINTER;
            }

            *commands = nullptr;
            return E_NOTIMPL;
        }

    private:
        LONG m_refs = 1;
    };

    class ClassFactory final : public IClassFactory
    {
    public:
        IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
        {
            if (ppv == nullptr)
            {
                return E_POINTER;
            }

            if (riid == IID_IUnknown || riid == IID_IClassFactory)
            {
                *ppv = static_cast<IClassFactory*>(this);
                AddRef();
                return S_OK;
            }

            *ppv = nullptr;
            return E_NOINTERFACE;
        }

        // Oggetto statico: vive quanto la DLL.
        IFACEMETHODIMP_(ULONG) AddRef() override { return 2; }
        IFACEMETHODIMP_(ULONG) Release() override { return 1; }

        IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override
        {
            if (ppv == nullptr)
            {
                return E_POINTER;
            }

            *ppv = nullptr;
            if (outer != nullptr)
            {
                return CLASS_E_NOAGGREGATION;
            }

            auto* command = new (std::nothrow) ConvertiCommand();
            if (command == nullptr)
            {
                return E_OUTOFMEMORY;
            }

            const HRESULT hr = command->QueryInterface(riid, ppv);
            command->Release();
            return hr;
        }

        IFACEMETHODIMP LockServer(BOOL lock) override
        {
            if (lock)
            {
                InterlockedIncrement(&g_locks);
            }
            else
            {
                InterlockedDecrement(&g_locks);
            }

            return S_OK;
        }
    };

    ClassFactory g_factory;
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        // Niente DisableThreadLibraryCalls: con la libreria C++ statica (/MT)
        // servono le notifiche dei thread per liberare i loro dati.
        g_module = module;
    }

    return TRUE;
}

STDAPI DllGetClassObject(REFCLSID clsid, REFIID riid, void** ppv)
{
    if (ppv == nullptr)
    {
        return E_POINTER;
    }

    *ppv = nullptr;
    if (clsid != CLSID_ConvertiCommand)
    {
        return CLASS_E_CLASSNOTAVAILABLE;
    }

    return g_factory.QueryInterface(riid, ppv);
}

STDAPI DllCanUnloadNow()
{
    return (g_objects == 0 && g_locks == 0) ? S_OK : S_FALSE;
}
