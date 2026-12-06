// VirtualDisk Inspector – Windows 11 context menu (IExplorerCommand shell extension).
//
// Windows 11 only shows packaged IExplorerCommand handlers in its new top-level context menu. This DLL is registered by a
// sparse MSIX package (installer/msix/AppxManifest.xml) and loaded by Explorer through a COM surrogate. It offers the
// submenu "VirtualDisk Inspector" with Open / Extract to… / Extract to folder next to it / Compare with… and starts
// VirtualDiskInspector.exe (same folder as this DLL) with the matching arguments.
//
// Build (WSL): x86_64-w64-mingw32-g++ -shared -O2 -static ... (see build.sh)

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <new>
#include <string>
#include <vector>

// {081D017A-0EAB-4727-A798-181D2EAD7BFB} – must match AppxManifest.xml
static const CLSID CLSID_VdiContextMenu = {0x081d017a, 0x0eab, 0x4727, {0xa7, 0x98, 0x18, 0x1d, 0x2e, 0xad, 0x7b, 0xfb}};

static HMODULE g_module = nullptr;
static LONG g_objects = 0;
static LONG g_locks = 0;

// ------------------------------------------------------------------ texts (en, de, fr, es, it, el)

enum Verb { VerbOpen, VerbExtractTo, VerbExtractHere, VerbCompare, VerbCount };

static const wchar_t* const Labels[VerbCount][6] = {
    {L"Open", L"Öffnen", L"Ouvrir", L"Abrir", L"Apri", L"Άνοιγμα"},
    {L"Extract to…", L"Entpacken nach…", L"Extraire vers…", L"Extraer en…", L"Estrai in…",
     L"Εξαγωγή σε…"},
    {L"Extract to folder next to it", L"In Ordner daneben entpacken", L"Extraire dans un dossier à côté",
     L"Extraer en una carpeta al lado", L"Estrai in una cartella accanto",
     L"Εξαγωγή σε φάκελο δίπλα"},
    {L"Compare with…", L"Vergleichen mit…", L"Comparer avec…", L"Comparar con…", L"Confronta con…",
     L"Σύγκριση με…"},
};

static const wchar_t* const VerbArgs[VerbCount] = {L"", L"--extract-to ", L"--extract-here ", L"--compare-with "};

/// Language of the app (HKCU\Software\VirtualDiskInspector\UiLanguage, written by VirtualDisk Inspector), else Windows.
static int LanguageIndex()
{
    static const wchar_t* const codes[6] = {L"en", L"de", L"fr", L"es", L"it", L"el"};
    wchar_t value[16] = {};
    DWORD size = sizeof(value);
    if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\VirtualDiskInspector", L"UiLanguage", RRF_RT_REG_SZ, nullptr, value, &size) == ERROR_SUCCESS)
    {
        for (int i = 0; i < 6; i++)
            if (lstrcmpiW(value, codes[i]) == 0) return i;
    }

    switch (PRIMARYLANGID(GetUserDefaultUILanguage()))
    {
    case LANG_GERMAN: return 1;
    case LANG_FRENCH: return 2;
    case LANG_SPANISH: return 3;
    case LANG_ITALIAN: return 4;
    case LANG_GREEK: return 5;
    default: return 0;
    }
}

static std::wstring ModuleDir()
{
    wchar_t path[MAX_PATH * 2] = {};
    GetModuleFileNameW(g_module, path, ARRAYSIZE(path));
    PathRemoveFileSpecW(path);
    return path;
}

static std::wstring ExePath() { return ModuleDir() + L"\\VirtualDiskInspector.exe"; }

static HRESULT DupString(const std::wstring& s, LPWSTR* out) { return SHStrDupW(s.c_str(), out); }

static void Launch(const std::wstring& args)
{
    std::wstring cmd = L"\"" + ExePath() + L"\" " + args;
    std::vector<wchar_t> buf(cmd.begin(), cmd.end());
    buf.push_back(0);
    STARTUPINFOW si = {sizeof(si)};
    PROCESS_INFORMATION pi = {};
    if (CreateProcessW(nullptr, buf.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi))
    {
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
    }
}

static std::vector<std::wstring> SelectedPaths(IShellItemArray* items)
{
    std::vector<std::wstring> paths;
    DWORD count = 0;
    if (!items || FAILED(items->GetCount(&count))) return paths;
    for (DWORD i = 0; i < count; i++)
    {
        IShellItem* item = nullptr;
        if (SUCCEEDED(items->GetItemAt(i, &item)))
        {
            LPWSTR path = nullptr;
            if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)))
            {
                paths.emplace_back(path);
                CoTaskMemFree(path);
            }
            item->Release();
        }
    }
    return paths;
}

// ------------------------------------------------------------------ COM helpers

template <class T>
class RefCounted : public T
{
public:
    RefCounted() { InterlockedIncrement(&g_objects); }
    virtual ~RefCounted() { InterlockedDecrement(&g_objects); }

    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_refs); }

    IFACEMETHODIMP_(ULONG) Release() override
    {
        LONG r = InterlockedDecrement(&_refs);
        if (r == 0) delete this;
        return r;
    }

private:
    LONG _refs = 1;
};

// ------------------------------------------------------------------ commands

class SubCommand : public RefCounted<IExplorerCommand>
{
public:
    explicit SubCommand(Verb verb) : _verb(verb) {}

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (riid == IID_IUnknown || riid == IID_IExplorerCommand)
        {
            *ppv = static_cast<IExplorerCommand*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP GetTitle(IShellItemArray*, LPWSTR* name) override { return DupString(Labels[_verb][LanguageIndex()], name); }
    IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override
    {
        *icon = nullptr;
        return E_NOTIMPL;
    }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tip) override
    {
        *tip = nullptr;
        return E_NOTIMPL;
    }
    IFACEMETHODIMP GetCanonicalName(GUID* guid) override
    {
        *guid = GUID_NULL;
        return E_NOTIMPL;
    }
    IFACEMETHODIMP GetState(IShellItemArray*, BOOL, EXPCMDSTATE* state) override
    {
        *state = ECS_ENABLED;
        return S_OK;
    }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        *flags = ECF_DEFAULT;
        return S_OK;
    }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** e) override
    {
        *e = nullptr;
        return E_NOTIMPL;
    }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        auto paths = SelectedPaths(items);
        if (paths.empty()) return S_OK;
        if (_verb == VerbOpen)
        {
            // the main window opens several images at once
            std::wstring args;
            for (auto& p : paths) args += L"\"" + p + L"\" ";
            Launch(args);
        }
        else if (_verb == VerbCompare)
        {
            Launch(std::wstring(VerbArgs[_verb]) + L"\"" + paths[0] + L"\"");
        }
        else
        {
            for (auto& p : paths) Launch(std::wstring(VerbArgs[_verb]) + L"\"" + p + L"\"");
        }
        return S_OK;
    }

private:
    Verb _verb;
};

class SubCommandEnum : public RefCounted<IEnumExplorerCommand>
{
public:
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (riid == IID_IUnknown || riid == IID_IEnumExplorerCommand)
        {
            *ppv = static_cast<IEnumExplorerCommand*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP Next(ULONG count, IExplorerCommand** out, ULONG* fetched) override
    {
        ULONG n = 0;
        while (n < count && _index < VerbCount)
        {
            out[n] = new (std::nothrow) SubCommand(static_cast<Verb>(_index++));
            if (!out[n]) break;
            n++;
        }
        if (fetched) *fetched = n;
        return n == count ? S_OK : S_FALSE;
    }

    IFACEMETHODIMP Skip(ULONG count) override
    {
        _index += count;
        return _index <= VerbCount ? S_OK : S_FALSE;
    }

    IFACEMETHODIMP Reset() override
    {
        _index = 0;
        return S_OK;
    }

    IFACEMETHODIMP Clone(IEnumExplorerCommand** out) override
    {
        *out = nullptr;
        return E_NOTIMPL;
    }

private:
    ULONG _index = 0;
};

/// Top-level entry "VirtualDisk Inspector" with the program icon and the four sub-commands.
class RootCommand : public RefCounted<IExplorerCommand>
{
public:
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (riid == IID_IUnknown || riid == IID_IExplorerCommand)
        {
            *ppv = static_cast<IExplorerCommand*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP GetTitle(IShellItemArray*, LPWSTR* name) override { return DupString(L"VirtualDisk Inspector", name); }
    IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override { return DupString(ExePath() + L",0", icon); }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tip) override
    {
        *tip = nullptr;
        return E_NOTIMPL;
    }
    IFACEMETHODIMP GetCanonicalName(GUID* guid) override
    {
        *guid = CLSID_VdiContextMenu;
        return S_OK;
    }
    IFACEMETHODIMP GetState(IShellItemArray*, BOOL, EXPCMDSTATE* state) override
    {
        *state = ECS_ENABLED;
        return S_OK;
    }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        *flags = ECF_HASSUBCOMMANDS;
        return S_OK;
    }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** e) override
    {
        *e = new (std::nothrow) SubCommandEnum();
        return *e ? S_OK : E_OUTOFMEMORY;
    }
    IFACEMETHODIMP Invoke(IShellItemArray*, IBindCtx*) override { return E_NOTIMPL; }
};

// ------------------------------------------------------------------ class factory and exports

class ClassFactory : public RefCounted<IClassFactory>
{
public:
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (riid == IID_IUnknown || riid == IID_IClassFactory)
        {
            *ppv = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override
    {
        *ppv = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        auto* cmd = new (std::nothrow) RootCommand();
        if (!cmd) return E_OUTOFMEMORY;
        HRESULT hr = cmd->QueryInterface(riid, ppv);
        cmd->Release();
        return hr;
    }

    IFACEMETHODIMP LockServer(BOOL lock) override
    {
        if (lock)
            InterlockedIncrement(&g_locks);
        else
            InterlockedDecrement(&g_locks);
        return S_OK;
    }
};

extern "C" BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_module = instance;
        DisableThreadLibraryCalls(instance);
    }
    return TRUE;
}

extern "C" HRESULT __stdcall DllGetClassObject(REFCLSID clsid, REFIID riid, void** ppv)
{
    *ppv = nullptr;
    if (clsid != CLSID_VdiContextMenu) return CLASS_E_CLASSNOTAVAILABLE;
    auto* factory = new (std::nothrow) ClassFactory();
    if (!factory) return E_OUTOFMEMORY;
    HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

extern "C" HRESULT __stdcall DllCanUnloadNow() { return (g_objects == 0 && g_locks == 0) ? S_OK : S_FALSE; }
