#pragma once

#include <cstddef>

namespace wxcore {

struct AssociationFormat {
    const wchar_t* extension;
    const wchar_t* progId;
    const wchar_t* name;
    const wchar_t* mime;
    int iconIndex;
};

struct AssociationApp {
    const wchar_t* applicationName;
    const wchar_t* executableName;
    const wchar_t* description;
    const wchar_t* perceivedType;
    const AssociationFormat* formats;
    size_t formatCount;
};

namespace FileAssociation {
bool RegisterAll(const AssociationApp& app);
void SetDefaultWhereUnset(const AssociationApp& app);
void UnregisterAll(const AssociationApp& app);
void OpenDefaultAppsSettings();
} // namespace FileAssociation

} // namespace wxcore
