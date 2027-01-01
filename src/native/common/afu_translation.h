#pragma once

#include <atomic>
#include <condition_variable>
#include <deque>
#include <mutex>
#include <thread>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <utility>
#include <vector>

namespace afu {

class Logger;

// Runtime Mongolian text translation.
//
// Dictionary layers, lowest priority first:
//   1. Built-in English -> Mongolian game UI glossary (784 entries).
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
    void Initialize(const std::wstring& gameDirW, bool enabled, bool collectUntranslated, Logger* logger,
                    bool autoTranslate = true);

    // Completed auto-translations since last poll: (source, mongolian).
    // Call from the game thread to update pending text components.
    std::vector<std::pair<std::string, std::string>> PollAutoTranslated();
    bool AutoTranslateEnabled() const { return autoTranslate_; }

    bool IsEnabled() const { return enabled_; }
    size_t Size() const { return entries_.size(); }

    // Returns true and fills outTranslated when a translation was found
    // and differs from the input.
    bool Translate(const std::string& utf8Text, std::string& outTranslated);

    static std::string NormalizeKey(const std::string& utf8Text);

private:
    void AddEntry(const std::string& source, const std::string& target);
    bool TryPatternTranslate(const std::string& core, std::string& out) const;
    void MaybeHotReload();
    void QueueAutoTranslate(const std::string& source);
    void AutoTranslateWorker();
    void ReloadUserDictionaries();
    int LoadCsvFile(const std::wstring& path);
    int LoadJsonFile(const std::wstring& path);
    void MaybeCollectUntranslated(const std::string& utf8Text);

    bool enabled_ = false;
    bool collectUntranslated_ = false;
    Logger* logger_ = nullptr;
    std::wstring untranslatedPathW_;
    std::unordered_map<std::string, std::string> entries_;
    // Pattern entries: source with {n}/{m}/{s} placeholders -> target.
    std::vector<std::pair<std::string, std::string>> patterns_;
    std::wstring gameDirW_;
    bool collectUntranslatedSetting_ = false;
    bool toggledOff_ = false;
    unsigned long long lastReloadCheckTick_ = 0;
    unsigned long long csvWriteTime_ = 0;
    unsigned long long jsonWriteTime_ = 0;
    std::mutex collectMutex_;
    bool autoTranslate_ = true;
    std::thread autoThread_;
    std::atomic<bool> autoStop_{false};
    std::mutex autoMutex_;
    std::condition_variable autoCv_;
    std::deque<std::pair<std::string, unsigned long long>> autoQueue_; // source, stable-since tick
    std::unordered_set<std::string> autoQueued_;
    std::vector<std::pair<std::string, std::string>> autoCompleted_;
    int autoSessionCount_ = 0;
    int autoFailStreak_ = 0;
    std::unordered_set<std::string> collected_;
};

} // namespace afu
