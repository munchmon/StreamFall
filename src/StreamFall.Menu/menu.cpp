// Windows 11 우클릭 메뉴의 첫 화면에 뜨는 "StreamFall로 붙여넣기".
// 새 메뉴는 서명된 앱 패키지 안의 IExplorerCommand만 보여 주므로 이 부분만 C++ DLL이다. tools\make-menu.ps1로 빌드한다.
#include <windows.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <wrl/module.h>
#include <wrl/implements.h>
#include <wrl/client.h>
#include <string>
using namespace Microsoft::WRL;

// 앱이 메뉴를 등록할 때 적어 두는 값. Exe는 StreamFall.exe 위치, Title은 고른 언어로 된 메뉴 글자
static bool Setting(PCWSTR name, wchar_t (&value)[1024])
{
    DWORD size = sizeof(value);
    return RegGetValueW(HKEY_CURRENT_USER, L"Software\\StreamFall", name, RRF_RT_REG_SZ, nullptr, value, &size) == ERROR_SUCCESS;
}
static bool ExePath(wchar_t (&path)[1024]) { return Setting(L"Exe", path); }

class __declspec(uuid("7B0B6C5E-6B0D-4E0B-9C61-5D1F2A7E8C34")) PasteCommand
    : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand, IObjectWithSite>
{
    ComPtr<IUnknown> _site;

    // 폴더 빈 곳을 우클릭하면 보통 그 폴더가 items로 온다. 비어 있으면(바탕 화면 등) 보고 있는 창에 묻는다.
    HRESULT Folder(IShellItemArray* items, PWSTR* path)
    {
        ComPtr<IShellItem> item;
        if (items && SUCCEEDED(items->GetItemAt(0, &item))) return item->GetDisplayName(SIGDN_FILESYSPATH, path);
        ComPtr<IFolderView> view;
        HRESULT hr = IUnknown_QueryService(_site.Get(), SID_SFolderView, IID_PPV_ARGS(&view));
        ComPtr<IPersistFolder2> folder;
        if (SUCCEEDED(hr)) hr = view->GetFolder(IID_PPV_ARGS(&folder));
        PIDLIST_ABSOLUTE pidl = nullptr;
        if (SUCCEEDED(hr)) hr = folder->GetCurFolder(&pidl);
        if (SUCCEEDED(hr)) hr = SHGetNameFromIDList(pidl, SIGDN_FILESYSPATH, path);
        CoTaskMemFree(pidl);
        return hr;
    }

public:
    IFACEMETHODIMP SetSite(IUnknown* site) override { _site = site; return S_OK; }
    IFACEMETHODIMP GetSite(REFIID iid, void** out) override
    {
        *out = nullptr;
        return _site ? _site.CopyTo(iid, out) : E_FAIL;
    }

    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* out) override
    {
        wchar_t title[1024];
        return SHStrDupW(Setting(L"Title", title) ? title : L"StreamFall로 붙여넣기", out);
    }
    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* out) override
    {
        *out = nullptr;
        wchar_t exe[1024];
        return ExePath(exe) ? SHStrDupW(exe, out) : E_FAIL;
    }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* out) override { *out = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* out) override { *out = __uuidof(PasteCommand); return S_OK; }
    IFACEMETHODIMP GetState(IShellItemArray*, BOOL, EXPCMDSTATE* out) override { *out = ECS_ENABLED; return S_OK; }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* out) override { *out = ECF_DEFAULT; return S_OK; }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** out) override { *out = nullptr; return E_NOTIMPL; }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        wchar_t exe[1024];
        if (!ExePath(exe)) return E_FAIL;
        PWSTR path = nullptr;
        HRESULT hr = Folder(items, &path);
        if (FAILED(hr)) return hr;
        std::wstring cmd = std::wstring(L"\"") + exe + L"\" --paste-to \"" + path + L"\"";
        CoTaskMemFree(path);

        // 그냥 띄우면 앱이 이 패키지 소속으로 실행되어 설정(%AppData%)이 따로 저장되므로 패키지 밖에서 실행한다
        BYTE buf[128];
        SIZE_T size = sizeof(buf);
        STARTUPINFOEXW si = {};
        si.StartupInfo.cb = sizeof(si);
        si.lpAttributeList = reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(buf);
        if (!InitializeProcThreadAttributeList(si.lpAttributeList, 1, 0, &size)) return HRESULT_FROM_WIN32(GetLastError());
        DWORD policy = PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_ENABLE_PROCESS_TREE;
        PROCESS_INFORMATION pi = {};
        BOOL ok = UpdateProcThreadAttribute(si.lpAttributeList, 0, PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY, &policy, sizeof(policy), nullptr, nullptr)
            && CreateProcessW(exe, cmd.data(), nullptr, nullptr, FALSE, EXTENDED_STARTUPINFO_PRESENT, nullptr, nullptr, &si.StartupInfo, &pi);
        hr = ok ? S_OK : HRESULT_FROM_WIN32(GetLastError());
        DeleteProcThreadAttributeList(si.lpAttributeList);
        if (!ok) return hr;
        AllowSetForegroundWindow(pi.dwProcessId);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return S_OK;
    }
};
CoCreatableClass(PasteCommand)

STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** out) { return Module<InProc>::GetModule().GetClassObject(clsid, iid, out); }
STDAPI DllCanUnloadNow() { return Module<InProc>::GetModule().Terminate() ? S_OK : S_FALSE; }
#pragma comment(linker, "/export:DllGetClassObject,PRIVATE")
#pragma comment(linker, "/export:DllCanUnloadNow,PRIVATE")
