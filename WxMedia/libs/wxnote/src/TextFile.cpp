#include "wxnote/TextFile.h"

#include <windows.h>

#include <climits>
#include <new>
#include <utility>

namespace {

constexpr uint8_t kUtf8Bom[] = {0xEF, 0xBB, 0xBF};
constexpr uint8_t kUtf16LeBom[] = {0xFF, 0xFE};
constexpr uint8_t kUtf16BeBom[] = {0xFE, 0xFF};

bool StartsWith(const std::vector<uint8_t>& bytes, const uint8_t* prefix, size_t size) {
    if (bytes.size() < size) {
        return false;
    }
    for (size_t i = 0; i < size; ++i) {
        if (bytes[i] != prefix[i]) {
            return false;
        }
    }
    return true;
}

size_t BomSize(wxnote::TextEncoding encoding) {
    switch (encoding) {
    case wxnote::TextEncoding::Utf8Bom:
        return 3;
    case wxnote::TextEncoding::Utf16LE:
    case wxnote::TextEncoding::Utf16BE:
        return 2;
    default:
        return 0;
    }
}

std::wstring DecodeMultiByte(
    const uint8_t* data,
    size_t size,
    UINT codePage,
    DWORD flags) {
    if (size == 0) {
        return {};
    }
    if (size > static_cast<size_t>(INT_MAX)) {
        return {};
    }
    const int length = MultiByteToWideChar(
        codePage,
        flags,
        reinterpret_cast<const char*>(data),
        static_cast<int>(size),
        nullptr,
        0);
    if (length <= 0) {
        return {};
    }
    std::wstring text(static_cast<size_t>(length), L'\0');
    const int written = MultiByteToWideChar(
        codePage,
        flags,
        reinterpret_cast<const char*>(data),
        static_cast<int>(size),
        text.data(),
        length);
    if (written != length) {
        return {};
    }
    return text;
}

std::wstring DecodeWithEncoding(
    const std::vector<uint8_t>& bytes,
    wxnote::TextEncoding encoding) {
    const size_t offset = BomSize(encoding);
    if (bytes.size() < offset) {
        return {};
    }
    const uint8_t* data = bytes.data() + offset;
    const size_t size = bytes.size() - offset;

    switch (encoding) {
    case wxnote::TextEncoding::Ansi:
        return DecodeMultiByte(data, size, CP_ACP, 0);
    case wxnote::TextEncoding::Utf8:
    case wxnote::TextEncoding::Utf8Bom: {
        std::wstring text = DecodeMultiByte(data, size, CP_UTF8, MB_ERR_INVALID_CHARS);
        if (text.empty() && size > 0) {
            // A BOM-declared UTF-8 file with malformed bytes: keep the content
            // with replacement characters instead of silently opening empty.
            text = DecodeMultiByte(data, size, CP_UTF8, 0);
        }
        return text;
    }
    case wxnote::TextEncoding::Utf16LE:
    case wxnote::TextEncoding::Utf16BE: {
        std::wstring text;
        text.reserve(size / 2 + (size % 2));
        for (size_t i = 0; i + 1 < size; i += 2) {
            const uint16_t unit = encoding == wxnote::TextEncoding::Utf16LE
                ? static_cast<uint16_t>(data[i] | (data[i + 1] << 8))
                : static_cast<uint16_t>((data[i] << 8) | data[i + 1]);
            text.push_back(static_cast<wchar_t>(unit));
        }
        if (size % 2 != 0) {
            text.push_back(static_cast<wchar_t>(0xFFFD));
        }
        return text;
    }
    }
    return {};
}

bool EncodeMultiByte(
    const std::wstring& text,
    UINT codePage,
    DWORD flags,
    bool detectDefault,
    std::vector<uint8_t>* out) {
    if (text.empty()) {
        out->clear();
        return true;
    }
    if (text.size() > static_cast<size_t>(INT_MAX)) {
        return false;
    }

    BOOL usedDefault = FALSE;
    const int length = WideCharToMultiByte(
        codePage,
        flags,
        text.data(),
        static_cast<int>(text.size()),
        nullptr,
        0,
        nullptr,
        detectDefault ? &usedDefault : nullptr);
    if (length <= 0 || usedDefault) {
        return false;
    }

    std::vector<uint8_t> bytes(static_cast<size_t>(length));
    const int written = WideCharToMultiByte(
        codePage,
        flags,
        text.data(),
        static_cast<int>(text.size()),
        reinterpret_cast<char*>(bytes.data()),
        length,
        nullptr,
        detectDefault ? &usedDefault : nullptr);
    if (written != length || usedDefault) {
        return false;
    }
    *out = std::move(bytes);
    return true;
}

} // namespace

namespace wxnote {

bool IsValidUtf8(const std::vector<uint8_t>& bytes) {
    size_t i = 0;
    const size_t size = bytes.size();
    while (i < size) {
        const uint8_t lead = bytes[i];
        if (lead <= 0x7F) {
            ++i;
            continue;
        }

        size_t continuation = 0;
        uint8_t secondLow = 0x80;
        uint8_t secondHigh = 0xBF;
        if (lead >= 0xC2 && lead <= 0xDF) {
            continuation = 1;
        } else if (lead == 0xE0) {
            continuation = 2;
            secondLow = 0xA0;
        } else if (lead >= 0xE1 && lead <= 0xEC) {
            continuation = 2;
        } else if (lead == 0xED) {
            continuation = 2;
            secondHigh = 0x9F;
        } else if (lead >= 0xEE && lead <= 0xEF) {
            continuation = 2;
        } else if (lead == 0xF0) {
            continuation = 3;
            secondLow = 0x90;
        } else if (lead >= 0xF1 && lead <= 0xF3) {
            continuation = 3;
        } else if (lead == 0xF4) {
            continuation = 3;
            secondHigh = 0x8F;
        } else {
            return false;
        }

        if (i + continuation >= size) {
            return false;
        }
        if (bytes[i + 1] < secondLow || bytes[i + 1] > secondHigh) {
            return false;
        }
        for (size_t j = 2; j <= continuation; ++j) {
            if (bytes[i + j] < 0x80 || bytes[i + j] > 0xBF) {
                return false;
            }
        }
        i += continuation + 1;
    }
    return true;
}

TextEncoding DetectEncoding(const std::vector<uint8_t>& bytes) {
    if (StartsWith(bytes, kUtf8Bom, sizeof(kUtf8Bom))) {
        return TextEncoding::Utf8Bom;
    }
    if (StartsWith(bytes, kUtf16LeBom, sizeof(kUtf16LeBom))) {
        return TextEncoding::Utf16LE;
    }
    if (StartsWith(bytes, kUtf16BeBom, sizeof(kUtf16BeBom))) {
        return TextEncoding::Utf16BE;
    }
    if (IsValidUtf8(bytes)) {
        return TextEncoding::Utf8;
    }
    return TextEncoding::Ansi;
}

LineEnding DetectLineEnding(const std::wstring& text) {
    size_t crlf = 0;
    size_t lf = 0;
    size_t cr = 0;
    for (size_t i = 0; i < text.size(); ++i) {
        if (text[i] == L'\r') {
            if (i + 1 < text.size() && text[i + 1] == L'\n') {
                ++crlf;
                ++i;
            } else {
                ++cr;
            }
        } else if (text[i] == L'\n') {
            ++lf;
        }
    }

    if (crlf == 0 && lf == 0 && cr == 0) {
        return LineEnding::Crlf;
    }
    if (crlf >= lf && crlf >= cr) {
        return LineEnding::Crlf;
    }
    if (lf >= cr) {
        return LineEnding::Lf;
    }
    return LineEnding::Cr;
}

std::wstring ConvertLineEnding(const std::wstring& text, LineEnding ending) {
    const wchar_t* target = L"\r\n";
    switch (ending) {
    case LineEnding::Lf:
        target = L"\n";
        break;
    case LineEnding::Cr:
        target = L"\r";
        break;
    case LineEnding::Crlf:
    default:
        target = L"\r\n";
        break;
    }

    std::wstring result;
    result.reserve(text.size());
    for (size_t i = 0; i < text.size(); ++i) {
        const wchar_t ch = text[i];
        if (ch == L'\r') {
            if (i + 1 < text.size() && text[i + 1] == L'\n') {
                ++i;
            }
            result.append(target);
        } else if (ch == L'\n') {
            result.append(target);
        } else {
            result.push_back(ch);
        }
    }
    return result;
}

std::wstring NormalizeToCrlf(const std::wstring& text) {
    return ConvertLineEnding(text, LineEnding::Crlf);
}

std::wstring SanitizeText(std::wstring text) {
    std::wstring result;
    result.reserve(text.size());
    for (size_t i = 0; i < text.size(); ++i) {
        const wchar_t ch = text[i];
        if (ch == L'\0') {
            result.push_back(static_cast<wchar_t>(0xFFFD));
            continue;
        }
        if (ch >= 0xD800 && ch <= 0xDBFF) {
            if (i + 1 < text.size() && text[i + 1] >= 0xDC00 && text[i + 1] <= 0xDFFF) {
                result.push_back(ch);
                result.push_back(text[++i]);
            } else {
                result.push_back(static_cast<wchar_t>(0xFFFD));
            }
            continue;
        }
        if (ch >= 0xDC00 && ch <= 0xDFFF) {
            result.push_back(static_cast<wchar_t>(0xFFFD));
            continue;
        }
        result.push_back(ch);
    }
    return result;
}

bool DecodeText(const std::vector<uint8_t>& bytes, DecodedText* out) {
    if (!out) {
        return false;
    }
    try {
        DecodedText decoded;
        decoded.encoding = DetectEncoding(bytes);
        std::wstring raw = DecodeWithEncoding(bytes, decoded.encoding);
        decoded.lineEnding = DetectLineEnding(raw);
        decoded.text = NormalizeToCrlf(SanitizeText(std::move(raw)));
        *out = std::move(decoded);
        return true;
    } catch (const std::bad_alloc&) {
        return false;
    }
}

bool EncodeText(
    const std::wstring& text,
    TextEncoding encoding,
    LineEnding ending,
    std::vector<uint8_t>* out) {
    if (!out) {
        return false;
    }
    try {
        const std::wstring normalized = ConvertLineEnding(text, ending);
        std::vector<uint8_t> bytes;

        switch (encoding) {
        case TextEncoding::Ansi:
            if (!EncodeMultiByte(normalized, CP_ACP, WC_NO_BEST_FIT_CHARS, true, &bytes)) {
                return false;
            }
            break;
        case TextEncoding::Utf8:
        case TextEncoding::Utf8Bom:
            if (!EncodeMultiByte(normalized, CP_UTF8, WC_ERR_INVALID_CHARS, false, &bytes)) {
                return false;
            }
            if (encoding == TextEncoding::Utf8Bom) {
                bytes.insert(bytes.begin(), kUtf8Bom, kUtf8Bom + sizeof(kUtf8Bom));
            }
            break;
        case TextEncoding::Utf16LE:
        case TextEncoding::Utf16BE: {
            bytes.reserve(2 + normalized.size() * 2);
            if (encoding == TextEncoding::Utf16LE) {
                bytes.push_back(kUtf16LeBom[0]);
                bytes.push_back(kUtf16LeBom[1]);
            } else {
                bytes.push_back(kUtf16BeBom[0]);
                bytes.push_back(kUtf16BeBom[1]);
            }
            for (const wchar_t ch : normalized) {
                const uint16_t unit = static_cast<uint16_t>(ch);
                if (encoding == TextEncoding::Utf16LE) {
                    bytes.push_back(static_cast<uint8_t>(unit & 0xFF));
                    bytes.push_back(static_cast<uint8_t>((unit >> 8) & 0xFF));
                } else {
                    bytes.push_back(static_cast<uint8_t>((unit >> 8) & 0xFF));
                    bytes.push_back(static_cast<uint8_t>(unit & 0xFF));
                }
            }
            break;
        }
        default:
            return false;
        }

        *out = std::move(bytes);
        return true;
    } catch (const std::bad_alloc&) {
        return false;
    }
}

bool CanEncode(const std::wstring& text, TextEncoding encoding) {
    std::vector<uint8_t> bytes;
    if (!EncodeText(text, encoding, LineEnding::Crlf, &bytes)) {
        return false;
    }
    try {
        return DecodeWithEncoding(bytes, encoding) == NormalizeToCrlf(text);
    } catch (const std::bad_alloc&) {
        return false;
    }
}

const wchar_t* EncodingName(TextEncoding encoding) {
    switch (encoding) {
    case TextEncoding::Ansi:
        return L"ANSI";
    case TextEncoding::Utf8:
        return L"UTF-8";
    case TextEncoding::Utf8Bom:
        return L"UTF-8 BOM";
    case TextEncoding::Utf16LE:
        return L"UTF-16 LE";
    case TextEncoding::Utf16BE:
        return L"UTF-16 BE";
    }
    return L"UTF-8";
}

const wchar_t* LineEndingName(LineEnding ending) {
    switch (ending) {
    case LineEnding::Crlf:
        return L"Windows (CRLF)";
    case LineEnding::Lf:
        return L"Unix (LF)";
    case LineEnding::Cr:
        return L"Mac (CR)";
    }
    return L"Windows (CRLF)";
}

} // namespace wxnote
