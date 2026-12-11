#include <cstdlib>
#include <initializer_list>
#include <iostream>
#include <string>
#include <vector>

#include "wxnote/TextFile.h"

namespace {

#define CHECK(expression)                                                                  \
    do {                                                                                   \
        if (!(expression)) {                                                               \
            std::cerr << "FAILED: " #expression << " (" << __FILE__ << ":" << __LINE__     \
                      << ")\n";                                                            \
            std::exit(1);                                                                  \
        }                                                                                  \
    } while (false)

std::vector<uint8_t> Bytes(std::initializer_list<int> values) {
    std::vector<uint8_t> bytes;
    bytes.reserve(values.size());
    for (const int value : values) {
        bytes.push_back(static_cast<uint8_t>(value));
    }
    return bytes;
}

void TestDetection() {
    CHECK(wxnote::DetectEncoding(Bytes({'h', 'i'})) == wxnote::TextEncoding::Utf8);
    CHECK(wxnote::DetectEncoding(Bytes({0xEF, 0xBB, 0xBF, 'h', 'i'})) ==
          wxnote::TextEncoding::Utf8Bom);
    CHECK(wxnote::DetectEncoding(Bytes({0xFF, 0xFE, 'h', 0, 'i', 0})) ==
          wxnote::TextEncoding::Utf16LE);
    CHECK(wxnote::DetectEncoding(Bytes({0xFE, 0xFF, 0, 'h', 0, 'i'})) ==
          wxnote::TextEncoding::Utf16BE);
    CHECK(wxnote::DetectEncoding(Bytes({0xC3, 0x28})) == wxnote::TextEncoding::Ansi);
    CHECK(wxnote::DetectEncoding(Bytes({})) == wxnote::TextEncoding::Utf8);

    CHECK(wxnote::IsValidUtf8(Bytes({})));
    CHECK(wxnote::IsValidUtf8(Bytes({0xE4, 0xBD, 0xA0, 0xE5, 0xA5, 0xBD})));
    CHECK(!wxnote::IsValidUtf8(Bytes({0xE4, 0xBD})));
    CHECK(!wxnote::IsValidUtf8(Bytes({0xED, 0xA0, 0x80})));
    CHECK(!wxnote::IsValidUtf8(Bytes({0xF4, 0x90, 0x80, 0x80})));
}

void TestDecode() {
    wxnote::DecodedText decoded;

    CHECK(wxnote::DecodeText(Bytes({0xEF, 0xBB, 0xBF, 'h', 'i'}), &decoded));
    CHECK(decoded.encoding == wxnote::TextEncoding::Utf8Bom);
    CHECK(decoded.text == L"hi");
    CHECK(decoded.lineEnding == wxnote::LineEnding::Crlf);

    CHECK(wxnote::DecodeText(Bytes({0xFF, 0xFE, 'h', 0, 'i', 0}), &decoded));
    CHECK(decoded.encoding == wxnote::TextEncoding::Utf16LE);
    CHECK(decoded.text == L"hi");

    CHECK(wxnote::DecodeText(Bytes({0xFE, 0xFF, 0, 'h', 0, 'i'}), &decoded));
    CHECK(decoded.encoding == wxnote::TextEncoding::Utf16BE);
    CHECK(decoded.text == L"hi");

    CHECK(wxnote::DecodeText(Bytes({}), &decoded));
    CHECK(decoded.encoding == wxnote::TextEncoding::Utf8);
    CHECK(decoded.text.empty());
    CHECK(decoded.lineEnding == wxnote::LineEnding::Crlf);

    // A BOM-declared UTF-8 file with malformed bytes must not open empty.
    CHECK(wxnote::DecodeText(Bytes({0xEF, 0xBB, 0xBF, 0xC3, 0x28}), &decoded));
    CHECK(decoded.encoding == wxnote::TextEncoding::Utf8Bom);
    CHECK(!decoded.text.empty());
}

void TestLineEndings() {
    CHECK(wxnote::DetectLineEnding(L"a\r\nb") == wxnote::LineEnding::Crlf);
    CHECK(wxnote::DetectLineEnding(L"a\nb") == wxnote::LineEnding::Lf);
    CHECK(wxnote::DetectLineEnding(L"a\rb") == wxnote::LineEnding::Cr);
    CHECK(wxnote::DetectLineEnding(L"a\r\nb\nc\rd") == wxnote::LineEnding::Crlf);
    CHECK(wxnote::DetectLineEnding(L"plain") == wxnote::LineEnding::Crlf);

    CHECK(wxnote::NormalizeToCrlf(L"a\nb\rc\r\nd") == L"a\r\nb\r\nc\r\nd");
    CHECK(wxnote::ConvertLineEnding(L"a\r\nb", wxnote::LineEnding::Lf) == L"a\nb");
    CHECK(wxnote::ConvertLineEnding(L"a\r\nb", wxnote::LineEnding::Cr) == L"a\rb");
    CHECK(wxnote::ConvertLineEnding(L"a\r\nb", wxnote::LineEnding::Crlf) == L"a\r\nb");
}

void TestEncode() {
    const std::wstring text = L"hi\r\n你好";
    std::vector<uint8_t> bytes;
    wxnote::DecodedText decoded;

    CHECK(wxnote::EncodeText(text, wxnote::TextEncoding::Utf8, wxnote::LineEnding::Crlf, &bytes));
    CHECK(bytes.size() >= 2);
    CHECK(!(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes.size() >= 3 && bytes[2] == 0xBF));
    CHECK(wxnote::DecodeText(bytes, &decoded));
    CHECK(decoded.text == text);
    CHECK(decoded.encoding == wxnote::TextEncoding::Utf8);

    CHECK(wxnote::EncodeText(text, wxnote::TextEncoding::Utf8Bom, wxnote::LineEnding::Crlf, &bytes));
    CHECK(bytes.size() >= 3);
    CHECK(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
    CHECK(wxnote::DecodeText(bytes, &decoded));
    CHECK(decoded.text == text);

    CHECK(wxnote::EncodeText(text, wxnote::TextEncoding::Utf16LE, wxnote::LineEnding::Crlf, &bytes));
    CHECK(bytes.size() >= 2);
    CHECK(bytes[0] == 0xFF && bytes[1] == 0xFE);
    CHECK(wxnote::DecodeText(bytes, &decoded));
    CHECK(decoded.text == text);

    CHECK(wxnote::EncodeText(text, wxnote::TextEncoding::Utf16BE, wxnote::LineEnding::Crlf, &bytes));
    CHECK(bytes.size() >= 2);
    CHECK(bytes[0] == 0xFE && bytes[1] == 0xFF);
    CHECK(wxnote::DecodeText(bytes, &decoded));
    CHECK(decoded.text == text);

    CHECK(wxnote::EncodeText(L"a\r\nb", wxnote::TextEncoding::Utf8, wxnote::LineEnding::Lf, &bytes));
    CHECK(wxnote::DecodeText(bytes, &decoded));
    CHECK(decoded.lineEnding == wxnote::LineEnding::Lf);
    CHECK(decoded.text == L"a\r\nb");

    CHECK(wxnote::CanEncode(L"abc", wxnote::TextEncoding::Ansi));
    CHECK(wxnote::CanEncode(L"你好", wxnote::TextEncoding::Utf8));
    CHECK(wxnote::CanEncode(L"你好", wxnote::TextEncoding::Utf8Bom));
    CHECK(wxnote::CanEncode(L"你好", wxnote::TextEncoding::Utf16LE));
    CHECK(wxnote::CanEncode(L"你好", wxnote::TextEncoding::Utf16BE));

    CHECK(wxnote::EncodeText(L"", wxnote::TextEncoding::Utf8, wxnote::LineEnding::Crlf, &bytes));
    CHECK(bytes.empty());
    CHECK(wxnote::EncodeText(L"", wxnote::TextEncoding::Utf8Bom, wxnote::LineEnding::Crlf, &bytes));
    CHECK(bytes.size() == 3);
    CHECK(wxnote::DecodeText(bytes, &decoded));
    CHECK(decoded.text.empty());
    CHECK(decoded.encoding == wxnote::TextEncoding::Utf8Bom);
}

void TestSanitize() {
    std::wstring input;
    input.push_back(L'a');
    input.push_back(L'\0');
    input.push_back(L'b');
    CHECK(wxnote::SanitizeText(input) == L"a�b");

    std::wstring lone;
    lone.push_back(static_cast<wchar_t>(0xD800));
    CHECK(wxnote::SanitizeText(lone) == L"�");

    std::wstring pair;
    pair.push_back(static_cast<wchar_t>(0xD83D));
    pair.push_back(static_cast<wchar_t>(0xDE00));
    CHECK(wxnote::SanitizeText(pair) == pair);
}

void TestNames() {
    CHECK(std::wstring(wxnote::EncodingName(wxnote::TextEncoding::Utf8)) == L"UTF-8");
    CHECK(std::wstring(wxnote::EncodingName(wxnote::TextEncoding::Utf8Bom)) == L"UTF-8 BOM");
    CHECK(std::wstring(wxnote::LineEndingName(wxnote::LineEnding::Crlf)) == L"Windows (CRLF)");
    CHECK(std::wstring(wxnote::LineEndingName(wxnote::LineEnding::Lf)) == L"Unix (LF)");
    CHECK(std::wstring(wxnote::LineEndingName(wxnote::LineEnding::Cr)) == L"Mac (CR)");
}

} // namespace

int main() {
    TestDetection();
    TestDecode();
    TestLineEndings();
    TestEncode();
    TestSanitize();
    TestNames();
    std::cout << "Note tests passed\n";
    return 0;
}
