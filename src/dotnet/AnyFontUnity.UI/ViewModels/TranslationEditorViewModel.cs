using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using AnyFontUnity.Core.Translation;
using Microsoft.Win32;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using System.Windows.Data;

namespace AnyFontUnity.UI.ViewModels;

/// <summary>One editable dictionary row in the translation editor.</summary>
public sealed class TranslationRowViewModel : ObservableObject
{
    private string _source = string.Empty;
    private string _mongolian = string.Empty;
    private string _issue = string.Empty;
    private string _context = string.Empty;
    private string _tag = string.Empty;
    private string _google = string.Empty;
    private string _qwen = string.Empty;
    private string _note = string.Empty;

    public string Google
    {
        get => _google;
        set => SetProperty(ref _google, value);
    }

    public string Qwen
    {
        get => _qwen;
        set => SetProperty(ref _qwen, value);
    }

    public string Note
    {
        get => _note;
        set => SetProperty(ref _note, value);
    }

    public string Context
    {
        get => _context;
        set => SetProperty(ref _context, value);
    }

    public string Tag
    {
        get => _tag;
        set => SetProperty(ref _tag, value);
    }

    public string Source
    {
        get => _source;
        set => SetProperty(ref _source, value);
    }

    public string Mongolian
    {
        get => _mongolian;
        set
        {
            if (SetProperty(ref _mongolian, value))
            {
                RefreshIssue();
            }
        }
    }

    public string Issue
    {
        get => _issue;
        private set => SetProperty(ref _issue, value);
    }

    public void RefreshIssue()
    {
        if (string.IsNullOrWhiteSpace(Mongolian))
        {
            Issue = "— untranslated";
            return;
        }
        IReadOnlyList<GrammarIssue> issues = MongolianGrammarValidator.Check(Mongolian);
        Issue = issues.Count == 0
            ? "✓"
            : string.Join("; ", issues.Select(i => $"'{i.Text}' → '{i.Suggestion}'"));
    }
}

/// <summary>
/// Mongolian translation editor: edit translation-mn.csv, see coverage,
/// grammar-check every row (Монгол зөв бичих rules) with one-click
/// fixes, and import untranslated-mn.txt collected from a game.
/// </summary>
public sealed class TranslationEditorViewModel : ObservableObject
{
    private string _filePath = string.Empty;
    private string _status = "Open a translation-mn.csv, or start from the built-in glossary.";
    private string _search = string.Empty;

    public ObservableCollection<TranslationRowViewModel> Rows { get; } = [];

    public string FilePath
    {
        get => _filePath;
        set => SetProperty(ref _filePath, value);
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public string Search
    {
        get => _search;
        set
        {
            if (SetProperty(ref _search, value))
            {
                OnPropertyChanged(nameof(FilteredRows));
            }
        }
    }

    public IEnumerable<TranslationRowViewModel> FilteredRows =>
        string.IsNullOrWhiteSpace(Search)
            ? Rows
            : Rows.Where(r => r.Source.Contains(Search, StringComparison.OrdinalIgnoreCase)
                              || r.Mongolian.Contains(Search, StringComparison.OrdinalIgnoreCase));

    public string CoverageText
    {
        get
        {
            int total = Rows.Count;
            int done = Rows.Count(r => !string.IsNullOrWhiteSpace(r.Mongolian));
            int issues = Rows.Count(r => r.Issue.StartsWith('\''));
            return total == 0
                ? "No entries"
                : $"{done}/{total} translated ({100.0 * done / total:0.#}%), {issues} grammar issue(s)";
        }
    }

    public ICommand OpenCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand LoadGlossaryCommand { get; }
    public ICommand ImportUntranslatedCommand { get; }
    public ICommand FixAllCommand { get; }
    public ICommand AddRowCommand { get; }
    public ICommand CheckSpellingCommand { get; }
    public ICommand AutoTranslateCommand { get; }
    public ICommand ToggleWatchCommand { get; }
    public ICommand OneClickSetupCommand { get; }
    public ICommand LaunchGameCommand { get; }
    public ICommand ExtractAssetsCommand { get; }
    public ICommand BatchTrimCommand { get; }
    public ICommand SmartTranslateCommand { get; }
    public ICommand LocalAiTranslateCommand { get; }
    public ICommand ExportCopyCommand { get; }
    public ICommand CheckUpdatesCommand { get; }
    public ICommand RegexRulesCommand { get; }

    private string _gameInfo = "No game selected yet. Click One-Click Setup and pick the game .exe.";
    private string _gameExePath = string.Empty;
    private readonly DispatcherTimer _autoSaveTimer;

    private bool _isBusy;
    private double _progressValue;
    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }
    public double ProgressValue
    {
        get => _progressValue;
        private set => SetProperty(ref _progressValue, value);
    }

    public string GameInfo
    {
        get => _gameInfo;
        private set => SetProperty(ref _gameInfo, value);
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly DispatcherTimer _watchTimer;
    private bool _watching;
    private bool _autoBusy;

    public string WatchButtonText => _watching
        ? "⏸ Stop watching game folder"
        : "👀 Watch game folder (auto)";

    public TranslationEditorViewModel()
    {
        OpenCommand = new RelayCommand(Open);
        SaveCommand = new RelayCommand(Save);
        LoadGlossaryCommand = new RelayCommand(LoadGlossary);
        ImportUntranslatedCommand = new RelayCommand(ImportUntranslated);
        FixAllCommand = new RelayCommand(FixAll);
        AddRowCommand = new RelayCommand(() =>
        {
            Rows.Add(new TranslationRowViewModel());
            RefreshSummary();
        });
        CheckSpellingCommand = new RelayCommand(CheckSpelling);
        AutoTranslateCommand = new RelayCommand(() => _ = AutoTranslateRowsAsync());
        ToggleWatchCommand = new RelayCommand(ToggleWatch);
        _watchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        BindingOperations.EnableCollectionSynchronization(Rows, new object());
        _watchTimer.Tick += async (_, _) => await WatchTickAsync();
        OneClickSetupCommand = new RelayCommand(async () => await OneClickSetupAsync());
        LaunchGameCommand = new RelayCommand(LaunchGame);
        ExtractAssetsCommand = new RelayCommand(async () => await ExtractAssetsAsync());
        BatchTrimCommand = new RelayCommand(BatchTrim);
        SmartTranslateCommand = new RelayCommand(async () => await SmartTranslateAsync());
        LocalAiTranslateCommand = new RelayCommand(async () => await SmartTranslateAsync(useLocalAi: true));
        ExportCopyCommand = new RelayCommand(ExportCopy);
        CheckUpdatesCommand = new RelayCommand(async () => await CheckUpdatesAsync());
        RegexRulesCommand = new RelayCommand(ApplyRegexRules);
        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _autoSaveTimer.Tick += (_, _) =>
        {
            _autoSaveTimer.Stop();
            if (!string.IsNullOrWhiteSpace(FilePath) && Rows.Count > 0)
            {
                Save();
                Status = "Auto-saved. The running game hot-reloads your edit within a second.";
            }
        };
        Rows.CollectionChanged += (_, _) => HookRowAutoSave();
    }

    private void HookRowAutoSave()
    {
        foreach (TranslationRowViewModel row in Rows)
        {
            row.PropertyChanged -= RowChanged;
            row.PropertyChanged += RowChanged;
        }
    }

    private void RowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TranslationRowViewModel.Mongolian)
            or nameof(TranslationRowViewModel.Source))
        {
            _autoSaveTimer.Stop();
            _autoSaveTimer.Start(); // instant editable: save 0.8s after typing stops
            RefreshSummary();
        }
    }

    /// <summary>
    /// One click: pick the game .exe, deep-inspect its Unity assets,
    /// create AnyFontUnity/translation-mn.csv seeded with glossary +
    /// patterns, load it, and start Watch auto-translation.
    /// </summary>
    private async Task OneClickSetupAsync()
    {
        // File dialog must run on UI thread; heavy scan runs in background.
        var dialog = new OpenFileDialog
        {
            Filter = "Unity game (*.exe)|*.exe|All files (*.*)|*.*",
            Title = "Pick the Unity game .exe",
        };
        if (dialog.ShowDialog() != true) return;
        _pendingExePath = dialog.FileName;
        IsBusy = true;
        ProgressValue = 10;
        Status = "⏳ Setting up game… scanning assets, please wait";
        try
        {
            await Task.Run(OneClickSetupCore);
            ProgressValue = 100;
        }
        finally { IsBusy = false; }
    }

    private string _pendingExePath = string.Empty;

    private void OneClickSetupCore()
    {
        try
        {
            _gameExePath = _pendingExePath;
            string gameDir = Path.GetDirectoryName(_gameExePath) ?? string.Empty;
            string gameName = Path.GetFileNameWithoutExtension(_gameExePath);
            string dataDir = Path.Combine(gameDir, gameName + "_Data");
            bool isUnity = Directory.Exists(dataDir);
            bool il2cpp = File.Exists(Path.Combine(gameDir, "GameAssembly.dll"));
            bool mono = Directory.Exists(Path.Combine(dataDir, "Managed"));
            string engine = il2cpp ? "IL2CPP" : mono ? "Mono" : "unknown";
            long dataSize = 0;
            var assetFiles = new List<string>();
            if (isUnity)
            {
                foreach (string file in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
                {
                    var info = new FileInfo(file);
                    dataSize += info.Length;
                    string name = Path.GetFileName(file);
                    if (name.StartsWith("sharedassets") || name == "resources.assets"
                        || name.EndsWith(".bundle") || name.EndsWith(".assets")
                        || name.Contains("globalgamemanagers"))
                    {
                        assetFiles.Add($"{name} ({info.Length / 1024.0 / 1024.0:0.0} MB)");
                    }
                }
            }
            string afuDir = Path.Combine(gameDir, "AnyFontUnity");
            Directory.CreateDirectory(afuDir);
            string csvPath = Path.Combine(afuDir, "translation-mn.csv");
            bool seeded = false;
            if (!File.Exists(csvPath))
            {
                var seed = new MongolianGameTranslator(
                    MongolianGameTranslator.BuiltInGlossary
                        .Concat(MongolianPatternTranslator.BuiltInPatterns));
                File.WriteAllText(csvPath, seed.ExportCsv());
                seeded = true;
            }
            FilePath = csvPath;
            SetRows(MongolianGameTranslator.ImportCsv(File.ReadAllText(csvPath)));
            string untranslatedPath = Path.Combine(afuDir, "untranslated-mn.txt");
            int untranslated = File.Exists(untranslatedPath)
                ? File.ReadAllLines(untranslatedPath).Count(l => l.Trim().Length > 0) : 0;
            string logPath = Path.Combine(afuDir, "logs", "core.log");
            string logTail = File.Exists(logPath)
                ? string.Join("\n", File.ReadAllLines(logPath).TakeLast(3)) : "(no core.log yet - patch not deployed or game not launched)";
            GameInfo =
                $"🎮 {gameName}  |  Unity: {(isUnity ? "yes" : "NOT DETECTED")}  |  Engine: {engine}\n" +
                $"📁 {gameDir}\n" +
                $"💾 Game data: {dataSize / 1024.0 / 1024.0:0} MB  |  Asset files: {assetFiles.Count}\n" +
                (assetFiles.Count > 0 ? "🧩 " + string.Join(", ", assetFiles.Take(12)) + (assetFiles.Count > 12 ? $" … +{assetFiles.Count - 12} more" : "") + "\n" : "") +
                $"🇲🇳 Dictionary: {Rows.Count} entries{(seeded ? " (seeded glossary+patterns)" : "")}  |  Untranslated collected: {untranslated}\n" +
                $"📜 core.log: {logTail}";
            if (!_watching) ToggleWatch();
            Status = "One-click setup done. If the game is not patched yet, use Replace Fonts -> Apply Patch once, then Launch Game. Auto-translation + instant editing are ON.";
        }
        catch (Exception ex)
        {
            Status = $"One-click setup failed: {ex.Message}";
        }
    }

    // Translator++-style safety tag: identifiers/paths/code must not be translated.
    private static bool LooksUnsafe(string text)
    {
        string t = text.Trim();
        if (t.Contains("\\") || t.Contains("://") || t.EndsWith(".png") || t.EndsWith(".dll")
            || t.EndsWith(".asset") || t.EndsWith(".prefab")) return true;
        if (!t.Contains(' ') && (t.Contains('_') || t.Contains('.') || t.Contains('/'))) return true;
        if (t.All(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-' or '/')
            && t.Any(char.IsUpper) && t.Any(char.IsLower) && !t.Contains(' ')
            && t.Length > 3 && char.IsUpper(t[0])) return true; // CamelCase identifier
        return false;
    }

    /// <summary>
    /// Deep asset extraction (Translator++ Unity Parser style, our own code):
    /// scans StreamingAssets text files and string-scans .assets/bundles,
    /// adds candidate rows with source-file context and safety tags,
    /// applies translation memory exact matches.
    /// </summary>
    private async Task ExtractAssetsAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        ProgressValue = 5;
        Status = "⏳ Extracting text from game assets… please wait";
        try
        {
            await Task.Run(ExtractAssets);
            ProgressValue = 100;
            Status = "✅ Extraction finished. " + Status;
        }
        finally { IsBusy = false; }
    }

    private void ExtractAssets()
    {
        string gameDir = !string.IsNullOrWhiteSpace(_gameExePath)
            ? Path.GetDirectoryName(_gameExePath) ?? string.Empty
            : Path.GetDirectoryName(Path.GetDirectoryName(FilePath) ?? string.Empty) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
        {
            Status = "Pick the game first with One-Click Setup, then Extract.";
            return;
        }
        try
        {
            var existing = new HashSet<string>(Rows.Select(r => r.Source), StringComparer.OrdinalIgnoreCase);
            var memory = Rows.Where(r => r.Mongolian.Trim().Length > 0)
                .GroupBy(r => r.Source, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Mongolian, StringComparer.OrdinalIgnoreCase);
            int added = 0, unsafeCount = 0, memoryHits = 0;
            void AddCandidate(string text, string context)
            {
                text = text.Trim();
                if (text.Length < 3 || text.Length > 400) return;
                if (!text.Any(char.IsLetter)) return;
                if (text.Any(c => c >= '\u0400' && c <= '\u04FF')) return; // already Cyrillic
                if (!existing.Add(text)) return;
                bool danger = LooksUnsafe(text);
                if (danger) unsafeCount++;
                string mongolian = string.Empty;
                if (memory.TryGetValue(text, out string? hit)) { mongolian = hit; memoryHits++; }
                Rows.Add(new TranslationRowViewModel
                {
                    Source = text,
                    Mongolian = mongolian,
                    Context = context,
                    Tag = danger ? "🔴 safety" : (mongolian.Length > 0 ? "🧠 memory" : "🆕 extracted"),
                });
                added++;
            }
            string dataDir = Directory.EnumerateDirectories(gameDir, "*_Data").FirstOrDefault() ?? gameDir;
            string streaming = Path.Combine(dataDir, "StreamingAssets");
            if (Directory.Exists(streaming))
            {
                foreach (string file in Directory.EnumerateFiles(streaming, "*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext is not (".json" or ".csv" or ".tsv" or ".xml" or ".txt" or ".yaml" or ".yml" or ".md")) continue;
                    if (new FileInfo(file).Length > 8 * 1024 * 1024) continue;
                    string content = File.ReadAllText(file);
                    foreach (System.Text.RegularExpressions.Match m in
                        System.Text.RegularExpressions.Regex.Matches(content, "\"([^\"]{3,400})\""))
                    {
                        AddCandidate(m.Groups[1].Value, Path.GetFileName(file));
                        if (added > 20000) break;
                    }
                }
            }
            foreach (string file in Directory.EnumerateFiles(dataDir, "*", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(file);
                if (!(name.EndsWith(".assets") || name.StartsWith("sharedassets") || name.StartsWith("level"))) continue;
                if (new FileInfo(file).Length > 256L * 1024 * 1024) continue;
                byte[] bytes = File.ReadAllBytes(file);
                var sb = new System.Text.StringBuilder();
                foreach (byte b in bytes)
                {
                    if (b >= 32 && b < 127) sb.Append((char)b);
                    else
                    {
                        if (sb.Length >= 4)
                        {
                            string candidate = sb.ToString();
                            if (candidate.Contains(' ') || candidate.EndsWith('.') || candidate.EndsWith('!'))
                                AddCandidate(candidate, name);
                        }
                        sb.Clear();
                    }
                    if (added > 20000) break;
                }
            }
            HookRowAutoSave();
            RefreshSummary();
            Status = $"Extracted {added} candidate strings ({unsafeCount} 🔴 safety-tagged, {memoryHits} filled from translation memory). Review, then Auto-translate.";
        }
        catch (Exception ex)
        {
            Status = $"Extract failed: {ex.Message}";
        }
    }

    /// <summary>Our own Mongolian Smart Engine: memory/glossary/patterns
    /// first, protected MT fallback, grammar post-edit, confidence tags.</summary>
    /// <summary>Auto-download Qwen4 model pack from Hugging Face via
    /// Ollama pull, with progress. No API key.</summary>
    private async Task<bool> EnsureQwenModelAsync()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromHours(4) };
        try
        {
            string tags = await http.GetStringAsync("http://localhost:11434/api/tags");
            if (tags.Contains("Qwen4", StringComparison.OrdinalIgnoreCase)
                || tags.Contains("qwen4", StringComparison.OrdinalIgnoreCase))
            {
                Status = "✅ Qwen4 model already downloaded.";
                return true;
            }
        }
        catch
        {
            Status = "⚠️ Ollama is not running. Opening ollama.com/download — install it, then click Qwen4 again. Model downloads automatically after that.";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://ollama.com/download",
                UseShellExecute = true,
            });
            return false;
        }
        Status = "⬇ Downloading Qwen4-35B-A3B model pack from Hugging Face… (big file, one time only)";
        IsBusy = true;
        try
        {
            var payload = new { name = "hf.co/Qwen/Qwen4-35B-A3B", stream = true };
            using var content = new StringContent(JsonSerializer.Serialize(payload),
                System.Text.Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await http.PostAsync(
                "http://localhost:11434/api/pull", content);
            using Stream stream = await response.Content.ReadAsStreamAsync();
            using var reader = new StreamReader(stream);
            string? line;
            while ((line = await reader.ReadLineAsync()) is not null)
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(line);
                    JsonElement root = doc.RootElement;
                    string status = root.TryGetProperty("status", out JsonElement st)
                        ? st.GetString() ?? "" : "";
                    if (root.TryGetProperty("total", out JsonElement total)
                        && root.TryGetProperty("completed", out JsonElement completed)
                        && total.GetInt64() > 0)
                    {
                        ProgressValue = 100.0 * completed.GetInt64() / total.GetInt64();
                        Status = $"⬇ Downloading Qwen4… {ProgressValue:0}% ({completed.GetInt64() / 1024 / 1024} / {total.GetInt64() / 1024 / 1024} MB)";
                    }
                    else if (status.Length > 0)
                    {
                        Status = "⬇ Qwen4: " + status;
                    }
                }
                catch { /* progress lines are advisory */ }
            }
            ProgressValue = 100;
            Status = "✅ Qwen4 model downloaded. Translating…";
            return true;
        }
        catch (Exception ex)
        {
            Status = $"Qwen4 download failed: {ex.Message}";
            return false;
        }
        finally { IsBusy = false; }
    }

    private async Task SmartTranslateAsync(bool useLocalAi = false)
    {
        if (useLocalAi && !await EnsureQwenModelAsync()) return;
        var userEntries = Rows
            .Where(r => r.Mongolian.Trim().Length > 0)
            .Select(r => new TranslationEntry(r.Source, r.Mongolian));
        // Raw MT provider: Google free, or local uncensored AI via Ollama
        // (Qwen/Llama/Gemma/Mistral on your own PC, no API key, no censor,
        // any file size). Install Ollama + `ollama pull qwen2.5` once.
        Func<string, Task<string?>> rawMt = useLocalAi
            ? async text =>
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
                string prompt = "Translate this game text from English to Mongolian (Cyrillic). " +
                    "Keep placeholders like ⟦0⟧, {0}, %s and tags unchanged. " +
                    "Reply with ONLY the Mongolian translation, no explanation:\n" + text;
                // Qwen4-35B-A3B (35B MoE, 3B active, 1M context) via
                // Ollama's Hugging Face pull; falls back to qwen2.5.
                foreach (string model in new[] { "hf.co/Qwen/Qwen4-35B-A3B", "qwen4:35b-a3b", "qwen2.5" })
                {
                    var payload = new { model, prompt, stream = false };
                    using var content = new StringContent(
                        JsonSerializer.Serialize(payload), System.Text.Encoding.UTF8, "application/json");
                    using HttpResponseMessage response = await http.PostAsync(
                        "http://localhost:11434/api/generate", content);
                    if (!response.IsSuccessStatusCode) continue;
                    string json = await response.Content.ReadAsStringAsync();
                    using JsonDocument doc = JsonDocument.Parse(json);
                    string? answer = doc.RootElement.GetProperty("response").GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(answer)) return answer;
                }
                return null;
            }
            : async text =>
            {
                using var http = new HttpClient();
                string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=mn&dt=t&q="
                             + Uri.EscapeDataString(text);
                string json = await http.GetStringAsync(url);
                using JsonDocument doc = JsonDocument.Parse(json);
                return string.Concat(doc.RootElement[0].EnumerateArray()
                    .Select(seg => seg[0].GetString() ?? string.Empty));
            };
        var engine = new MongolianSmartEngine(userEntries, rawMt);
        int done = 0, review = 0;
        foreach (TranslationRowViewModel row in Rows.Where(r => r.Mongolian.Trim().Length == 0).ToList())
        {
            if (row.Tag.Contains("safety")) continue;
            MongolianSmartEngine.SmartResult? result = await engine.TranslateAsync(row.Source);
            if (result is null) continue;
            row.Mongolian = result.Mongolian;
            if (useLocalAi) row.Qwen = result.Mongolian;
            else row.Google = result.Mongolian;
            row.Tag = $"{result.Method} {result.Confidence}%";
            if (result.Confidence < 70) review++;
            done++;
            Status = $"🧠 Smart Engine: {done} translated, {review} need review…";
            await Task.Delay(60);
        }
        RefreshSummary();
        Status = $"🧠 Smart Engine done: {done} translated, {review} tagged low-confidence for your review.";
    }

    /// <summary>Translator++/Ultra style: export a standalone translated
    /// copy of the game folder (dictionary + patch files included).</summary>
    private void ExportCopy()
    {
        string gameDir = !string.IsNullOrWhiteSpace(_gameExePath)
            ? Path.GetDirectoryName(_gameExePath) ?? string.Empty : string.Empty;
        if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
        {
            Status = "Pick the game first with One-Click Setup.";
            return;
        }
        try
        {
            string dest = gameDir.TrimEnd('\\', '/') + "-Mongolian";
            Status = $"Copying game to {dest} … (big games take a while)";
            foreach (string file in Directory.EnumerateFiles(gameDir, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(gameDir, file);
                string target = Path.Combine(dest, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
            Save();
            string afuDest = Path.Combine(dest, "AnyFontUnity");
            Directory.CreateDirectory(afuDest);
            if (File.Exists(FilePath))
                File.Copy(FilePath, Path.Combine(afuDest, "translation-mn.csv"), overwrite: true);
            Status = $"✅ Standalone Mongolian copy exported: {dest}";
        }
        catch (Exception ex) { Status = $"Export failed: {ex.Message}"; }
    }

    /// <summary>Ultra-style self-update check against GitHub Releases.</summary>
    private async Task CheckUpdatesAsync()
    {
        try
        {
            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AnyFontUnity-Mongolian");
            string json = await http.GetStringAsync(
                "https://api.github.com/repos/AshinaKun/AnyFontUnity/releases?per_page=1");
            using JsonDocument doc = JsonDocument.Parse(json);
            string tag = doc.RootElement[0].GetProperty("tag_name").GetString() ?? "?";
            Status = $"Latest release: {tag}. Download: github.com/AshinaKun/AnyFontUnity/releases";
        }
        catch (Exception ex) { Status = $"Update check failed: {ex.Message}"; }
    }

    /// <summary>XUnity/Translator++ regex rules: reads regex-rules.txt
    /// next to the dictionary (pattern=&gt;replacement per line) and
    /// applies to all Mongolian cells.</summary>
    private void ApplyRegexRules()
    {
        string dir = Path.GetDirectoryName(FilePath) ?? string.Empty;
        string rulesPath = Path.Combine(dir, "regex-rules.txt");
        if (!File.Exists(rulesPath))
        {
            File.WriteAllText(rulesPath,
                "# pattern=>replacement (regex)\n# Example: \\bHP\\b=>Эрүүл мэнд\n");
            Status = $"Created {rulesPath} — edit it, then click Regex rules again.";
            return;
        }
        int changed = 0;
        foreach (string line in File.ReadAllLines(rulesPath))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
            string[] parts = trimmed.Split("=>", 2);
            if (parts.Length != 2) continue;
            foreach (TranslationRowViewModel row in Rows)
            {
                string replaced = System.Text.RegularExpressions.Regex.Replace(
                    row.Mongolian, parts[0].Trim(), parts[1].Trim());
                if (replaced != row.Mongolian) { row.Mongolian = replaced; changed++; }
            }
        }
        Status = $"Regex rules applied: {changed} cell(s) changed.";
    }

    private void BatchTrim()
    {
        int changed = 0;
        foreach (TranslationRowViewModel row in Rows)
        {
            string trimmed = System.Text.RegularExpressions.Regex.Replace(row.Mongolian.Trim(), "\\s+", " ");
            if (trimmed != row.Mongolian) { row.Mongolian = trimmed; changed++; }
        }
        Status = $"Batch trim done: {changed} row(s) cleaned.";
    }

    private void LaunchGame()
    {
        if (string.IsNullOrWhiteSpace(_gameExePath) || !File.Exists(_gameExePath))
        {
            Status = "Pick the game first with One-Click Setup.";
            return;
        }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = _gameExePath,
            WorkingDirectory = Path.GetDirectoryName(_gameExePath),
            UseShellExecute = true,
        });
        Status = "Game launched. Play - English text auto-translates to Mongolian. F9 / Alt+T toggles, Alt+R reloads.";
    }

    /// <summary>
    /// Unity-AutoTranslator style machine translation: sends untranslated
    /// English strings to Google Translate (en -> mn), grammar-fixes the
    /// result with the Mongol zuv bichih rules, and fills the rows.
    /// </summary>
    private async Task<string?> MachineTranslateAsync(string english)
    {
        try
        {
            string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=mn&dt=t&q="
                         + Uri.EscapeDataString(english);
            string json = await Http.GetStringAsync(url);
            using JsonDocument doc = JsonDocument.Parse(json);
            var parts = new List<string>();
            foreach (JsonElement segment in doc.RootElement[0].EnumerateArray())
            {
                if (segment.GetArrayLength() > 0 && segment[0].ValueKind == JsonValueKind.String)
                {
                    parts.Add(segment[0].GetString() ?? string.Empty);
                }
            }
            string translated = string.Concat(parts).Trim();
            return translated.Length == 0 ? null : MongolianGrammarValidator.Fix(translated);
        }
        catch
        {
            return null;
        }
    }

    private async Task AutoTranslateRowsAsync()
    {
        if (_autoBusy) return;
        var pending = Rows.Where(r => !string.IsNullOrWhiteSpace(r.Source)
                                      && string.IsNullOrWhiteSpace(r.Mongolian)).ToList();
        if (pending.Count == 0)
        {
            Status = "Nothing untranslated. Import untranslated-mn.txt from the game, or play with Watch mode on.";
            return;
        }
        _autoBusy = true;
        int done = 0;
        try
        {
            foreach (TranslationRowViewModel row in pending)
            {
                Status = $"Auto-translating… {done}/{pending.Count}: {row.Source}";
                string? translated = await MachineTranslateAsync(row.Source);
                if (translated is not null)
                {
                    row.Mongolian = translated;
                    done++;
                }
                await Task.Delay(120); // be gentle with the free endpoint
            }
            RefreshSummary();
            Status = $"Auto-translated {done}/{pending.Count} strings. Review them, then Save — the game hot-reloads.";
        }
        finally
        {
            _autoBusy = false;
        }
    }

    private void ToggleWatch()
    {
        if (_watching)
        {
            _watching = false;
            _watchTimer.Stop();
            OnPropertyChanged(nameof(WatchButtonText));
            Status = "Watch mode off.";
            return;
        }
        if (string.IsNullOrWhiteSpace(FilePath))
        {
            Status = "First Open the game's AnyFontUnity\\translation-mn.csv (inside the game folder), then start Watch mode.";
            return;
        }
        _watching = true;
        _watchTimer.Start();
        OnPropertyChanged(nameof(WatchButtonText));
        Status = "Watching the game folder: new English strings will be auto-translated and saved automatically. Play the game!";
    }

    private async Task WatchTickAsync()
    {
        if (!_watching || _autoBusy || string.IsNullOrWhiteSpace(FilePath)) return;
        string dir = Path.GetDirectoryName(FilePath) ?? string.Empty;
        string untranslatedPath = Path.Combine(dir, "untranslated-mn.txt");
        if (!File.Exists(untranslatedPath)) return;
        try
        {
            var existing = new HashSet<string>(Rows.Select(r => r.Source), StringComparer.OrdinalIgnoreCase);
            int added = 0;
            foreach (string line in File.ReadAllLines(untranslatedPath))
            {
                string source = line.Trim().TrimEnd(',').Trim('"');
                if (source.Length == 0 || !existing.Add(source)) continue;
                var row = new TranslationRowViewModel { Source = source, Mongolian = string.Empty };
                row.RefreshIssue();
                Rows.Add(row);
                added++;
            }
            if (added == 0) return;
            RefreshSummary();
            Status = $"Found {added} new string(s) from the game. Auto-translating…";
            await AutoTranslateRowsAsync();
            Save();
            Status = $"Auto-translated and saved. The game will show Mongolian within a second. (Watching…)";
        }
        catch (Exception ex)
        {
            Status = $"Watch mode: {ex.Message}";
        }
    }

    private void RefreshSummary()
    {
        OnPropertyChanged(nameof(CoverageText));
        OnPropertyChanged(nameof(FilteredRows));
    }

    private void SetRows(IEnumerable<TranslationEntry> entries)
    {
        Rows.Clear();
        foreach (TranslationEntry entry in entries.OrderBy(e => e.Source, StringComparer.OrdinalIgnoreCase))
        {
            var row = new TranslationRowViewModel { Source = entry.Source, Mongolian = entry.Mongolian };
            row.RefreshIssue();
            Rows.Add(row);
        }
        RefreshSummary();
    }

    private void Open()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Translation dictionary (*.csv)|*.csv|All files (*.*)|*.*",
            Title = "Open translation-mn.csv",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            FilePath = dialog.FileName;
            SetRows(MongolianGameTranslator.ImportCsv(File.ReadAllText(FilePath)));
            Status = $"Loaded {Rows.Count} entries from {Path.GetFileName(FilePath)}.";
        }
        catch (Exception ex)
        {
            Status = $"Could not open: {ex.Message}";
        }
    }

    private void Save()
    {
        string path = FilePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            var dialog = new SaveFileDialog
            {
                Filter = "Translation dictionary (*.csv)|*.csv",
                FileName = "translation-mn.csv",
                Title = "Save translation dictionary",
            };
            if (dialog.ShowDialog() != true) return;
            path = dialog.FileName;
            FilePath = path;
        }
        try
        {
            var translator = new MongolianGameTranslator(
                Rows.Where(r => !string.IsNullOrWhiteSpace(r.Source) && !string.IsNullOrWhiteSpace(r.Mongolian))
                    .Select(r => new TranslationEntry(r.Source.Trim(), r.Mongolian.Trim())));
            File.WriteAllText(path, translator.ExportCsv());
            Status = $"Saved {translator.Count} entries to {Path.GetFileName(path)}. " +
                     "The running game hot-reloads it within a second.";
        }
        catch (Exception ex)
        {
            Status = $"Could not save: {ex.Message}";
        }
    }

    private void LoadGlossary()
    {
        SetRows(MongolianGameTranslator.BuiltInGlossary
            .Concat(MongolianPatternTranslator.BuiltInPatterns));
        Status = $"Built-in glossary + patterns loaded ({Rows.Count} entries). Save to make your own dictionary.";
    }

    private void ImportUntranslated()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Untranslated strings (*.txt;*.csv)|*.txt;*.csv|All files (*.*)|*.*",
            Title = "Import untranslated-mn.txt from the game folder",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var existing = new HashSet<string>(Rows.Select(r => r.Source), StringComparer.OrdinalIgnoreCase);
            int added = 0;
            foreach (string line in File.ReadAllLines(dialog.FileName))
            {
                string source = line.Trim().TrimEnd(',').Trim('"');
                if (source.Length == 0 || !existing.Add(source)) continue;
                var row = new TranslationRowViewModel { Source = source, Mongolian = string.Empty };
                row.RefreshIssue();
                Rows.Add(row);
                added++;
            }
            RefreshSummary();
            Status = $"Imported {added} untranslated string(s). Fill the Mongolian column, then Save.";
        }
        catch (Exception ex)
        {
            Status = $"Could not import: {ex.Message}";
        }
    }

    private void FixAll()
    {
        int fixedCount = 0;
        foreach (TranslationRowViewModel row in Rows)
        {
            string corrected = MongolianGrammarValidator.Fix(row.Mongolian);
            if (!string.Equals(corrected, row.Mongolian, StringComparison.Ordinal))
            {
                row.Mongolian = corrected;
                fixedCount++;
            }
        }
        RefreshSummary();
        Status = fixedCount == 0
            ? "No grammar issues to fix. ✓"
            : $"Fixed grammar in {fixedCount} entr{(fixedCount == 1 ? "y" : "ies")}.";
    }

    private void CheckSpelling()
    {
        Status = "Loading dict-mn spellchecker (621k stems)…";
        Task.Run(() =>
        {
            MongolianSpellChecker checker = MongolianSpellChecker.Shared;
            int unknown = 0;
            foreach (TranslationRowViewModel row in Rows)
            {
                IReadOnlyList<string> words = checker.FindUnknownWords(row.Mongolian);
                if (words.Count > 0)
                {
                    unknown += words.Count;
                }
            }
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                Status = unknown == 0
                    ? $"Spellcheck ✓ — all words recognised ({checker.StemCount:N0} stems)."
                    : $"Spellcheck: {unknown} unknown word(s). They may be names or typos — review them.";
            });
        });
    }
}
