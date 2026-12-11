#include "wxcore/FileAssociation.h"

#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>

#include <cwchar>
#include <string>

namespace {

std::wstring ExecutablePath() {
    wchar_t buffer[MAX_PATH] = {};
    const DWORD length = GetModuleFileNameW(nullptr, buffer, static_cast<DWORD>(_countof(buffer)));
    if (length == 0 || length >= _countof(buffer)) {
        return {};
    }
    return std::wstring(buffer, length);
}

bool SetString(const std::wstring& subKey, const wchar_t* valueName, const std::wstring& value) {
    HKEY key = nullptr;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, subKey.c_str(), 0, nullptr, 0, KEY_WRITE, nullptr, &key, nullptr) != ERROR_SUCCESS) {
        return false;
    }
    const DWORD bytes = static_cast<DWORD>((value.size() + 1) * sizeof(wchar_t));
    const LONG result = RegSetValueExW(
        key, valueName, 0, REG_SZ,
        reinterpret_cast<const BYTE*>(value.c_str()), bytes);
    RegCloseKey(key);
    return result == ERROR_SUCCESS;
}

bool DeleteTree(const std::wstring& subKey) {
    return RegDeleteTreeW(HKEY_CURRENT_USER, subKey.c_str()) == ERROR_SUCCESS;
}

std::wstring IconReference(const std::wstring& exe, int index) {
    return L"\"" + exe + L"\"," + std::to_wstring(-index);
}

std::wstring OpenCommand(const std::wstring& exe) {
    return L"\"" + exe + L"\" \"%1\"";
}

std::wstring CapabilitiesPath(const wxcore::AssociationApp& app) {
    return L"Software\\" + std::wstring(app.applicationName) + L"\\Capabilities";
}

} // namespace

namespace wxcore::FileAssociation {

bool RegisterAll(const AssociationApp& app) {
    const std::wstring exe = ExecutablePath();
    if (exe.empty() || !app.applicationName || !app.executableName) {
        return false;
    }

    const std::wstring classes = L"Software\\Classes\\";
    bool ok = true;

    for (size_t i = 0; i < app.formatCount; ++i) {
        const AssociationFormat& format = app.formats[i];
        const std::wstring progId = classes + format.progId;
        ok = SetString(progId, nullptr, format.name) && ok;
        ok = SetString(progId, L"FriendlyTypeName", format.name) && ok;
        ok = SetString(progId, L"PerceivedType", app.perceivedType ? app.perceivedType : L"audio") && ok;
        ok = SetString(progId, L"Content Type", format.mime) && ok;
        ok = SetString(progId + L"\\DefaultIcon", nullptr, IconReference(exe, format.iconIndex)) && ok;

        const std::wstring command = OpenCommand(exe);
        ok = SetString(progId + L"\\shell\\open\\command", nullptr, command) && ok;
        if (app.perceivedType &&
            (wcscmp(app.perceivedType, L"audio") == 0 ||
             wcscmp(app.perceivedType, L"video") == 0)) {
            ok = SetString(progId + L"\\shell\\play\\command", nullptr, command) && ok;
        }

        const std::wstring openWith = classes + format.extension + L"\\OpenWithProgids";
        ok = SetString(openWith, format.progId, L"") && ok;
    }

    const std::wstring appKey = classes + L"Applications\\" + app.executableName;
    ok = SetString(appKey, L"FriendlyAppName", app.applicationName) && ok;
    ok = SetString(appKey + L"\\DefaultIcon", nullptr, IconReference(exe, 1)) && ok;
    ok = SetString(appKey + L"\\shell\\open\\command", nullptr, OpenCommand(exe)) && ok;
    for (size_t i = 0; i < app.formatCount; ++i) {
        ok = SetString(appKey + L"\\SupportedTypes", app.formats[i].extension, L"") && ok;
    }

    const std::wstring capabilities = CapabilitiesPath(app);
    ok = SetString(capabilities, L"ApplicationName", app.applicationName) && ok;
    ok = SetString(capabilities, L"ApplicationDescription", app.description ? app.description : L"") && ok;
    ok = SetString(capabilities, L"ApplicationIcon", IconReference(exe, 1)) && ok;
    for (size_t i = 0; i < app.formatCount; ++i) {
        ok = SetString(capabilities + L"\\FileAssociations", app.formats[i].extension, app.formats[i].progId) && ok;
    }
    ok = SetString(L"Software\\RegisteredApplications", app.applicationName,
                   L"Software\\" + std::wstring(app.applicationName) + L"\\Capabilities") && ok;

    SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, nullptr, nullptr);
    return ok;
}

void SetDefaultWhereUnset(const AssociationApp& app) {
    const std::wstring classes = L"Software\\Classes\\";
    for (size_t i = 0; i < app.formatCount; ++i) {
        const AssociationFormat& format = app.formats[i];
        const std::wstring userChoice =
            L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts\\" +
            std::wstring(format.extension) + L"\\UserChoice";
        HKEY choiceKey = nullptr;
        const bool hasChoice =
            RegOpenKeyExW(HKEY_CURRENT_USER, userChoice.c_str(), 0, KEY_READ, &choiceKey) == ERROR_SUCCESS;
        if (choiceKey) {
            RegCloseKey(choiceKey);
        }
        if (!hasChoice) {
            SetString(classes + format.extension, nullptr, format.progId);
        }
    }
    SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, nullptr, nullptr);
}

void UnregisterAll(const AssociationApp& app) {
    const std::wstring classes = L"Software\\Classes\\";
    for (size_t i = 0; i < app.formatCount; ++i) {
        const AssociationFormat& format = app.formats[i];
        DeleteTree(classes + format.progId);

        const std::wstring openWith = classes + format.extension + L"\\OpenWithProgids";
        HKEY key = nullptr;
        if (RegOpenKeyExW(HKEY_CURRENT_USER, openWith.c_str(), 0, KEY_SET_VALUE, &key) == ERROR_SUCCESS) {
            RegDeleteValueW(key, format.progId);
            RegCloseKey(key);
        }

        const std::wstring extensionKey = classes + format.extension;
        if (RegOpenKeyExW(HKEY_CURRENT_USER, extensionKey.c_str(), 0, KEY_READ | KEY_SET_VALUE, &key) == ERROR_SUCCESS) {
            wchar_t current[128] = {};
            DWORD size = sizeof(current);
            DWORD type = 0;
            if (RegQueryValueExW(key, nullptr, nullptr, &type, reinterpret_cast<LPBYTE>(current), &size) == ERROR_SUCCESS &&
                type == REG_SZ &&
                wcscmp(current, format.progId) == 0) {
                RegDeleteValueW(key, nullptr);
            }
            RegCloseKey(key);
        }
    }

    DeleteTree(classes + L"Applications\\" + app.executableName);
    DeleteTree(CapabilitiesPath(app));

    HKEY registered = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, L"Software\\RegisteredApplications", 0, KEY_SET_VALUE, &registered) == ERROR_SUCCESS) {
        RegDeleteValueW(registered, app.applicationName);
        RegCloseKey(registered);
    }
    SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, nullptr, nullptr);
}

void OpenDefaultAppsSettings() {
    ShellExecuteW(nullptr, L"open", L"ms-settings:defaultapps", nullptr, nullptr, SW_SHOWNORMAL);
}

} // namespace wxcore::FileAssociation
