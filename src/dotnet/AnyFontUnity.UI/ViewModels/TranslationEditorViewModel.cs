using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using AnyFontUnity.Core.Translation;
using Microsoft.Win32;

namespace AnyFontUnity.UI.ViewModels;

/// <summary>One editable dictionary row in the translation editor.</summary>
public sealed class TranslationRowViewModel : ObservableObject
{
    private string _source = string.Empty;
    private string _mongolian = string.Empty;
    private string _issue = string.Empty;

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
