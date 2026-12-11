#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace wxnote {

enum class TextEncoding {
    Ansi,
    Utf8,
    Utf8Bom,
    Utf16LE,
    Utf16BE,
};

enum class LineEnding {
    Crlf,
    Lf,
    Cr,
};

struct DecodedText {
    std::wstring text; // sanitized and normalized to CRLF
    TextEncoding encoding = TextEncoding::Utf8;
    LineEnding lineEnding = LineEnding::Crlf;
};

bool IsValidUtf8(const std::vector<uint8_t>& bytes);
TextEncoding DetectEncoding(const std::vector<uint8_t>& bytes);
LineEnding DetectLineEnding(const std::wstring& text);

std::wstring NormalizeToCrlf(const std::wstring& text);
std::wstring ConvertLineEnding(const std::wstring& text, LineEnding ending);

bool DecodeText(const std::vector<uint8_t>& bytes, DecodedText* out);
bool EncodeText(
    const std::wstring& text,
    TextEncoding encoding,
    LineEnding ending,
    std::vector<uint8_t>* out);
bool CanEncode(const std::wstring& text, TextEncoding encoding);

std::wstring SanitizeText(std::wstring text);

const wchar_t* EncodingName(TextEncoding encoding);
const wchar_t* LineEndingName(LineEnding ending);

} // namespace wxnote
