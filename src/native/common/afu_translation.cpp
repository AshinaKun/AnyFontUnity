#include "afu_translation.h"

#include <windows.h>
#include <wininet.h>

#include <cctype>
#include <cstdio>
#include <utility>
#include <vector>

#include "afu_contracts.h"
#include "afu_logger.h"
#include "afu_utf8.h"

namespace afu {
namespace {

struct GlossaryEntry {
    const char* source;
    const char* mongolian;
};

constexpr GlossaryEntry kBuiltInGlossary[] = {
#include "afu_mongolian_glossary.inc"
};

bool IsSpace(char c) {
    return c == ' ' || c == '\t' || c == '\r' || c == '\n';
}

// Splits one CSV record (handles quoted fields and "" escapes).
std::vector<std::string> ParseCsvRecord(const std::string& line) {
    std::vector<std::string> fields;
    std::string cur;
    bool inQuotes = false;
    for (size_t i = 0; i < line.size(); ++i) {
        char c = line[i];
        if (inQuotes) {
            if (c == '"') {
                if (i + 1 < line.size() && line[i + 1] == '"') {
                    cur += '"';
                    ++i;
                } else {
                    inQuotes = false;
                }
            } else {
                cur += c;
            }
        } else if (c == '"') {
            inQuotes = true;
        } else if (c == ',') {
            fields.push_back(cur);
            cur.clear();
        } else {
            cur += c;
        }
    }
    fields.push_back(cur);
    return fields;
}

std::string Trim(const std::string& s) {
    size_t b = 0;
    size_t e = s.size();
    while (b < e && IsSpace(s[b])) ++b;
    while (e > b && IsSpace(s[e - 1])) --e;
    return s.substr(b, e - b);
}

bool ReadWholeFileUtf8(const std::wstring& path, std::string& out) {
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr,
                           OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) {
        return false;
    }
    LARGE_INTEGER size{};
    if (!GetFileSizeEx(h, &size) || size.QuadPart < 0 || size.QuadPart > 64 * 1024 * 1024) {
        CloseHandle(h);
        return false;
    }
    out.resize(static_cast<size_t>(size.QuadPart));
    DWORD read = 0;
    bool ok = out.empty() ||
              (ReadFile(h, out.data(), static_cast<DWORD>(out.size()), &read, nullptr) &&
               read == out.size());
    CloseHandle(h);
    if (!ok) {
        return false;
    }
    // Strip UTF-8 BOM.
    if (out.size() >= 3 && static_cast<unsigned char>(out[0]) == 0xEF &&
        static_cast<unsigned char>(out[1]) == 0xBB && static_cast<unsigned char>(out[2]) == 0xBF) {
        out.erase(0, 3);
    }
    return true;
}

// Minimal JSON string unescape for flat {"k": "v"} dictionaries.
bool ParseJsonString(const std::string& s, size_t& pos, std::string& out) {
    if (pos >= s.size() || s[pos] != '"') {
        return false;
    }
    ++pos;
    out.clear();
    while (pos < s.size()) {
        char c = s[pos++];
        if (c == '"') {
            return true;
        }
        if (c == '\\' && pos < s.size()) {
            char e = s[pos++];
            switch (e) {
                case 'n': out += '\n'; break;
                case 't': out += '\t'; break;
                case 'r': out += '\r'; break;
                case 'b': out += '\b'; break;
                case 'f': out += '\f'; break;
                case '/': out += '/'; break;
                case '\\': out += '\\'; break;
                case '"': out += '"'; break;
                case 'u': {
                    if (pos + 4 > s.size()) return false;
                    auto hex = [](char h) -> int {
                        if (h >= '0' && h <= '9') return h - '0';
                        if (h >= 'a' && h <= 'f') return h - 'a' + 10;
                        if (h >= 'A' && h <= 'F') return h - 'A' + 10;
                        return -1;
                    };
                    int cp = 0;
                    for (int i = 0; i < 4; ++i) {
                        int v = hex(s[pos++]);
                        if (v < 0) return false;
                        cp = cp * 16 + v;
                    }
                    // Surrogate pair.
                    if (cp >= 0xD800 && cp <= 0xDBFF && pos + 6 <= s.size() &&
                        s[pos] == '\\' && s[pos + 1] == 'u') {
                        int lo = 0;
                        bool okLo = true;
                        for (int i = 0; i < 4; ++i) {
                            int v = hex(s[pos + 2 + i]);
                            if (v < 0) { okLo = false; break; }
                            lo = lo * 16 + v;
                        }
                        if (okLo && lo >= 0xDC00 && lo <= 0xDFFF) {
                            cp = 0x10000 + ((cp - 0xD800) << 10) + (lo - 0xDC00);
                            pos += 6;
                        }
                    }
                    // Encode UTF-8.
                    if (cp < 0x80) {
                        out += static_cast<char>(cp);
                    } else if (cp < 0x800) {
                        out += static_cast<char>(0xC0 | (cp >> 6));
                        out += static_cast<char>(0x80 | (cp & 0x3F));
                    } else if (cp < 0x10000) {
                        out += static_cast<char>(0xE0 | (cp >> 12));
                        out += static_cast<char>(0x80 | ((cp >> 6) & 0x3F));
                        out += static_cast<char>(0x80 | (cp & 0x3F));
                    } else {
                        out += static_cast<char>(0xF0 | (cp >> 18));
                        out += static_cast<char>(0x80 | ((cp >> 12) & 0x3F));
                        out += static_cast<char>(0x80 | ((cp >> 6) & 0x3F));
                        out += static_cast<char>(0x80 | (cp & 0x3F));
                    }
                    break;
                }
                default: out += e; break;
            }
        } else {
            out += c;
        }
    }
    return false;
}

void SkipJsonSpace(const std::string& s, size_t& pos) {
    while (pos < s.size() && IsSpace(s[pos])) ++pos;
}

// Strips leading/trailing rich-text tags like <b>, <color=#fff>, </size>.
// Returns prefix/suffix so they can be re-applied around the translation.
void SplitRichTextWrapper(const std::string& text, std::string& prefix,
                          std::string& core, std::string& suffix) {
    size_t b = 0;
    size_t e = text.size();
    while (b < e && IsSpace(text[b])) ++b;
    while (e > b && IsSpace(text[e - 1])) --e;

    size_t coreBegin = b;
    while (coreBegin < e && text[coreBegin] == '<') {
        size_t close = text.find('>', coreBegin);
        if (close == std::string::npos || close >= e) break;
        // Only treat as a tag if it looks like one (letter or '/' first).
        char after = text[coreBegin + 1];
        if (!std::isalpha(static_cast<unsigned char>(after)) && after != '/') break;
        coreBegin = close + 1;
    }
    size_t coreEnd = e;
    while (coreEnd > coreBegin && text[coreEnd - 1] == '>') {
        size_t open = text.rfind('<', coreEnd - 1);
        if (open == std::string::npos || open < coreBegin) break;
        char after = text[open + 1];
        if (!std::isalpha(static_cast<unsigned char>(after)) && after != '/') break;
        coreEnd = open;
    }
    prefix = text.substr(0, coreBegin);
    core = text.substr(coreBegin, coreEnd - coreBegin);
    suffix = text.substr(coreEnd);
}

bool LooksTranslatable(const std::string& text) {
    // Skip empty, numeric-only, and very long strings; require a letter.
    if (text.empty() || text.size() > 512) {
        return false;
    }
    for (unsigned char c : text) {
        if (std::isalpha(c) || c >= 0x80) {
            return true;
        }
    }
    return false;
}


// Common-error auto-fix table (Tsogt's grammar checker extension).
struct CommonErrorEntry {
    const char* wrong;
    const char* correct;
};
constexpr CommonErrorEntry kCommonErrors[] = {
#include "afu_mongolian_common_errors.inc"
};

// Lowercases one UTF-8 Cyrillic/ASCII codepoint; returns byte length consumed.
int LowerUtf8At(const std::string& s, size_t pos, std::string& outLower) {
    unsigned char c = static_cast<unsigned char>(s[pos]);
    if (c < 0x80) {
        outLower += static_cast<char>(std::tolower(c));
        return 1;
    }
    if ((c & 0xE0) == 0xC0 && pos + 1 < s.size()) {
        int cp = ((c & 0x1F) << 6) | (static_cast<unsigned char>(s[pos + 1]) & 0x3F);
        int lower = cp;
        if (cp >= 0x0410 && cp <= 0x042F) lower = cp + 0x20;       // А-Я
        else if (cp == 0x0401) lower = 0x0451;                     // Ё
        else if (cp == 0x04E8) lower = 0x04E9;                     // Ө
        else if (cp == 0x04AE) lower = 0x04AF;                     // Ү
        outLower += static_cast<char>(0xC0 | (lower >> 6));
        outLower += static_cast<char>(0x80 | (lower & 0x3F));
        return 2;
    }
    outLower += s[pos];
    return 1;
}

std::string LowerUtf8(const std::string& s) {
    std::string out;
    for (size_t i = 0; i < s.size();) {
        i += LowerUtf8At(s, i, out);
    }
    return out;
}

bool IsWordByte(unsigned char c) {
    return c >= 0x80 || std::isalpha(c) || c == '-';
}

// Fixes known common Mongolian writing errors word by word,
// preserving initial capitalisation. Applied to dictionary targets
// at load time so fan translations display corrected Mongolian.
std::string AutoFixCommonErrors(const std::string& text) {
    static const std::unordered_map<std::string, std::string> table = [] {
        std::unordered_map<std::string, std::string> t;
        for (const auto& e : kCommonErrors) {
            t[e.wrong] = e.correct;
        }
        return t;
    }();
    std::string out;
    size_t i = 0;
    while (i < text.size()) {
        if (!IsWordByte(static_cast<unsigned char>(text[i]))) {
            out += text[i++];
            continue;
        }
        size_t start = i;
        while (i < text.size() && IsWordByte(static_cast<unsigned char>(text[i]))) {
            ++i;
        }
        std::string word = text.substr(start, i - start);
        auto it = table.find(LowerUtf8(word));
        if (it == table.end()) {
            out += word;
        } else {
            std::string fix = it->second;
            // Preserve initial capital (Cyrillic uppercase lead bytes D0/D1
            // with second byte below the lowercase range).
            unsigned char b0 = static_cast<unsigned char>(word[0]);
            unsigned char b1 = word.size() > 1 ? static_cast<unsigned char>(word[1]) : 0;
            bool capital = (b0 == 0xD0 && b1 >= 0x81 && b1 <= 0xAF) ||
                           (b0 == 0xD2 && (b1 == 0xAE || b1 == 0xA8));
            if (capital && fix.size() >= 2) {
                unsigned char f0 = static_cast<unsigned char>(fix[0]);
                unsigned char f1 = static_cast<unsigned char>(fix[1]);
                if (f0 == 0xD0 && f1 >= 0xB0) {
                    fix[1] = static_cast<char>(f1 - 0x20);
                } else if (f0 == 0xD1 && f1 >= 0x80 && f1 <= 0x8F) {
                    fix[0] = static_cast<char>(0xD0);
                    fix[1] = static_cast<char>(f1 + 0x20);
                } else if (f0 == 0xD2 && f1 == 0xAF) {
                    fix[1] = static_cast<char>(0xAE);
                } else if (f0 == 0xD2 && f1 == 0xA9) {
                    fix[1] = static_cast<char>(0xA8);
                }
            }
            out += fix;
        }
    }
    return out;
}


// ---- Pattern translation -------------------------------------------------
// Source placeholders: {n}/{m} number, {s} any text, {0}/{1} numbered.
// Target reuses placeholders in any order. Manual matcher (no regex):
// literals match ASCII case-insensitively, {s} backtracks greedily.
struct PatternEntry {
    const char* source;
    const char* mongolian;
};
constexpr PatternEntry kBuiltInPatterns[] = {
#include "afu_mongolian_patterns.inc"
};

bool IsPatternSource(const std::string& s) {
    return s.find("{n}") != std::string::npos || s.find("{m}") != std::string::npos ||
           s.find("{s}") != std::string::npos || s.find("{0}") != std::string::npos ||
           s.find("{1}") != std::string::npos;
}

struct PatternToken {
    bool placeholder;
    std::string text; // literal, or placeholder name
};

std::vector<PatternToken> TokenizePattern(const std::string& pattern) {
    std::vector<PatternToken> tokens;
    size_t i = 0;
    while (i < pattern.size()) {
        size_t open = pattern.find('{', i);
        if (open == std::string::npos) {
            tokens.push_back({false, pattern.substr(i)});
            break;
        }
        size_t close = pattern.find('}', open);
        if (close == std::string::npos || close - open > 3) {
            tokens.push_back({false, pattern.substr(i)});
            break;
        }
        if (open > i) tokens.push_back({false, pattern.substr(i, open - i)});
        tokens.push_back({true, pattern.substr(open + 1, close - open - 1)});
        i = close + 1;
    }
    return tokens;
}

bool MatchLiteralAt(const std::string& text, size_t pos, const std::string& literal) {
    if (pos + literal.size() > text.size()) return false;
    for (size_t i = 0; i < literal.size(); ++i) {
        char a = text[pos + i], b = literal[i];
        if (a >= 'A' && a <= 'Z') a = static_cast<char>(a - 'A' + 'a');
        if (b >= 'A' && b <= 'Z') b = static_cast<char>(b - 'A' + 'a');
        if (a != b) return false;
    }
    return true;
}

bool MatchTokens(const std::vector<PatternToken>& tokens, size_t ti,
                 const std::string& text, size_t pos,
                 std::unordered_map<std::string, std::string>& values,
                 int placeholderIndex) {
    if (ti >= tokens.size()) return pos == text.size();
    const PatternToken& tok = tokens[ti];
    if (!tok.placeholder) {
        return MatchLiteralAt(text, pos, tok.text) &&
               MatchTokens(tokens, ti + 1, text, pos + tok.text.size(), values, placeholderIndex);
    }
    bool numeric = tok.text == "n" || tok.text == "m";
    size_t start = pos;
    if (numeric) {
        if (pos < text.size() && text[pos] == '-') ++pos;
        size_t digits = pos;
        while (pos < text.size() &&
               (std::isdigit(static_cast<unsigned char>(text[pos])) ||
                text[pos] == '.' || text[pos] == ',')) {
            ++pos;
        }
        if (pos == digits) return false;
        values[tok.text] = text.substr(start, pos - start);
        values[std::to_string(placeholderIndex)] = values[tok.text];
        return MatchTokens(tokens, ti + 1, text, pos, values, placeholderIndex + 1);
    }
    // {s}: try longest first, backtrack.
    for (size_t end = text.size(); end > pos; --end) {
        values[tok.text] = text.substr(pos, end - pos);
        values[std::to_string(placeholderIndex)] = values[tok.text];
        if (MatchTokens(tokens, ti + 1, text, end, values, placeholderIndex + 1)) {
            return true;
        }
    }
    return false;
}

std::string SubstitutePattern(const std::string& target,
                              const std::unordered_map<std::string, std::string>& values) {
    std::string out;
    size_t i = 0;
    while (i < target.size()) {
        size_t open = target.find('{', i);
        if (open == std::string::npos) {
            out += target.substr(i);
            break;
        }
        size_t close = target.find('}', open);
        if (close == std::string::npos || close - open > 3) {
            out += target.substr(i);
            break;
        }
        out += target.substr(i, open - i);
        std::string name = target.substr(open + 1, close - open - 1);
        auto it = values.find(name);
        out += (it != values.end()) ? it->second : target.substr(open, close - open + 1);
        i = close + 1;
    }
    return out;
}

unsigned long long FileWriteTime(const std::wstring& path) {
    WIN32_FILE_ATTRIBUTE_DATA data{};
    if (!GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &data)) return 0;
    return (static_cast<unsigned long long>(data.ftLastWriteTime.dwHighDateTime) << 32) |
           data.ftLastWriteTime.dwLowDateTime;
}


// ---- In-game auto-translation (XUnity.AutoTranslator-style) --------------
// Unknown strings are queued, debounced until stable for 1s (typewriter
// dialogue), machine-translated one at a time via Google Translate
// (en -> mn), grammar auto-fixed, cached into translation-mn.csv and
// added to the live dictionary. Spam prevention mirrors XUnity:
// dedupe, single request in flight, session cap, failure shutdown.
std::string UrlEncode(const std::string& s) {
    static const char* hex = "0123456789ABCDEF";
    std::string out;
    for (unsigned char c : s) {
        if (std::isalnum(c) || c == '-' || c == '_' || c == '.' || c == '~') {
            out += static_cast<char>(c);
        } else {
            out += '%';
            out += hex[c >> 4];
            out += hex[c & 0xF];
        }
    }
    return out;
}

std::string HttpGetUtf8(const std::wstring& url) {
    std::string result;
    HINTERNET session = InternetOpenW(L"AnyFontUnity-Mongolian/1.0",
                                      INTERNET_OPEN_TYPE_PRECONFIG, nullptr, nullptr, 0);
    if (!session) return result;
    DWORD timeout = 15000;
    InternetSetOptionW(session, INTERNET_OPTION_CONNECT_TIMEOUT, &timeout, sizeof(timeout));
    InternetSetOptionW(session, INTERNET_OPTION_RECEIVE_TIMEOUT, &timeout, sizeof(timeout));
    HINTERNET request = InternetOpenUrlW(session, url.c_str(), nullptr, 0,
                                         INTERNET_FLAG_RELOAD | INTERNET_FLAG_NO_CACHE_WRITE, 0);
    if (request) {
        char buffer[8192];
        DWORD read = 0;
        while (InternetReadFile(request, buffer, sizeof(buffer), &read) && read > 0) {
            result.append(buffer, read);
            if (result.size() > 1024 * 1024) break;
        }
        InternetCloseHandle(request);
    }
    InternetCloseHandle(session);
    return result;
}

// Parses Google translate_a/single JSON: [[["translated","source",...],...],...]
std::string ParseGoogleTranslation(const std::string& json) {
    std::string out;
    size_t pos = 0;
    int depth = 0;
    while (pos < json.size()) {
        char c = json[pos];
        if (c == '[') { ++depth; ++pos; continue; }
        if (c == ']') {
            --depth; ++pos;
            if (depth < 2) break;
            continue;
        }
        if (c == '"' && depth == 3) {
            std::string value;
            if (!ParseJsonString(json, pos, value)) break;
            out += value;
            // Skip the rest of this segment (source text etc.).
            int segDepth = depth;
            while (pos < json.size()) {
                if (json[pos] == '"') {
                    std::string skip;
                    if (!ParseJsonString(json, pos, skip)) break;
                    continue;
                }
                if (json[pos] == '[') ++segDepth;
                if (json[pos] == ']') {
                    --segDepth;
                    ++pos;
                    if (segDepth < 3) { depth = segDepth; break; }
                    continue;
                }
                ++pos;
            }
            continue;
        }
        ++pos;
    }
    return Trim(out);
}

std::string CsvEscapeField(const std::string& s) {
    if (s.find_first_of(",\"\n\r") == std::string::npos) return s;
    std::string out = "\"";
    for (char c : s) {
        if (c == '"') out += "\"\"";
        else if (c != '\n' && c != '\r') out += c;
    }
    out += '"';
    return out;
}

} // namespace

std::string TranslationDictionary::NormalizeKey(const std::string& utf8Text) {
    std::string out;
    out.reserve(utf8Text.size());
    bool lastWasSpace = true; // also trims leading space
    for (char ch : utf8Text) {
        unsigned char c = static_cast<unsigned char>(ch);
        if (IsSpace(ch)) {
            if (!lastWasSpace) {
                out += ' ';
                lastWasSpace = true;
            }
        } else {
            out += static_cast<char>(std::tolower(c));
            lastWasSpace = false;
        }
    }
    if (!out.empty() && out.back() == ' ') {
        out.pop_back();
    }
    return out;
}

void TranslationDictionary::AddEntry(const std::string& source, const std::string& target) {
    std::string key = NormalizeKey(source);
    std::string value = AutoFixCommonErrors(Trim(target));
    if (key.empty() || value.empty()) {
        return;
    }
    if (IsPatternSource(source)) {
        for (auto& existing : patterns_) {
            if (NormalizeKey(existing.first) == key) {
                existing.second = value;
                return;
            }
        }
        patterns_.push_back({Trim(source), value});
        return;
    }
    entries_[key] = value;
}

bool TranslationDictionary::TryPatternTranslate(const std::string& core, std::string& out) const {
    std::string trimmed = Trim(core);
    for (const auto& pattern : patterns_) {
        auto tokens = TokenizePattern(pattern.first);
        std::unordered_map<std::string, std::string> values;
        if (MatchTokens(tokens, 0, trimmed, 0, values, 0)) {
            out = SubstitutePattern(pattern.second, values);
            return true;
        }
    }
    return false;
}

void TranslationDictionary::ReloadUserDictionaries() {
    entries_.clear();
    patterns_.clear();
    for (const auto& e : kBuiltInGlossary) AddEntry(e.source, e.mongolian);
    for (const auto& e : kBuiltInPatterns) AddEntry(e.source, e.mongolian);
    std::wstring base = gameDirW_ + L"\\" + kGameSubdirNameW + L"\\";
    LoadCsvFile(base + L"translation-mn.csv");
    LoadJsonFile(base + L"translation-mn.json");
    csvWriteTime_ = FileWriteTime(base + L"translation-mn.csv");
    jsonWriteTime_ = FileWriteTime(base + L"translation-mn.json");
    if (logger_) {
        logger_->Info("TRANSLATE_MN", "Dictionary hot-reloaded: " +
                      std::to_string(entries_.size()) + " entries, " +
                      std::to_string(patterns_.size()) + " patterns.");
    }
}

void TranslationDictionary::MaybeHotReload() {
    unsigned long long now = GetTickCount64();
    if (now - lastReloadCheckTick_ < 1000) return;
    lastReloadCheckTick_ = now;
    std::wstring base = gameDirW_ + L"\\" + kGameSubdirNameW + L"\\";
    unsigned long long csvTime = FileWriteTime(base + L"translation-mn.csv");
    unsigned long long jsonTime = FileWriteTime(base + L"translation-mn.json");
    if (csvTime != csvWriteTime_ || jsonTime != jsonWriteTime_) {
        ReloadUserDictionaries();
    }
}

int TranslationDictionary::LoadCsvFile(const std::wstring& path) {
    std::string content;
    if (!ReadWholeFileUtf8(path, content)) {
        return -1;
    }
    int count = 0;
    size_t pos = 0;
    bool firstLine = true;
    while (pos <= content.size()) {
        size_t nl = content.find('\n', pos);
        std::string line = content.substr(pos, nl == std::string::npos ? std::string::npos : nl - pos);
        pos = (nl == std::string::npos) ? content.size() + 1 : nl + 1;
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (Trim(line).empty()) continue;
        auto fields = ParseCsvRecord(line);
        if (fields.size() < 2) continue;
        if (firstLine && NormalizeKey(fields[0]) == "source") {
            firstLine = false;
            continue; // header
        }
        firstLine = false;
        AddEntry(fields[0], fields[1]);
        ++count;
    }
    return count;
}

int TranslationDictionary::LoadJsonFile(const std::wstring& path) {
    std::string content;
    if (!ReadWholeFileUtf8(path, content)) {
        return -1;
    }
    size_t pos = 0;
    SkipJsonSpace(content, pos);
    if (pos >= content.size() || content[pos] != '{') {
        return -1;
    }
    ++pos;
    int count = 0;
    while (true) {
        SkipJsonSpace(content, pos);
        if (pos < content.size() && content[pos] == '}') break;
        std::string key;
        std::string value;
        if (!ParseJsonString(content, pos, key)) break;
        SkipJsonSpace(content, pos);
        if (pos >= content.size() || content[pos] != ':') break;
        ++pos;
        SkipJsonSpace(content, pos);
        if (!ParseJsonString(content, pos, value)) break;
        AddEntry(key, value);
        ++count;
        SkipJsonSpace(content, pos);
        if (pos < content.size() && content[pos] == ',') {
            ++pos;
            continue;
        }
        break;
    }
    return count;
}

void TranslationDictionary::Initialize(const std::wstring& gameDirW, bool enabled,
                                       bool collectUntranslated, Logger* logger,
                                       bool autoTranslate) {
    enabled_ = enabled;
    autoTranslate_ = autoTranslate;
    collectUntranslated_ = collectUntranslated;
    logger_ = logger;
    entries_.clear();
    if (!enabled_) {
        if (logger_) logger_->Info("TRANSLATE_MN", "Runtime Mongolian translation disabled by config.");
        return;
    }

    gameDirW_ = gameDirW;
    collectUntranslatedSetting_ = collectUntranslated;
    patterns_.clear();
    for (const auto& e : kBuiltInGlossary) {
        AddEntry(e.source, e.mongolian);
    }
    for (const auto& e : kBuiltInPatterns) {
        AddEntry(e.source, e.mongolian);
    }
    size_t builtIn = entries_.size();

    std::wstring base = gameDirW + L"\\" + kGameSubdirNameW + L"\\";
    untranslatedPathW_ = base + L"untranslated-mn.txt";

    int csvCount = LoadCsvFile(base + L"translation-mn.csv");
    int jsonCount = LoadJsonFile(base + L"translation-mn.json");
    csvWriteTime_ = FileWriteTime(base + L"translation-mn.csv");
    jsonWriteTime_ = FileWriteTime(base + L"translation-mn.json");

    if (logger_) {
        logger_->Info(
            "TRANSLATE_MN",
            "Runtime Mongolian translation ON: " + std::to_string(entries_.size()) +
                " entries (" + std::to_string(builtIn) + " built-in" +
                (csvCount >= 0 ? ", " + std::to_string(csvCount) + " from translation-mn.csv" : "") +
                (jsonCount >= 0 ? ", " + std::to_string(jsonCount) + " from translation-mn.json" : "") +
                "), collect untranslated=" + (collectUntranslated_ ? "ON" : "OFF") +
                ", auto-translate=" + (autoTranslate_ ? "ON" : "OFF") + ".");
    }
    if (autoTranslate_ && !autoThread_.joinable()) {
        autoStop_ = false;
        autoThread_ = std::thread(&TranslationDictionary::AutoTranslateWorker, this);
        autoThread_.detach();
    }
}

void TranslationDictionary::QueueAutoTranslate(const std::string& source) {
    if (!autoTranslate_ || source.size() < 2 || source.size() > 500) return;
    // Skip strings that are already Mongolian/Cyrillic or pure symbols.
    bool hasLatin = false;
    for (unsigned char c : source) {
        if (c == 0xD0 || c == 0xD1) return;
        if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) hasLatin = true;
    }
    if (!hasLatin) return;
    std::lock_guard<std::mutex> lock(autoMutex_);
    if (autoSessionCount_ > 8000 || autoFailStreak_ >= 5) return;
    std::string key = NormalizeKey(source);
    unsigned long long now = GetTickCount64();
    for (auto& item : autoQueue_) {
        if (NormalizeKey(item.first) == key) {
            item.second = now; // still changing (typewriter): reset debounce
            return;
        }
    }
    if (!autoQueued_.insert(key).second) return;
    if (autoQueue_.size() > 4000) return;
    autoQueue_.push_back({Trim(source), now});
    autoCv_.notify_one();
}

std::vector<std::pair<std::string, std::string>> TranslationDictionary::PollAutoTranslated() {
    std::lock_guard<std::mutex> lock(autoMutex_);
    std::vector<std::pair<std::string, std::string>> out;
    out.swap(autoCompleted_);
    return out;
}

void TranslationDictionary::AutoTranslateWorker() {
    while (!autoStop_) {
        std::string source;
        {
            std::unique_lock<std::mutex> lock(autoMutex_);
            autoCv_.wait_for(lock, std::chrono::milliseconds(250), [&] {
                return autoStop_.load() || !autoQueue_.empty();
            });
            if (autoStop_) return;
            unsigned long long now = GetTickCount64();
            for (auto it = autoQueue_.begin(); it != autoQueue_.end(); ++it) {
                if (now - it->second >= 1000) { // stable for 1s
                    source = it->first;
                    autoQueue_.erase(it);
                    break;
                }
            }
            if (source.empty()) continue;
            ++autoSessionCount_;
        }
        std::string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=mn&dt=t&q="
                          + UrlEncode(source);
        std::wstring wurl(url.begin(), url.end());
        std::string json = HttpGetUtf8(wurl);
        std::string translated = json.empty() ? std::string() : ParseGoogleTranslation(json);
        if (translated.empty() || NormalizeKey(translated) == NormalizeKey(source)) {
            std::lock_guard<std::mutex> lock(autoMutex_);
            ++autoFailStreak_;
            if (autoFailStreak_ == 5 && logger_) {
                logger_->Info("TRANSLATE_MN", "Auto-translate paused after 5 failed requests (endpoint unreachable?).");
            }
            continue;
        }
        translated = AutoFixCommonErrors(translated);
        {
            std::lock_guard<std::mutex> lock(autoMutex_);
            autoFailStreak_ = 0;
            autoCompleted_.push_back({source, translated});
        }
        AddEntry(source, translated);
        // Cache to translation-mn.csv so it is instant next session.
        std::wstring csvPath = gameDirW_ + L"\\" + kGameSubdirNameW + L"\\translation-mn.csv";
        HANDLE h = CreateFileW(csvPath.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ,
                               nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (h != INVALID_HANDLE_VALUE) {
            std::string line = CsvEscapeField(source) + "," + CsvEscapeField(translated) + ",auto\r\n";
            DWORD written = 0;
            WriteFile(h, line.data(), static_cast<DWORD>(line.size()), &written, nullptr);
            CloseHandle(h);
            csvWriteTime_ = FileWriteTime(csvPath); // our own write: no hot-reload needed
        }
        if (logger_) {
            logger_->Info("TRANSLATE_MN", "Auto-translated: " + source + " -> " + translated);
        }
    }
}

bool TranslationDictionary::Translate(const std::string& utf8Text, std::string& outTranslated) {
    if (!enabled_ || utf8Text.empty()) {
        return false;
    }
    // F9 toggles Mongolian translation on/off in-game (EN <-> MN compare).
    static bool f9WasDown = false;
    bool f9Down = (GetAsyncKeyState(VK_F9) & 0x8000) != 0;
    if (f9Down && !f9WasDown) {
        toggledOff_ = !toggledOff_;
        if (logger_) {
            logger_->Info("TRANSLATE_MN", toggledOff_
                ? "Translation toggled OFF (F9)."
                : "Translation toggled ON (F9).");
        }
    }
    f9WasDown = f9Down;
    static bool altTWasDown = false;
    bool altTDown = (GetAsyncKeyState(VK_MENU) & 0x8000) && (GetAsyncKeyState('T') & 0x8000);
    if (altTDown && !altTWasDown) {
        toggledOff_ = !toggledOff_;
        if (logger_) logger_->Info("TRANSLATE_MN", toggledOff_ ? "Translation toggled OFF (Alt+T)." : "Translation toggled ON (Alt+T).");
    }
    altTWasDown = altTDown;
    static bool altRWasDown = false;
    bool altRDown = (GetAsyncKeyState(VK_MENU) & 0x8000) && (GetAsyncKeyState('R') & 0x8000);
    if (altRDown && !altRWasDown) {
        ReloadUserDictionaries();
    }
    altRWasDown = altRDown;
    if (toggledOff_) {
        return false;
    }
    MaybeHotReload();
    std::string prefix, core, suffix;
    SplitRichTextWrapper(utf8Text, prefix, core, suffix);
    if (!LooksTranslatable(core)) {
        return false;
    }
    auto it = entries_.find(NormalizeKey(core));
    std::string translated;
    if (it != entries_.end()) {
        translated = it->second;
    } else if (!TryPatternTranslate(core, translated)) {
        MaybeCollectUntranslated(Trim(core));
        QueueAutoTranslate(Trim(core));
        return false;
    }
    std::string result = prefix + translated + suffix;
    if (result == utf8Text) {
        return false;
    }
    outTranslated = result;
    return true;
}

void TranslationDictionary::MaybeCollectUntranslated(const std::string& utf8Text) {
    if (!collectUntranslated_ || untranslatedPathW_.empty() || !LooksTranslatable(utf8Text)) {
        return;
    }
    // Already Mongolian (contains Ө/Ү or other Cyrillic)? Skip collecting.
    // Cheap check: UTF-8 Cyrillic block starts with 0xD0/0xD1 lead bytes.
    for (unsigned char c : utf8Text) {
        if (c == 0xD0 || c == 0xD1) {
            return;
        }
    }
    std::lock_guard<std::mutex> lock(collectMutex_);
    if (collected_.size() >= 10000) {
        return;
    }
    if (!collected_.insert(NormalizeKey(utf8Text)).second) {
        return;
    }
    HANDLE h = CreateFileW(untranslatedPathW_.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ,
                           nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) {
        return;
    }
    std::string line;
    // CSV-escape the source so the file can be edited into a dictionary.
    bool needsQuote = utf8Text.find_first_of(",\"\n") != std::string::npos;
    if (needsQuote) {
        line += '"';
        for (char c : utf8Text) {
            if (c == '"') line += "\"\"";
            else if (c != '\n' && c != '\r') line += c;
        }
        line += '"';
    } else {
        line += utf8Text;
    }
    line += ",\r\n";
    DWORD written = 0;
    WriteFile(h, line.data(), static_cast<DWORD>(line.size()), &written, nullptr);
    CloseHandle(h);
}

} // namespace afu
