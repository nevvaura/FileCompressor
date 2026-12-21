#include <windows.h>
#include <shobjidl.h>
#include <shlobj.h>
#include <wrl.h>
#include <iostream>
#include <vector>
#include <chrono>
#include <string>
#pragma comment(lib, "advapi32.lib")
using Microsoft::WRL::ComPtr;

void Check(HRESULT hr) {
    if (FAILED(hr)) { std::cerr << "HRESULT " << std::hex << hr << "\n"; ExitProcess(1); }
}

std::wstring Title(IExplorerCommand* command, IShellItemArray* selection = nullptr) {
    PWSTR raw = nullptr;
    Check(command->GetTitle(selection, &raw));
    if (!raw || !*raw) ExitProcess(5);
    std::wstring title(raw);
    CoTaskMemFree(raw);
    return title;
}

// Redirect HKCU only inside this test process. Never write to installed preferences.
class MenuPreferences {
    std::wstring path;
    HKEY key = nullptr;
public:
    MenuPreferences() {
        GUID id{};
        wchar_t name[40]{};
        Check(CoCreateGuid(&id));
        if (!StringFromGUID2(id, name, ARRAYSIZE(name))) ExitProcess(18);
        path = std::wstring(L"Software\\FileCompressor-ShellTests-") + name;
        DWORD created = 0;
        Check(HRESULT_FROM_WIN32(RegCreateKeyExW(HKEY_CURRENT_USER, path.c_str(), 0, nullptr,
            REG_OPTION_VOLATILE, KEY_ALL_ACCESS, nullptr, &key, &created)));
        if (created != REG_CREATED_NEW_KEY) ExitProcess(18);
        Check(HRESULT_FROM_WIN32(RegOverridePredefKey(HKEY_CURRENT_USER, key)));
    }
    ~MenuPreferences() {
        Check(HRESULT_FROM_WIN32(RegOverridePredefKey(HKEY_CURRENT_USER, nullptr)));
        Check(HRESULT_FROM_WIN32(RegDeleteTreeW(key, nullptr)));
        RegCloseKey(key);
        Check(HRESULT_FROM_WIN32(RegDeleteKeyW(HKEY_CURRENT_USER, path.c_str())));
    }
    void Set(const wchar_t* name, const wchar_t* value) {
        HKEY settings = nullptr;
        Check(HRESULT_FROM_WIN32(RegCreateKeyExW(key, L"Software\\FileCompressor", 0, nullptr,
            REG_OPTION_VOLATILE, KEY_SET_VALUE, nullptr, &settings, nullptr)));
        auto bytes = static_cast<DWORD>((wcslen(value) + 1) * sizeof(wchar_t));
        Check(HRESULT_FROM_WIN32(RegSetValueExW(settings, name, 0, REG_SZ,
            reinterpret_cast<const BYTE*>(value), bytes)));
        RegCloseKey(settings);
    }
};

bool TestPreferences(IClassFactory* factory, IShellItemArray* selection) {
    MenuPreferences preferences;
    ComPtr<IExplorerCommand> root;
    Check(factory->CreateInstance(nullptr, IID_PPV_ARGS(&root)));
    ComPtr<IEnumExplorerCommand> commands;
    Check(root->EnumSubCommands(&commands));
    ComPtr<IExplorerCommand> children[12];
    for (auto& child : children) Check(commands->Next(1, &child, nullptr));
    const wchar_t* english[] = { L"Reduce by 10%", L"Reduce by 25%", L"Reduce by 50%", L"Reduce by 75%",
        L"Reduce by 90%", L"Target 1 MB", L"Target 5 MB", L"Target 10 MB", L"Maximum compression",
        L"Lossless", L"Custom size…", L"Settings…" };
    const wchar_t* russian[] = { L"Сжать на 10%", L"Сжать на 25%", L"Сжать на 50%", L"Сжать на 75%",
        L"Сжать на 90%", L"До 1 МБ", L"До 5 МБ", L"До 10 МБ", L"Максимальное сжатие",
        L"Без потерь", L"Другой размер…", L"Настройки…" };
    for (auto option : {L"ru", L"en", L"system", L"invalid"}) {
        preferences.Set(L"Language", option);
        const bool ru = !wcscmp(option, L"ru") ||
            (wcscmp(option, L"en") && PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_RUSSIAN);
        for (size_t i = 0; i < ARRAYSIZE(children); ++i) {
            if (Title(children[i].Get()) != (ru ? russian[i] : english[i])) return false;
        }
    }
    preferences.Set(L"Language", L"ru");
    if (Title(children[5].Get(), selection) != L"До 1 МБ на файл  → 2 МБ") return false;
    preferences.Set(L"Language", L"en");
    if (Title(children[5].Get(), selection) != L"Target 1 MB per file  → 2 MB") return false;

    // Reopen the same selection after editing the first two presets.
    preferences.Set(L"Presets", L"25,10,50,75,90");
    preferences.Set(L"FixedSizes", L"2048,5242880,10485760");
    const auto previous = Title(children[1].Get());
    Check(root->EnumSubCommands(&commands));
    ComPtr<IExplorerCommand> percent, fixed;
    Check(commands->Next(1, &percent, nullptr));
    Check(commands->Skip(4));
    Check(commands->Next(1, &fixed, nullptr));
    return previous.starts_with(L"Reduce by 25%  → ") && Title(percent.Get()) == previous &&
        Title(fixed.Get()) == L"Target 2 KB per file  → 4 KB";
}

int wmain(int argc, wchar_t** argv) {
    if (argc < 4) return 2;
#if defined(_M_ARM64)
    std::cout << "ARM64";
#elif defined(_M_X64)
    std::cout << "x64";
#else
#error Unsupported Explorer architecture
#endif
    std::cout << " native DLL test\n";
    Check(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED));
    HMODULE dll = LoadLibraryW(argv[1]);
    if (!dll) { std::cerr << "LoadLibraryW failed, error " << GetLastError() << "\n"; return 3; }
#pragma warning(push)
#pragma warning(disable:4191) // Standard COM server exports.
    auto create = reinterpret_cast<HRESULT(__stdcall*)(REFCLSID,REFIID,void**)>(GetProcAddress(dll,"DllGetClassObject"));
    auto unload = reinterpret_cast<HRESULT(__stdcall*)()>(GetProcAddress(dll,"DllCanUnloadNow"));
#pragma warning(pop)
    if (!create || !unload) return 3;
    CLSID clsid;
    Check(CLSIDFromString(L"{637B0E2E-927C-488A-AAA7-CC1EC0905583}", &clsid));
    {
        ComPtr<IClassFactory> factory;
        Check(create(clsid, IID_PPV_ARGS(&factory)));
        ComPtr<IExplorerCommand> root;
        Check(factory->CreateInstance(nullptr, IID_PPV_ARGS(&root)));
        if (unload() != S_FALSE) return 4;
        PIDLIST_ABSOLUTE pidls[2] = {};
        Check(SHParseDisplayName(argv[2],nullptr,&pidls[0],0,nullptr));
        Check(SHParseDisplayName(argv[3],nullptr,&pidls[1],0,nullptr));
        ComPtr<IShellItemArray> selection, large;
        Check(SHCreateShellItemArrayFromIDLists(2,const_cast<PCIDLIST_ABSOLUTE*>(pidls),&selection));
        std::vector<PCIDLIST_ABSOLUTE> many(1024,pidls[0]);
        Check(SHCreateShellItemArrayFromIDLists(static_cast<UINT>(many.size()), many.data(), &large));
        CoTaskMemFree(pidls[0]);
        CoTaskMemFree(pidls[1]);

        EXPCMDSTATE state;
        Check(root->GetState(selection.Get(), TRUE, &state));
        if (state != ECS_ENABLED) return 4;
        auto start = std::chrono::steady_clock::now();
        for (int i = 0; i < 100; ++i)
            if (Title(root.Get(), selection.Get()) != L"FileCompressor") return 5;
        std::cout << "100 cached root title calls in "
            << std::chrono::duration_cast<std::chrono::microseconds>(std::chrono::steady_clock::now()-start).count() << " us\n";
        ComPtr<IEnumExplorerCommand> commands;
        Check(root->EnumSubCommands(&commands));
        std::vector<ComPtr<IExplorerCommand>> children;
        std::vector<GUID> ids;
        while (true) {
            ComPtr<IExplorerCommand> child;
            ULONG count = 0;
            HRESULT hr = commands->Next(1, &child, &count);
            if (hr == S_FALSE) break;
            Check(hr);
            if (count != 1) return 6;
            GUID id;
            Check(child->GetCanonicalName(&id));
            for (const auto& old : ids) if (old == id) return 7;
            ids.push_back(id);
            auto title = Title(child.Get());
            int index = static_cast<int>(children.size());
            if (index < 8 && title.find(L'→') == std::wstring::npos) return 8;
            if (index < 5 && title.find(L'%') == std::wstring::npos) return 9;
            if (index == 9 && title != L"Lossless" && title != L"Без потерь") return 10;
            children.push_back(child);
        }
        if (children.size() != 12) return 11;
        Check(commands->Reset());
        if (commands->Skip(11) != S_OK) return 12;
        ComPtr<IEnumExplorerCommand> clone;
        Check(commands->Clone(&clone));
        ComPtr<IExplorerCommand> last;
        Check(clone->Next(1, &last, nullptr));
        if (Title(last.Get()) != Title(children.back().Get())) return 13;
        ULONG fetched = 7;
        if (clone->Next(1, &last, &fetched) != S_FALSE || fetched || commands->Skip(2) != S_FALSE) return 14;
        if (children[5]->Invoke(nullptr, nullptr) != E_INVALIDARG) return 15;
        Check(root->GetState(large.Get(), FALSE, &state));
        if (state != ECS_ENABLED || Title(children[0].Get()).find(L'→') != std::wstring::npos) return 16;
        if (!TestPreferences(factory.Get(), selection.Get())) {
            std::cerr << "Explorer language or preset update failed\n";
            return 19;
        }
        if (argc > 4 && !wcscmp(argv[4],L"--custom")) Check(children[10]->Invoke(selection.Get(),nullptr));
    }
    if (unload() != S_OK) return 17;
    FreeLibrary(dll);
    CoUninitialize();
    std::cout << "PASS native COM, 2/1024 items, 12 unique commands, ru/en/system, updated presets, targets, clone/skip and unload\n";
    return 0;
}
