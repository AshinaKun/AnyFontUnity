#pragma once

#include <mutex>
#include <string>
#include <unordered_map>
#include <unordered_set>

namespace afu {

class Logger;

// Runtime Mongolian text translation.
//
// Dictionary layers, lowest priority first:
//   1. Built-in English -> Mongolian game UI glossary (103 entries).
//   2. <gameDir>/AnyFontUnity/translation-mn.csv  (source,mongolian[,context])
//   3. <gameDir>/AnyFontUnity/translation-mn.json (flat {"source": "mongolian"})
// User entries override built-in ones.
//
// Lookup is exact after normalization (trim, collapse whitespace,
// ASCII case-insensitive). Rich-text tags around the whole string are
// preserved: "<b>Settings</b>" -> "<b>Тохиргоо</b>".
//
// Strings with no translation can be collected to
// <gameDir>/AnyFontUnity/untranslated-mn.txt so translators can fill gaps.
class TranslationDictionary {
public:
    // Loads built-in glossary + user dictionary files from
    // <gameDirW>/AnyFontUnity/. Safe to call once at core init.
    void Initialize(const std::wstring& gameDirW, bool enabled, bool collectUntranslated, Logger* logger);

    bool IsEnabled() const { return enabled_; }
    size_t Size() const { return entries_.size(); }

    // Returns true and fills outTranslated when a translation was found
    // and differs from the input.
    bool Translate(const std::string& utf8Text, std::string& outTranslated);

    static std::string NormalizeKey(const std::string& utf8Text);

private:
    void AddEntry(const std::string& source, const std::string& target);
    int LoadCsvFile(const std::wstring& path);
    int LoadJsonFile(const std::wstring& path);
    void MaybeCollectUntranslated(const std::string& utf8Text);

    bool enabled_ = false;
    bool collectUntranslated_ = false;
    Logger* logger_ = nullptr;
    std::wstring untranslatedPathW_;
    std::unordered_map<std::string, std::string> entries_;
    std::mutex collectMutex_;
    std::unordered_set<std::string> collected_;
};

} // namespace afu
