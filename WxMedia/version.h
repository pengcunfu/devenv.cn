#pragma once

// Single source of truth for VERSIONINFO across WxImage / WxMusic / WxVideo / WxNote.
// Change these macros once; rebuild to sync file properties.

#define WXMEDIA_VERSION_MAJOR 0
#define WXMEDIA_VERSION_MINOR 1
#define WXMEDIA_VERSION_PATCH 0
#define WXMEDIA_VERSION_BUILD 0

#define WXMEDIA_FILEVERSION \
    WXMEDIA_VERSION_MAJOR, WXMEDIA_VERSION_MINOR, WXMEDIA_VERSION_PATCH, WXMEDIA_VERSION_BUILD

#define WXMEDIA_VERSION_STRING "0.1.0.0"
#define WXMEDIA_PRODUCT_NAME "WxMedia"
