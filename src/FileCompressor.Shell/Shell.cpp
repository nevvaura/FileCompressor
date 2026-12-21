#define NOMINMAX
#if !defined(_M_X64) && !defined(_M_ARM64)
#error FileCompressor requires the native Windows 11 x64 or ARM64 architecture
#endif
#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <propkey.h>
#include <wrl.h>
#include <algorithm>
#include <array>
#include <atomic>
#include <iomanip>
#include <memory>
#include <sstream>
#include <string>
#include <utility>
using namespace Microsoft::WRL;

const CLSID CLSID_Compressor = {0x637b0e2e,0x927c,0x488a,{0xaa,0xa7,0xcc,0x1e,0xc0,0x90,0x55,0x83}};
HMODULE moduleHandle;
std::atomic<long> objects{0};
constexpr wchar_t settingsKey[] = L"Software\\FileCompressor";
constexpr ULONG commandCount = 12;
constexpr int maximumCommand = 8, losslessCommand = 9, customCommand = 10, settingsCommand = 11;

std::wstring Directory() {
    wchar_t path[32768];
    DWORD length = GetModuleFileNameW(moduleHandle, path, ARRAYSIZE(path));
    if (!length || length >= ARRAYSIZE(path)) return {};
    std::wstring full(path, length);
    return full.substr(0, full.find_last_of(L'\\'));
}

bool Russian() {
    wchar_t value[32] = {};
    DWORD bytes = sizeof(value);
    if (RegGetValueW(HKEY_CURRENT_USER, settingsKey, L"Language", RRF_RT_REG_SZ, nullptr, value, &bytes) == ERROR_SUCCESS) {
        if (wcscmp(value, L"ru") == 0) return true;
        if (wcscmp(value, L"en") == 0) return false;
    }
    return PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_RUSSIAN;
}

template<size_t N>
std::array<ULONGLONG,N> Presets(const wchar_t* key, std::array<ULONGLONG,N> defaults, ULONGLONG maximum) {
    wchar_t buffer[256] = {};
    DWORD bytes = sizeof(buffer);
    if (RegGetValueW(HKEY_CURRENT_USER, settingsKey, key, RRF_RT_REG_SZ, nullptr, buffer, &bytes) != ERROR_SUCCESS)
        return defaults;
    std::array<ULONGLONG,N> values{};
    const wchar_t* p = buffer;
    for (size_t i = 0; i < N; ++i) {
        while (*p >= L'0' && *p <= L'9') {
            unsigned digit = *p++ - L'0';
            if (values[i] > (maximum - digit) / 10) return defaults;
            values[i] = values[i] * 10 + digit;
        }
        if (!values[i] || *p++ != (i+1 == N ? L'\0' : L',')) return defaults;
    }
    return values;
}

std::wstring Size(ULONGLONG bytes, bool ru) {
    constexpr const wchar_t* units[] = {L"B",L"KB",L"MB",L"GB",L"TB"};
    constexpr const wchar_t* russianUnits[] = {L"Б",L"КБ",L"МБ",L"ГБ",L"ТБ"};
    double value = static_cast<double>(bytes);
    int unit = 0;
    while (value >= 1024 && unit < 4) { value /= 1024; ++unit; }
    std::wostringstream stream;
    stream << std::fixed << std::setprecision(unit ? 2 : 0) << value;
    std::wstring result = stream.str();
    if (unit) {
        while (result.back() == L'0') result.pop_back();
        if (result.back() == L'.') result.pop_back();
        if (ru) std::replace(result.begin(), result.end(), L'.', L',');
    }
    return result + L" " + (ru ? russianUnits[unit] : units[unit]);
}

// Commands are registered as apartment-threaded. Cache one selection snapshot for
// the entire submenu. Never ask property handlers to open the selected files.
struct Context {
    std::array<ULONGLONG,5> percentages = {};
    std::array<ULONGLONG,3> fixed = {};
    ComPtr<IShellItemArray> selection;
    DWORD count = 0;
    bool hasTargets = false;
    std::array<ULONGLONG,5> targets{};

    void RefreshPresets() {
        // Explorer may open another menu through the same command object.
        fixed = Presets<3>(L"FixedSizes", {1048576,5242880,10485760}, MAXLONGLONG);
        auto values = Presets<5>(L"Presets", {10,25,50,75,90}, 99);
        if (values == percentages) return;
        percentages = values;
        auto previous = std::move(selection);
        Update(previous.Get());
    }

    void Update(IShellItemArray* items) {
        if (!items || selection.Get() == items) return;
        selection = items;
        count = 0;
        hasTargets = false;
        targets.fill(0);
        if (FAILED(items->GetCount(&count)) || !count || count > 64 || !percentages[0]) return;
        for (DWORD i = 0; i < count; ++i) {
            ComPtr<IShellItem> item;
            ComPtr<IShellItem2> item2;
            ComPtr<IPropertyStore> properties;
            if (FAILED(items->GetItemAt(i, &item)) || FAILED(item.As(&item2)) ||
                FAILED(item2->GetPropertyStore(GPS_FASTPROPERTIESONLY, IID_PPV_ARGS(&properties)))) return;
            PROPVARIANT size{};
            HRESULT hr = properties->GetValue(PKEY_Size, &size);
            bool known = SUCCEEDED(hr) && size.vt == VT_UI8;
            ULONGLONG bytes = known ? size.uhVal.QuadPart : 0;
            PropVariantClear(&size);
            if (!known) return;
            for (size_t j = 0; j < targets.size(); ++j) {
                ULONGLONG percent = 100 - percentages[j];
                ULONGLONG target = std::max<ULONGLONG>(1, bytes / 100 * percent + bytes % 100 * percent / 100);
                if (targets[j] > MAXULONGLONG - target) return;
                targets[j] += target;
            }
        }
        hasTargets = true;
    }
};

struct Request {
    std::wstring path;
    bool created = false;
    ~Request() { if (created) DeleteFileW(path.c_str()); }

    HRESULT Save(IShellItemArray* items) {
        DWORD count = 0;
        if (!items || FAILED(items->GetCount(&count)) || !count) return E_INVALIDARG;
        constexpr size_t maxChars = 16 * 1024 * 1024 / sizeof(wchar_t);
        std::wstring text(1, 0xFEFF);
        for (DWORD i = 0; i < count; ++i) {
            ComPtr<IShellItem> item;
            PWSTR raw = nullptr;
            HRESULT hr = items->GetItemAt(i, &item);
            if (FAILED(hr)) return hr;
            hr = item->GetDisplayName(SIGDN_FILESYSPATH, &raw);
            if (FAILED(hr)) return hr;
            std::unique_ptr<wchar_t, decltype(&CoTaskMemFree)> name(raw, CoTaskMemFree);
            if (!raw || !*raw || wcspbrk(raw, L"\r\n")) return HRESULT_FROM_WIN32(ERROR_INVALID_NAME);
            if (text.size() + wcslen(raw) + 2 > maxChars) return HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE);
            text.append(raw).append(L"\r\n");
        }

        wchar_t temp[32768], guid[40];
        DWORD len = GetTempPathW(ARRAYSIZE(temp), temp);
        GUID id;
        if (!len || len >= ARRAYSIZE(temp) || FAILED(CoCreateGuid(&id)) || !StringFromGUID2(id, guid, ARRAYSIZE(guid)))
            return E_FAIL;
        path = std::wstring(temp) + L"FileCompressor-" + guid + L".txt";
        HANDLE file = CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_ATTRIBUTE_TEMPORARY, nullptr);
        if (file == INVALID_HANDLE_VALUE) return HRESULT_FROM_WIN32(GetLastError());
        created = true;
        DWORD bytes = static_cast<DWORD>(text.size() * sizeof(wchar_t)), written = 0;
        BOOL ok = WriteFile(file, text.data(), bytes, &written, nullptr);
        CloseHandle(file);
        return ok && written == bytes ? S_OK : E_FAIL;
    }
};

class Enumeration final : public RuntimeClass<RuntimeClassFlags<ClassicCom>,IEnumExplorerCommand> {
    std::shared_ptr<Context> context;
    ULONG position = 0;
public:
    explicit Enumeration(std::shared_ptr<Context> c) : context(c) { ++objects; }
    ~Enumeration() { --objects; }
    IFACEMETHODIMP Next(ULONG count, IExplorerCommand** result, ULONG* fetched) override;
    IFACEMETHODIMP Skip(ULONG n) override {
        ULONG remaining = commandCount - position;
        position += std::min(n, remaining);
        return n <= remaining ? S_OK : S_FALSE;
    }
    IFACEMETHODIMP Reset() override { position = 0; return S_OK; }
    IFACEMETHODIMP Clone(IEnumExplorerCommand** result) override {
        if (!result) return E_POINTER;
        auto clone = Make<Enumeration>(context);
        if (!clone) return E_OUTOFMEMORY;
        clone->position = position;
        return clone.CopyTo(result);
    }
};

class Command final : public RuntimeClass<RuntimeClassFlags<ClassicCom>,IExplorerCommand> {
    int index;
    std::shared_ptr<Context> context;
public:
    Command(int i, std::shared_ptr<Context> c) : index(i), context(c) { ++objects; }
    ~Command() { --objects; }
    IFACEMETHODIMP GetTitle(IShellItemArray* items, LPWSTR* title) override try {
        if (!title) return E_POINTER;
        *title = nullptr;
        context->Update(items);
        // Explorer can reuse these COM objects after Settings changes language.
        const bool ru = index >= 0 && Russian();
        std::wstring text;
        if (index < 0) text = L"FileCompressor";
        else if (index < 5) {
            text = (ru ? L"Сжать на " : L"Reduce by ") + std::to_wstring(context->percentages[index]) + L"%";
            if (context->hasTargets) text += L"  → " + Size(context->targets[index], ru);
        } else if (index < maximumCommand) {
            auto bytes = context->fixed[index - 5];
            text = (ru ? L"До " : L"Target ") + Size(bytes, ru);
            if (context->count > 1) {
                text += ru ? L" на файл" : L" per file";
                if (bytes <= MAXULONGLONG / context->count) text += L"  → " + Size(bytes * context->count, ru);
            }
        } else if (index == maximumCommand) text = ru ? L"Максимальное сжатие" : L"Maximum compression";
        else if (index == losslessCommand) text = ru ? L"Без потерь" : L"Lossless";
        else if (index == customCommand) text = ru ? L"Другой размер…" : L"Custom size…";
        else text = ru ? L"Настройки…" : L"Settings…";
        return SHStrDupW(text.c_str(), title);
    } catch (...) { return E_OUTOFMEMORY; }

    IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* result) override try {
        if (!result) return E_POINTER;
        return SHStrDupW((Directory() + L"\\FileCompressor.exe,0").c_str(), result);
    } catch (...) { return E_OUTOFMEMORY; }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* result) override {
        if (!result) return E_POINTER;
        *result = nullptr;
        return E_NOTIMPL;
    }
    IFACEMETHODIMP GetCanonicalName(GUID* result) override {
        if (!result) return E_POINTER;
        *result = CLSID_Compressor;
        result->Data1 += index + 1;
        return S_OK;
    }
    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override {
        if (!state) return E_POINTER;
        context->Update(items);
        *state = items && !context->count ? ECS_HIDDEN : ECS_ENABLED;
        return S_OK;
    }
    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override try {
        if (index < 0) return E_NOTIMPL;
        std::wstring args;
        if (index < 5) args = L"--preset " + std::to_wstring(index);
        else if (index < maximumCommand) args = L"--target " + std::to_wstring(context->fixed[index - 5]);
        else if (index == maximumCommand) args = L"--maximum";
        else if (index == losslessCommand) args = L"--lossless";
        else if (index == settingsCommand) args = L"--settings";
        Request request;
        if (index != settingsCommand) {
            HRESULT hr = request.Save(items);
            if (FAILED(hr)) return hr;
            args += L" --selection \"" + request.path + L"\"";
        }
        auto directory = Directory();
        if (directory.empty()) return E_FAIL;
        std::wstring exe = directory + L"\\FileCompressor.exe", line = L"\"" + exe + L"\" " + args;
        STARTUPINFOW si = {sizeof(si)};
        PROCESS_INFORMATION pi = {};
        if (!CreateProcessW(exe.c_str(), line.data(), nullptr, nullptr, FALSE, 0, nullptr, directory.c_str(), &si, &pi))
            return HRESULT_FROM_WIN32(GetLastError());
        request.created = false; // The GUI now owns this request.
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return S_OK;
    } catch (...) { return E_OUTOFMEMORY; }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override {
        if (!flags) return E_POINTER;
        *flags = index < 0 ? ECF_HASSUBCOMMANDS : ECF_DEFAULT;
        return S_OK;
    }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** result) override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (index >= 0) return E_NOTIMPL;
        context->RefreshPresets();
        auto commands = Make<Enumeration>(context);
        return commands ? commands.CopyTo(result) : E_OUTOFMEMORY;
    }
};

HRESULT Enumeration::Next(ULONG count, IExplorerCommand** result, ULONG* fetched) {
    if (!result || (count != 1 && !fetched)) return E_POINTER;
    ULONG n = 0;
    while (n < count && position < commandCount) {
        auto command = Make<Command>(static_cast<int>(position), context);
        if (!command) {
            if (fetched) *fetched = n;
            return E_OUTOFMEMORY;
        }
        command.CopyTo(&result[n++]);
        ++position;
    }
    if (fetched) *fetched = n;
    return n == count ? S_OK : S_FALSE;
}

class Factory final : public RuntimeClass<RuntimeClassFlags<ClassicCom>,IClassFactory> {
public:
    Factory() { ++objects; }
    ~Factory() { --objects; }
    IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID iid, void** result) override try {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        auto command = Make<Command>(-1, std::make_shared<Context>());
        return command ? command.CopyTo(iid, result) : E_OUTOFMEMORY;
    } catch (...) { return E_OUTOFMEMORY; }
    IFACEMETHODIMP LockServer(BOOL lock) override { objects += lock ? 1 : -1; return S_OK; }
};
extern "C" HRESULT __stdcall DllGetClassObject(REFCLSID clsid, REFIID iid, void** value) {
    if (!value) return E_POINTER;
    *value = nullptr;
    if (clsid != CLSID_Compressor) return CLASS_E_CLASSNOTAVAILABLE;
    auto factory = Make<Factory>();
    return factory ? factory.CopyTo(iid, value) : E_OUTOFMEMORY;
}
extern "C" HRESULT __stdcall DllCanUnloadNow() { return objects == 0 ? S_OK : S_FALSE; }
BOOL WINAPI DllMain(HINSTANCE h, DWORD reason, LPVOID) {
    // The static CRT (/MT) needs thread attach and detach notifications.
    if (reason == DLL_PROCESS_ATTACH) moduleHandle = h;
    return TRUE;
}
