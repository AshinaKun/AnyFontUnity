using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AnyFontUnity.Core.Translation;

/// <summary>One fan-translation dictionary row: original game text and its Mongolian translation.</summary>
public sealed record TranslationEntry(string Source, string Mongolian, string? Context = null);

/// <summary>Result of translating one string. <see cref="Found"/> is false when no dictionary entry matched.</summary>
public sealed record TranslationResult(
    string Source,
    string Mongolian,
    bool Found,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Mongolian (Cyrillic) game-translation dictionary for AnyFontUnity.
///
/// AnyFontUnity already replaces fonts at runtime so translated text can render;
/// this service is the translation half of that workflow. It ships a built-in
/// English -&gt; Mongolian game-UI glossary, lets fan translators merge their own
/// CSV/JSON dictionaries on top of it (user entries win), and validates that
/// placeholders such as {0}, %s and &lt;color&gt; tags survive translation.
///
/// It is deliberately an exact-match dictionary, not a machine translator:
/// game strings must be translated by a person (or reviewed by one) so that
/// context, placeholders and line length stay correct in-game.
/// </summary>
public sealed class MongolianGameTranslator
{
    /// <summary>All 35 Mongolian Cyrillic letters, upper and lower case, plus the tugrik sign.</summary>
    public const string RequiredMongolianCharacters =
        "АБВГДЕЁЖЗИЙКЛМНОӨПРСТУҮФХЦЧШЩЪЫЬЭЮЯ" +
        "абвгдеёжзийклмноөпрстуүфхцчшщъыьэюя" +
        "₮";

    /// <summary>
    /// The two letters Mongolian adds to the Russian alphabet. They live in
    /// Cyrillic Extended (U+04AE/U+04AF and U+04E8/U+04E9), outside the
    /// U+0400-U+045F range many font atlases stop at, which is why Mongolian
    /// text so often renders with boxes or fallback glyphs.
    /// </summary>
    public const string MongolianSpecificCharacters = "ӨөҮү";

    private static readonly Regex PlaceholderRegex = new(
        @"\{\d+(?:[^}]*)\}|%[sdif]|</?[A-Za-z][^>]*>",
        RegexOptions.Compiled);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    private readonly Dictionary<string, TranslationEntry> _entries;

    public MongolianGameTranslator(IEnumerable<TranslationEntry>? entries = null)
    {
        _entries = new Dictionary<string, TranslationEntry>(StringComparer.OrdinalIgnoreCase);
        if (entries is not null)
        {
            Merge(entries);
        }
    }

    public int Count => _entries.Count;

    public IReadOnlyCollection<TranslationEntry> Entries => _entries.Values;

    /// <summary>Translator preloaded with the built-in game-UI glossary.</summary>
    public static MongolianGameTranslator CreateWithBuiltInGlossary() => new(BuiltInGlossary);

    /// <summary>Adds entries; later entries override earlier ones for the same source text.</summary>
    public void Merge(IEnumerable<TranslationEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        foreach (TranslationEntry entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Source) || string.IsNullOrWhiteSpace(entry.Mongolian))
            {
                continue;
            }

            _entries[NormalizeKey(entry.Source)] = entry with
            {
                Source = entry.Source.Trim(),
                Mongolian = entry.Mongolian.Trim()
            };
        }
    }

    public TranslationResult Translate(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return new TranslationResult(source ?? string.Empty, source ?? string.Empty, false, []);
        }

        string trimmed = source.Trim();
        if (_entries.TryGetValue(NormalizeKey(trimmed), out TranslationEntry? entry))
        {
            return new TranslationResult(
                source,
                entry.Mongolian,
                true,
                ValidatePlaceholders(trimmed, entry.Mongolian));
        }

        return new TranslationResult(source, source, false, []);
    }

    public IReadOnlyList<TranslationResult> TranslateLines(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines.Select(Translate).ToList();
    }

    /// <summary>
    /// Warns when a translation drops or invents a placeholder/tag compared with the source,
    /// which is the most common way fan translations crash or garble a game UI.
    /// </summary>
    public static IReadOnlyList<string> ValidatePlaceholders(string source, string translation)
    {
        var warnings = new List<string>();
        List<string> sourceTokens = PlaceholderRegex.Matches(source ?? string.Empty)
            .Select(m => m.Value).OrderBy(t => t, StringComparer.Ordinal).ToList();
        List<string> translationTokens = PlaceholderRegex.Matches(translation ?? string.Empty)
            .Select(m => m.Value).OrderBy(t => t, StringComparer.Ordinal).ToList();

        foreach (string token in sourceTokens.Except(translationTokens))
        {
            warnings.Add($"Translation is missing placeholder/tag '{token}' from the source text.");
        }

        foreach (string token in translationTokens.Except(sourceTokens))
        {
            warnings.Add($"Translation adds placeholder/tag '{token}' that is not in the source text.");
        }

        return warnings;
    }

    // ---------- CSV (source,mongolian,context) ----------

    public string ExportCsv()
    {
        var sb = new StringBuilder();
        sb.AppendLine("source,mongolian,context");
        foreach (TranslationEntry entry in _entries.Values.OrderBy(e => e.Source, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append(CsvEscape(entry.Source)).Append(',')
              .Append(CsvEscape(entry.Mongolian)).Append(',')
              .AppendLine(CsvEscape(entry.Context ?? string.Empty));
        }

        return sb.ToString();
    }

    public static IReadOnlyList<TranslationEntry> ImportCsv(string csv)
    {
        ArgumentNullException.ThrowIfNull(csv);
        var entries = new List<TranslationEntry>();
        List<List<string>> rows = ParseCsv(csv);
        for (int i = 0; i < rows.Count; i++)
        {
            List<string> row = rows[i];
            if (row.Count < 2)
            {
                continue;
            }

            // Skip the header row written by ExportCsv.
            if (i == 0 &&
                row[0].Trim().Equals("source", StringComparison.OrdinalIgnoreCase) &&
                row[1].Trim().Equals("mongolian", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            entries.Add(new TranslationEntry(
                row[0].Trim(),
                row[1].Trim(),
                row.Count > 2 && !string.IsNullOrWhiteSpace(row[2]) ? row[2].Trim() : null));
        }

        return entries;
    }

    // ---------- JSON ([{"source": "...", "mongolian": "...", "context": "..."}]) ----------

    public string ExportJson() => JsonSerializer.Serialize(
        _entries.Values.OrderBy(e => e.Source, StringComparer.OrdinalIgnoreCase).ToList(),
        JsonOptions);

    public static IReadOnlyList<TranslationEntry> ImportJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        List<TranslationEntry>? entries = JsonSerializer.Deserialize<List<TranslationEntry>>(json, JsonOptions);
        return entries ?? [];
    }

    private static string NormalizeKey(string text) =>
        Regex.Replace(text.Trim(), @"\s+", " ");

    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }

    private static List<List<string>> ParseCsv(string csv)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < csv.Length; i++)
        {
            char c = csv[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < csv.Length && csv[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(field.ToString());
                field.Clear();
                if (row.Count > 1 || !string.IsNullOrWhiteSpace(row[0]))
                {
                    rows.Add(row);
                }

                row = new List<string>();
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// Starter English -&gt; Mongolian game-UI glossary. Fan translators can export it,
    /// edit it for their game, and merge their dictionary back over it.
    /// </summary>
    public static IReadOnlyList<TranslationEntry> BuiltInGlossary { get; } =
    [
        new("New Game", "Шинэ тоглоом", "Main menu"),
        new("Continue", "Үргэлжлүүлэх", "Main menu"),
        new("Load Game", "Тоглоом ачаалах", "Main menu"),
        new("Save Game", "Тоглоом хадгалах", "Main menu"),
        new("Save", "Хадгалах"),
        new("Load", "Ачаалах"),
        new("Settings", "Тохиргоо", "Main menu"),
        new("Options", "Сонголтууд", "Main menu"),
        new("Start", "Эхлэх"),
        new("Play", "Тоглох"),
        new("Pause", "Түр зогсоох"),
        new("Resume", "Үргэлжлүүлэх"),
        new("Quit", "Гарах"),
        new("Exit", "Гарах"),
        new("Back", "Буцах"),
        new("Cancel", "Цуцлах"),
        new("Confirm", "Баталгаажуулах"),
        new("Yes", "Тийм"),
        new("No", "Үгүй"),
        new("OK", "За"),
        new("Apply", "Хэрэглэх"),
        new("Reset", "Дахин тохируулах"),
        new("Delete", "Устгах"),
        new("Language", "Хэл", "Settings"),
        new("Audio", "Дуу", "Settings"),
        new("Music", "Хөгжим", "Settings"),
        new("Sound Effects", "Дууны эффект", "Settings"),
        new("Volume", "Дууны хэмжээ", "Settings"),
        new("Graphics", "График", "Settings"),
        new("Resolution", "Дэлгэцийн нягтрал", "Settings"),
        new("Fullscreen", "Бүтэн дэлгэц", "Settings"),
        new("Windowed", "Цонхтой", "Settings"),
        new("Controls", "Удирдлага", "Settings"),
        new("Keyboard", "Гар", "Settings"),
        new("Mouse", "Хулгана", "Settings"),
        new("Difficulty", "Хүндрэл", "Settings"),
        new("Easy", "Хялбар"),
        new("Normal", "Энгийн"),
        new("Hard", "Хэцүү"),
        new("Level", "Түвшин"),
        new("Score", "Оноо"),
        new("Health", "Эрүүл мэнд"),
        new("Inventory", "Эд зүйлс"),
        new("Map", "Газрын зураг"),
        new("Quest", "Даалгавар"),
        new("Mission", "Даалгавар"),
        new("Character", "Дүр"),
        new("Player", "Тоглогч"),
        new("Enemy", "Дайсан"),
        new("Attack", "Довтлох"),
        new("Defend", "Хамгаалах"),
        new("Jump", "Үсрэх"),
        new("Run", "Гүйх"),
        new("Walk", "Алхах"),
        new("Interact", "Харилцах"),
        new("Talk", "Ярилцах"),
        new("Buy", "Худалдаж авах"),
        new("Sell", "Зарах"),
        new("Shop", "Дэлгүүр"),
        new("Gold", "Алт"),
        new("Money", "Мөнгө"),
        new("Item", "Эд зүйл"),
        new("Weapon", "Зэвсэг"),
        new("Armor", "Хуяг"),
        new("Loading", "Ачаалж байна"),
        new("Please wait", "Түр хүлээнэ үү"),
        new("Game Over", "Тоглоом дууслаа"),
        new("Victory", "Ялалт"),
        new("Defeat", "Ялагдал"),
        new("You died", "Та үхлээ"),
        new("Checkpoint", "Хяналтын цэг"),
        new("Tutorial", "Заавар"),
        new("Help", "Тусламж"),
        new("Credits", "Бүтээгчид"),
        new("Version", "Хувилбар"),
        new("Username", "Хэрэглэгчийн нэр"),
        new("Password", "Нууц үг"),
        new("Login", "Нэвтрэх"),
        new("Logout", "Гарах"),
        new("Multiplayer", "Олон тоглогч"),
        new("Single Player", "Ганц тоглогч"),
        new("Online", "Онлайн"),
        new("Offline", "Оффлайн"),
        new("Connect", "Холбогдох"),
        new("Disconnect", "Холболтыг салгах"),
        new("Server", "Сервер"),
        new("Update", "Шинэчлэх"),
        new("Download", "Татах"),
        new("Install", "Суулгах"),
        new("Error", "Алдаа"),
        new("Warning", "Анхааруулга"),
        new("Success", "Амжилттай"),
        new("Failed", "Амжилтгүй"),
        new("Are you sure?", "Та итгэлтэй байна уу?"),
        new("Press any key to continue", "Үргэлжлүүлэхийн тулд ямар нэг товч дарна уу"),
        new("Hello", "Сайн байна уу"),
        new("Thank you", "Баярлалаа"),
        new("Goodbye", "Баяртай"),
        new("Friend", "Найз"),
        new("Horse", "Морь"),
        new("Mountain", "Уул"),
        new("River", "Гол"),
        new("Home", "Гэр")
    ];
}
