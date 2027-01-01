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

        // Pattern entries (user patterns win over built-in patterns).
        string? patterned = MongolianPatternTranslator.TryTranslate(
            trimmed, _entries.Values.Where(e => MongolianPatternTranslator.IsPattern(e.Source)))
            ?? MongolianPatternTranslator.TryTranslate(trimmed, MongolianPatternTranslator.BuiltInPatterns);
        if (patterned is not null)
        {
            return new TranslationResult(source, patterned, true, []);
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
        new("Home", "Гэр"),
        new("Main Menu", "Үндсэн цэс", "Menu"),
        new("Pause Menu", "Түр зогсоох цэс", "Menu"),
        new("New", "Шинэ", "Menu"),
        new("Open", "Нээх", "Menu"),
        new("Close", "Хаах", "Menu"),
        new("Create", "Үүсгэх", "Menu"),
        new("Create Character", "Дүр үүсгэх", "Menu"),
        new("Select", "Сонгох", "Menu"),
        new("Select Character", "Дүр сонгох", "Menu"),
        new("Choose", "Сонгох", "Menu"),
        new("Next", "Дараах", "Menu"),
        new("Previous", "Өмнөх", "Menu"),
        new("Finish", "Дуусгах", "Menu"),
        new("Done", "Болсон", "Menu"),
        new("Skip", "Алгасах", "Menu"),
        new("Retry", "Дахин оролдох", "Menu"),
        new("Restart", "Дахин эхлүүлэх", "Menu"),
        new("Restart Level", "Түвшинг дахин эхлүүлэх", "Menu"),
        new("Quit to Menu", "Цэс рүү гарах", "Menu"),
        new("Quit Game", "Тоглоомоос гарах", "Menu"),
        new("Exit Game", "Тоглоомоос гарах", "Menu"),
        new("Return", "Буцах", "Menu"),
        new("Return to Menu", "Цэс рүү буцах", "Menu"),
        new("Continue Game", "Тоглоомыг үргэлжлүүлэх", "Menu"),
        new("Start Game", "Тоглоом эхлүүлэх", "Menu"),
        new("Load Checkpoint", "Хяналтын цэгээс ачаалах", "Menu"),
        new("Save and Exit", "Хадгалаад гарах", "Menu"),
        new("Save Slot", "Хадгалах байр", "Menu"),
        new("Empty Slot", "Хоосон байр", "Menu"),
        new("Slot", "Байр", "Menu"),
        new("Profile", "Профайл", "Menu"),
        new("Profiles", "Профайлууд", "Menu"),
        new("Achievements", "Амжилтууд", "Menu"),
        new("Achievement Unlocked", "Амжилт нээгдлээ", "Menu"),
        new("Leaderboard", "Шилдэгүүдийн жагсаалт", "Menu"),
        new("Statistics", "Статистик", "Menu"),
        new("Stats", "Үзүүлэлтүүд", "Menu"),
        new("Records", "Рекордууд", "Menu"),
        new("High Score", "Хамгийн өндөр оноо", "Menu"),
        new("Best Score", "Шилдэг оноо", "Menu"),
        new("Game Mode", "Тоглоомын горим", "Menu"),
        new("Story Mode", "Түүхэн горим", "Menu"),
        new("Campaign", "Аян", "Menu"),
        new("Chapter", "Бүлэг", "Menu"),
        new("Episode", "Анги", "Menu"),
        new("Stage", "Шат", "Menu"),
        new("World", "Ертөнц", "Menu"),
        new("Zone", "Бүс", "Menu"),
        new("Area", "Талбай", "Menu"),
        new("Location", "Байршил", "Menu"),
        new("Destination", "Очих газар", "Menu"),
        new("Gallery", "Зургийн цомог", "Menu"),
        new("Extras", "Нэмэлт зүйлс", "Menu"),
        new("Bonus", "Урамшуулал", "Menu"),
        new("Reward", "Шагнал", "Menu"),
        new("Rewards", "Шагналууд", "Menu"),
        new("Daily Reward", "Өдрийн шагнал", "Menu"),
        new("Claim", "Авах", "Menu"),
        new("Claim Reward", "Шагнал авах", "Menu"),
        new("General", "Ерөнхий", "Settings"),
        new("Gameplay", "Тоглоомын явц", "Settings"),
        new("Display", "Дэлгэц", "Settings"),
        new("Brightness", "Гэрэлтүүлэг", "Settings"),
        new("Contrast", "Тодрол", "Settings"),
        new("Gamma", "Гамма", "Settings"),
        new("Field of View", "Харааны талбай", "Settings"),
        new("VSync", "VSync", "Settings"),
        new("Frame Rate", "Кадрын хурд", "Settings"),
        new("FPS", "FPS", "Settings"),
        new("Quality", "Чанар", "Settings"),
        new("Texture Quality", "Текстурын чанар", "Settings"),
        new("Shadow Quality", "Сүүдрийн чанар", "Settings"),
        new("Anti-Aliasing", "Ирмэг зөөлрүүлэх", "Settings"),
        new("Motion Blur", "Хөдөлгөөний бүдэгрэл", "Settings"),
        new("Depth of Field", "Талбайн гүн", "Settings"),
        new("Reflections", "Тусгал", "Settings"),
        new("Effects", "Эффектүүд", "Settings"),
        new("Master Volume", "Ерөнхий дуу", "Settings"),
        new("Music Volume", "Хөгжмийн дуу", "Settings"),
        new("SFX Volume", "Эффектийн дуу", "Settings"),
        new("Voice Volume", "Хоолойн дуу", "Settings"),
        new("Mute", "Дуугүй болгох", "Settings"),
        new("Unmute", "Дууг нээх", "Settings"),
        new("Subtitles", "Хадмал орчуулга", "Settings"),
        new("Subtitle", "Хадмал", "Settings"),
        new("Camera", "Камер", "Settings"),
        new("Sensitivity", "Мэдрэмж", "Settings"),
        new("Mouse Sensitivity", "Хулганы мэдрэмж", "Settings"),
        new("Invert Y", "Y тэнхлэгийг эргүүлэх", "Settings"),
        new("Controller", "Удирдлага", "Settings"),
        new("Gamepad", "Геймпад", "Settings"),
        new("Key Bindings", "Товчлуурын тохиргоо", "Settings"),
        new("Bindings", "Тохиргоо", "Settings"),
        new("Accessibility", "Хүртээмж", "Settings"),
        new("Colorblind Mode", "Өнгө ялгадаггүй горим", "Settings"),
        new("Auto Save", "Автомат хадгалах", "Settings"),
        new("Autosave", "Автомат хадгалах", "Settings"),
        new("Saving", "Хадгалж байна", "Settings"),
        new("Saved", "Хадгалагдлаа", "Settings"),
        new("Game Saved", "Тоглоом хадгалагдлаа", "Settings"),
        new("Save Failed", "Хадгалах амжилтгүй", "Settings"),
        new("Load Failed", "Ачаалах амжилтгүй", "Settings"),
        new("Defaults", "Анхны тохиргоо", "Settings"),
        new("Restore Defaults", "Анхны тохиргоог сэргээх", "Settings"),
        new("Very Low", "Маш бага", "Settings"),
        new("Low", "Бага", "Settings"),
        new("Medium", "Дунд", "Settings"),
        new("High", "Өндөр", "Settings"),
        new("Ultra", "Хэт өндөр", "Settings"),
        new("Custom", "Өөрийн", "Settings"),
        new("On", "Асаалттай", "Settings"),
        new("Off", "Унтраалттай", "Settings"),
        new("Enabled", "Идэвхтэй", "Settings"),
        new("Disabled", "Идэвхгүй", "Settings"),
        new("Show", "Харуулах", "Settings"),
        new("Hide", "Нуух", "Settings"),
        new("Show FPS", "FPS харуулах", "Settings"),
        new("HUD", "Дэлгэцийн мэдээлэл", "Settings"),
        new("Crosshair", "Хараа", "Settings"),
        new("Minimap", "Жижиг газрын зураг", "Settings"),
        new("Compass", "Луужин", "Settings"),
        new("Very Easy", "Маш хялбар", "Difficulty"),
        new("Story", "Түүх", "Difficulty"),
        new("Casual", "Энгийн", "Difficulty"),
        new("Expert", "Мэргэжлийн", "Difficulty"),
        new("Nightmare", "Аймшигт", "Difficulty"),
        new("Hardcore", "Хатуу", "Difficulty"),
        new("Survival", "Амьд үлдэх", "Mode"),
        new("Creative", "Бүтээлч", "Mode"),
        new("Adventure", "Адал явдал", "Mode"),
        new("Sandbox", "Чөлөөт", "Mode"),
        new("Versus", "Эсрэг", "Mode"),
        new("Cooperative", "Хамтын", "Mode"),
        new("Co-op", "Хамтын", "Mode"),
        new("Team Deathmatch", "Багийн тулаан", "Mode"),
        new("Deathmatch", "Тулаан", "Mode"),
        new("Capture the Flag", "Туг булаах", "Mode"),
        new("Battle Royale", "Сүүлчийн амьд үлдэгч", "Mode"),
        new("Health Points", "Амьдралын оноо", "HUD"),
        new("HP", "HP", "HUD"),
        new("MP", "MP", "HUD"),
        new("Mana", "Мана", "HUD"),
        new("Stamina", "Тэсвэр", "HUD"),
        new("Energy", "Эрчим хүч", "HUD"),
        new("Experience", "Туршлага", "HUD"),
        new("Experience Points", "Туршлагын оноо", "HUD"),
        new("XP", "XP", "HUD"),
        new("Level Up", "Түвшин ахилаа", "HUD"),
        new("Points", "Оноо", "HUD"),
        new("Coins", "Зоос", "HUD"),
        new("Gems", "Эрдэнийн чулуу", "HUD"),
        new("Crystal", "Болор", "HUD"),
        new("Lives", "Амь", "HUD"),
        new("Life", "Амь", "HUD"),
        new("Time", "Цаг", "HUD"),
        new("Timer", "Цаг хэмжигч", "HUD"),
        new("Time Left", "Үлдсэн цаг", "HUD"),
        new("Remaining", "Үлдсэн", "HUD"),
        new("Ammo", "Сум", "HUD"),
        new("Ammunition", "Сум", "HUD"),
        new("Reload", "Дахин цэнэглэх", "HUD"),
        new("Weapon Equipped", "Зэвсэг зүүлээ", "HUD"),
        new("Equipped", "Зүүсэн", "HUD"),
        new("Equip", "Зүүх", "HUD"),
        new("Unequip", "Тайлах", "HUD"),
        new("Use", "Хэрэглэх", "HUD"),
        new("Drop", "Хаях", "HUD"),
        new("Pick Up", "Авах", "HUD"),
        new("Collect", "Цуглуулах", "HUD"),
        new("Collected", "Цуглуулсан", "HUD"),
        new("Open Door", "Хаалга нээх", "HUD"),
        new("Locked", "Түгжээтэй", "HUD"),
        new("Unlocked", "Нээгдсэн", "HUD"),
        new("Key", "Түлхүүр", "HUD"),
        new("Key Required", "Түлхүүр хэрэгтэй", "HUD"),
        new("Objective", "Зорилго", "HUD"),
        new("Objectives", "Зорилгууд", "HUD"),
        new("New Objective", "Шинэ зорилго", "HUD"),
        new("Objective Complete", "Зорилго биеллээ", "HUD"),
        new("Quest Complete", "Даалгавар биеллээ", "HUD"),
        new("Quest Failed", "Даалгавар амжилтгүй", "HUD"),
        new("New Quest", "Шинэ даалгавар", "HUD"),
        new("Side Quest", "Хажуугийн даалгавар", "HUD"),
        new("Main Quest", "Үндсэн даалгавар", "HUD"),
        new("Quest Log", "Даалгаврын тэмдэглэл", "HUD"),
        new("Journal", "Тэмдэглэл", "HUD"),
        new("Codex", "Мэдээллийн сан", "HUD"),
        new("Tutorial Complete", "Заавар дууслаа", "HUD"),
        new("Hint", "Сэжүүр", "HUD"),
        new("Tip", "Зөвлөгөө", "HUD"),
        new("Tips", "Зөвлөгөөнүүд", "HUD"),
        new("Press", "Дарна уу", "HUD"),
        new("Hold", "Барьж байх", "HUD"),
        new("Release", "Тавь", "HUD"),
        new("Move", "Хөдлөх", "HUD"),
        new("Look", "Харах", "HUD"),
        new("Aim", "Онилох", "HUD"),
        new("Shoot", "Буудах", "HUD"),
        new("Fire", "Галлах", "HUD"),
        new("Crouch", "Бөхийх", "HUD"),
        new("Sprint", "Хурдлах", "HUD"),
        new("Dash", "Шургах", "HUD"),
        new("Dodge", "Зайлсхийх", "HUD"),
        new("Block", "Хориглох", "HUD"),
        new("Parry", "Цохилтыг няцаах", "HUD"),
        new("Special Attack", "Тусгай довтолгоо", "HUD"),
        new("Ultimate", "Эцсийн чадвар", "HUD"),
        new("Ability", "Чадвар", "HUD"),
        new("Abilities", "Чадварууд", "HUD"),
        new("Skill", "Ур чадвар", "HUD"),
        new("Skills", "Ур чадварууд", "HUD"),
        new("Skill Tree", "Чадварын мод", "HUD"),
        new("Spell", "Шид", "HUD"),
        new("Spells", "Шидүүд", "HUD"),
        new("Magic", "Ид шид", "HUD"),
        new("Cooldown", "Хөрөх хугацаа", "HUD"),
        new("Ready", "Бэлэн", "HUD"),
        new("Not Ready", "Бэлэн биш", "HUD"),
        new("Out of Ammo", "Сум дууслаа", "HUD"),
        new("Low Health", "Амь бага байна", "HUD"),
        new("Critical Health", "Амь аюултай бага", "HUD"),
        new("Checkpoint Reached", "Хяналтын цэгт хүрлээ", "HUD"),
        new("Respawn", "Дахин төрөх", "HUD"),
        new("Revive", "Амьдруулах", "HUD"),
        new("Heal", "Эмчлэх", "HUD"),
        new("Healing", "Эмчилж байна", "HUD"),
        new("Damage", "Хохирол", "HUD"),
        new("Critical Hit", "Ноцтой цохилт", "HUD"),
        new("Miss", "Оносонгүй", "HUD"),
        new("Blocked", "Хориглогдлоо", "HUD"),
        new("Poisoned", "Хордсон", "HUD"),
        new("Burning", "Шатаж байна", "HUD"),
        new("Frozen", "Хөлдсөн", "HUD"),
        new("Stunned", "Ухаан алдсан", "HUD"),
        new("Name", "Нэр", "Character"),
        new("Class", "Ангилал", "Character"),
        new("Race", "Үндэстэн", "Character"),
        new("Gender", "Хүйс", "Character"),
        new("Male", "Эрэгтэй", "Character"),
        new("Female", "Эмэгтэй", "Character"),
        new("Age", "Нас", "Character"),
        new("Appearance", "Гадаад төрх", "Character"),
        new("Hair", "Үс", "Character"),
        new("Face", "Нүүр", "Character"),
        new("Eyes", "Нүд", "Character"),
        new("Skin", "Арьс", "Character"),
        new("Strength", "Хүч", "Stats"),
        new("Dexterity", "Уран чадвар", "Stats"),
        new("Intelligence", "Оюун ухаан", "Stats"),
        new("Wisdom", "Мэргэн ухаан", "Stats"),
        new("Charisma", "Сэтгэл татах чадвар", "Stats"),
        new("Constitution", "Биеийн тэсвэр", "Stats"),
        new("Agility", "Шуурхай байдал", "Stats"),
        new("Luck", "Аз", "Stats"),
        new("Speed", "Хурд", "Stats"),
        new("Attack Power", "Довтолгооны хүч", "Stats"),
        new("Defense", "Хамгаалалт", "Stats"),
        new("Magic Power", "Ид шидийн хүч", "Stats"),
        new("Critical Chance", "Ноцтой цохилтын магадлал", "Stats"),
        new("Resistance", "Тэсвэр", "Stats"),
        new("Weakness", "Сул тал", "Stats"),
        new("Warrior", "Дайчин", "Class"),
        new("Mage", "Шидтэн", "Class"),
        new("Archer", "Харваач", "Class"),
        new("Rogue", "Хулгайч", "Class"),
        new("Priest", "Санваартан", "Class"),
        new("Paladin", "Паладин", "Class"),
        new("Hunter", "Анчин", "Class"),
        new("Knight", "Баатар", "Class"),
        new("Barbarian", "Зэрлэг дайчин", "Class"),
        new("Necromancer", "Үхэгсдийг дуудаж", "Class"),
        new("Healer", "Эмчлэгч", "Class"),
        new("Tank", "Танк", "Class"),
        new("Support", "Дэмжлэг", "Class"),
        new("Hero", "Баатар", "Character"),
        new("Villain", "Муу дүр", "Character"),
        new("Boss", "Дарга", "Character"),
        new("Monster", "Мангас", "Character"),
        new("Creature", "Амьтан", "Character"),
        new("NPC", "NPC", "Character"),
        new("Ally", "Нөхөр", "Character"),
        new("Allies", "Нөхдүүд", "Character"),
        new("Party", "Баг", "Character"),
        new("Team", "Баг", "Character"),
        new("Guild", "Гильд", "Character"),
        new("Clan", "Овог", "Character"),
        new("Faction", "Бүлэглэл", "Character"),
        new("Reputation", "Нэр хүнд", "Character"),
        new("Rank", "Цол", "Character"),
        new("Title", "Цол", "Character"),
        new("Items", "Эд зүйлс", "Items"),
        new("Equipment", "Тоног төхөөрөмж", "Items"),
        new("Helmet", "Дуулга", "Items"),
        new("Shield", "Бамбай", "Items"),
        new("Sword", "Сэлэм", "Items"),
        new("Bow", "Нум", "Items"),
        new("Arrow", "Сум", "Items"),
        new("Arrows", "Сумнууд", "Items"),
        new("Axe", "Сүх", "Items"),
        new("Dagger", "Хутга", "Items"),
        new("Staff", "Таяг", "Items"),
        new("Wand", "Шидэт саваа", "Items"),
        new("Gun", "Буу", "Items"),
        new("Rifle", "Галт буу", "Items"),
        new("Pistol", "Гар буу", "Items"),
        new("Knife", "Хутга", "Items"),
        new("Spear", "Жад", "Items"),
        new("Hammer", "Алх", "Items"),
        new("Mace", "Гуя", "Items"),
        new("Boots", "Гутал", "Items"),
        new("Gloves", "Бээлий", "Items"),
        new("Ring", "Бөгж", "Items"),
        new("Amulet", "Сахиус", "Items"),
        new("Necklace", "Зүүлт", "Items"),
        new("Belt", "Бүс", "Items"),
        new("Cloak", "Нөмрөг", "Items"),
        new("Potion", "Эмийн ундаа", "Items"),
        new("Health Potion", "Эрүүл мэндийн ундаа", "Items"),
        new("Mana Potion", "Мана ундаа", "Items"),
        new("Elixir", "Эликсир", "Items"),
        new("Food", "Хоол", "Items"),
        new("Drink", "Ундаа", "Items"),
        new("Bread", "Талх", "Items"),
        new("Meat", "Мах", "Items"),
        new("Fish", "Загас", "Items"),
        new("Fruit", "Жимс", "Items"),
        new("Vegetable", "Ногоо", "Items"),
        new("Herb", "Эмийн ургамал", "Items"),
        new("Material", "Материал", "Items"),
        new("Materials", "Материалууд", "Items"),
        new("Wood", "Мод", "Items"),
        new("Stone", "Чулуу", "Items"),
        new("Iron", "Төмөр", "Items"),
        new("Steel", "Ган", "Items"),
        new("Silver", "Мөнгө", "Items"),
        new("Copper", "Зэс", "Items"),
        new("Diamond", "Алмааз", "Items"),
        new("Ruby", "Бадмаараг", "Items"),
        new("Emerald", "Маргад", "Items"),
        new("Sapphire", "Нил эрдэнэ", "Items"),
        new("Treasure", "Эрдэнэ", "Items"),
        new("Chest", "Авдар", "Items"),
        new("Loot", "Олз", "Items"),
        new("Rare", "Ховор", "Items"),
        new("Epic", "Туульс", "Items"),
        new("Legendary", "Домогт", "Items"),
        new("Common", "Энгийн", "Items"),
        new("Uncommon", "Ховорхон", "Items"),
        new("Price", "Үнэ", "Shop"),
        new("Cost", "Өртөг", "Shop"),
        new("Free", "Үнэгүй", "Shop"),
        new("Discount", "Хямдрал", "Shop"),
        new("Sale", "Хямдрал", "Shop"),
        new("Sold Out", "Дууссан", "Shop"),
        new("Not Enough Gold", "Алт хүрэхгүй байна", "Shop"),
        new("Not Enough Money", "Мөнгө хүрэхгүй байна", "Shop"),
        new("Inventory Full", "Эд зүйлс дүүрсэн", "Shop"),
        new("Upgrade", "Сайжруулах", "Shop"),
        new("Upgrades", "Сайжруулалтууд", "Shop"),
        new("Craft", "Үйлдвэрлэх", "Shop"),
        new("Crafting", "Үйлдвэрлэл", "Shop"),
        new("Recipe", "Жор", "Shop"),
        new("Repair", "Засварлах", "Shop"),
        new("Sell All", "Бүгдийг зарах", "Shop"),
        new("Buy All", "Бүгдийг авах", "Shop"),
        new("Quantity", "Тоо хэмжээ", "Shop"),
        new("Amount", "Хэмжээ", "Shop"),
        new("Total", "Нийт", "Shop"),
        new("Village", "Тосгон", "World"),
        new("Town", "Хотхон", "World"),
        new("City", "Хот", "World"),
        new("Capital", "Нийслэл", "World"),
        new("Castle", "Цайз", "World"),
        new("Dungeon", "Газар доорх", "World"),
        new("Cave", "Агуй", "World"),
        new("Forest", "Ой", "World"),
        new("Desert", "Цөл", "World"),
        new("Island", "Арал", "World"),
        new("Ocean", "Далай", "World"),
        new("Sea", "Тэнгис", "World"),
        new("Lake", "Нуур", "World"),
        new("Bridge", "Гүүр", "World"),
        new("Road", "Зам", "World"),
        new("Path", "Жимийн зам", "World"),
        new("Gate", "Хаалга", "World"),
        new("Door", "Хаалга", "World"),
        new("Wall", "Хана", "World"),
        new("Tower", "Цамхаг", "World"),
        new("Temple", "Сүм", "World"),
        new("Church", "Сүм", "World"),
        new("Inn", "Дэн буудал", "World"),
        new("Tavern", "Гуанз", "World"),
        new("Market", "Зах", "World"),
        new("Blacksmith", "Дархан", "World"),
        new("Farm", "Ферм", "World"),
        new("Mine", "Уурхай", "World"),
        new("Camp", "Буудал", "World"),
        new("Base", "Бааз", "World"),
        new("Safe Zone", "Аюулгүй бүс", "World"),
        new("Danger Zone", "Аюултай бүс", "World"),
        new("Fast Travel", "Хурдан аялал", "World"),
        new("Travel", "Аялах", "World"),
        new("Explore", "Судлах", "World"),
        new("Discover", "Нээх", "World"),
        new("Discovered", "Нээгдлээ", "World"),
        new("North", "Хойд", "Direction"),
        new("South", "Өмнөд", "Direction"),
        new("East", "Зүүн", "Direction"),
        new("West", "Баруун", "Direction"),
        new("Left", "Зүүн", "Direction"),
        new("Right", "Баруун", "Direction"),
        new("Up", "Дээш", "Direction"),
        new("Down", "Доош", "Direction"),
        new("Forward", "Урагш", "Direction"),
        new("Backward", "Хойш", "Direction"),
        new("Inside", "Дотор", "Direction"),
        new("Outside", "Гадаа", "Direction"),
        new("Entrance", "Орох хаалга", "World"),
        new("Exit Point", "Гарах цэг", "World"),
        new("Day", "Өдөр", "Time"),
        new("Night", "Шөнө", "Time"),
        new("Morning", "Өглөө", "Time"),
        new("Evening", "Орой", "Time"),
        new("Today", "Өнөөдөр", "Time"),
        new("Tomorrow", "Маргааш", "Time"),
        new("Yesterday", "Өчигдөр", "Time"),
        new("Hour", "Цаг", "Time"),
        new("Minute", "Минут", "Time"),
        new("Second", "Секунд", "Time"),
        new("Week", "Долоо хоног", "Time"),
        new("Month", "Сар", "Time"),
        new("Year", "Жил", "Time"),
        new("Season", "Улирал", "Time"),
        new("Spring", "Хавар", "Time"),
        new("Summer", "Зун", "Time"),
        new("Autumn", "Намар", "Time"),
        new("Winter", "Өвөл", "Time"),
        new("Weather", "Цаг агаар", "Weather"),
        new("Rain", "Бороо", "Weather"),
        new("Snow", "Цас", "Weather"),
        new("Storm", "Шуурга", "Weather"),
        new("Wind", "Салхи", "Weather"),
        new("Sun", "Нар", "Weather"),
        new("Moon", "Сар", "Weather"),
        new("Star", "Од", "Weather"),
        new("Cloud", "Үүл", "Weather"),
        new("Fog", "Манан", "Weather"),
        new("Thunder", "Аянга", "Weather"),
        new("Lightning", "Цахилгаан", "Weather"),
        new("Join", "Нэгдэх", "Multiplayer"),
        new("Join Game", "Тоглоомд нэгдэх", "Multiplayer"),
        new("Host", "Зохион байгуулагч", "Multiplayer"),
        new("Create Room", "Өрөө үүсгэх", "Multiplayer"),
        new("Room", "Өрөө", "Multiplayer"),
        new("Lobby", "Лобби", "Multiplayer"),
        new("Players", "Тоглогчид", "Multiplayer"),
        new("Waiting for players", "Тоглогчдыг хүлээж байна", "Multiplayer"),
        new("Ready Check", "Бэлэн шалгалт", "Multiplayer"),
        new("Not Ready Yet", "Одоогоор бэлэн биш", "Multiplayer"),
        new("Invite", "Урих", "Multiplayer"),
        new("Invite Friend", "Найзыг урих", "Multiplayer"),
        new("Friends", "Найзууд", "Social"),
        new("Add Friend", "Найз нэмэх", "Social"),
        new("Block Player", "Тоглогчийг хаах", "Social"),
        new("Report", "Мэдээлэх", "Social"),
        new("Chat", "Чат", "Social"),
        new("Message", "Зурвас", "Social"),
        new("Send", "Илгээх", "Social"),
        new("Voice Chat", "Дуут чат", "Social"),
        new("Emote", "Сэтгэл хөдлөл", "Social"),
        new("Ping", "Пинг", "Multiplayer"),
        new("Latency", "Хоцрогдол", "Multiplayer"),
        new("Connection Lost", "Холболт тасарлаа", "Multiplayer"),
        new("Reconnect", "Дахин холбогдох", "Multiplayer"),
        new("Reconnecting", "Дахин холбогдож байна", "Multiplayer"),
        new("Disconnected", "Холболт саллаа", "Multiplayer"),
        new("Kicked", "Хөөгдлөө", "Multiplayer"),
        new("Banned", "Хориглогдлоо", "Multiplayer"),
        new("Match Found", "Тоглолт олдлоо", "Multiplayer"),
        new("Searching", "Хайж байна", "Multiplayer"),
        new("Searching for match", "Тоглолт хайж байна", "Multiplayer"),
        new("Matchmaking", "Тоглолт тааруулах", "Multiplayer"),
        new("Round", "Үе", "Multiplayer"),
        new("Match", "Тоглолт", "Multiplayer"),
        new("Winner", "Ялагч", "Multiplayer"),
        new("Loser", "Ялагдагч", "Multiplayer"),
        new("Draw", "Тэнцээ", "Multiplayer"),
        new("Tie", "Тэнцээ", "Multiplayer"),
        new("Spectate", "Үзэх", "Multiplayer"),
        new("Spectator", "Үзэгч", "Multiplayer"),
        new("Loading...", "Ачаалж байна...", "System"),
        new("Please Wait...", "Түр хүлээнэ үү...", "System"),
        new("Connecting", "Холбогдож байна", "System"),
        new("Connected", "Холбогдлоо", "System"),
        new("Downloading", "Татаж байна", "System"),
        new("Installing", "Суулгаж байна", "System"),
        new("Updating", "Шинэчилж байна", "System"),
        new("Update Available", "Шинэчлэл байна", "System"),
        new("New Version Available", "Шинэ хувилбар байна", "System"),
        new("Restart Required", "Дахин эхлүүлэх шаардлагатай", "System"),
        new("Connection Failed", "Холболт амжилтгүй", "System"),
        new("Network Error", "Сүлжээний алдаа", "System"),
        new("Server Error", "Серверийн алдаа", "System"),
        new("Unknown Error", "Тодорхойгүй алдаа", "System"),
        new("Something went wrong", "Ямар нэг зүйл буруу боллоо", "System"),
        new("Try Again", "Дахин оролдоно уу", "System"),
        new("Retry?", "Дахин оролдох уу?", "System"),
        new("Continue?", "Үргэлжлүүлэх үү?", "System"),
        new("Press Start", "Start дарна уу", "System"),
        new("Press Enter", "Enter дарна уу", "System"),
        new("Click to Continue", "Үргэлжлүүлэхийн тулд дарна уу", "System"),
        new("Tap to Continue", "Үргэлжлүүлэхийн тулд хүрнэ үү", "System"),
        new("Are you sure you want to quit?", "Та үнэхээр гарах уу?", "System"),
        new("Unsaved Progress", "Хадгалаагүй явц", "System"),
        new("All progress will be lost", "Бүх явц алга болно", "System"),
        new("This action cannot be undone", "Энэ үйлдлийг буцаах боломжгүй", "System"),
        new("Overwrite", "Дарж бичих", "System"),
        new("Overwrite Save?", "Хадгалалтыг дарж бичих үү?", "System"),
        new("Delete Save?", "Хадгалалтыг устгах уу?", "System"),
        new("Welcome", "Тавтай морил", "System"),
        new("Welcome Back", "Дахин тавтай морил", "System"),
        new("Thank You For Playing", "Тоглосонд баярлалаа", "System"),
        new("Thanks for playing", "Тоглосонд баярлалаа", "System"),
        new("Congratulations", "Баяр хүргэе", "System"),
        new("Well Done", "Сайн байна", "System"),
        new("Good Luck", "Амжилт хүсье", "System"),
        new("Good Game", "Сайн тоглолт", "System"),
        new("Better Luck Next Time", "Дараагийн удаа аз таарна", "System"),
        new("New Record", "Шинэ рекорд", "System"),
        new("Personal Best", "Хувийн шилдэг", "System"),
        new("New Item", "Шинэ эд зүйл", "System"),
        new("New Weapon", "Шинэ зэвсэг", "System"),
        new("New Skill", "Шинэ чадвар", "System"),
        new("New Area Discovered", "Шинэ талбай нээгдлээ", "System"),
        new("Yes, please", "Тийм, гуйя", "Dialogue"),
        new("No, thank you", "Үгүй, баярлалаа", "Dialogue"),
        new("Maybe", "Магадгүй", "Dialogue"),
        new("I don't know", "Би мэдэхгүй", "Dialogue"),
        new("I understand", "Би ойлголоо", "Dialogue"),
        new("I see", "Ойлголоо", "Dialogue"),
        new("Of course", "Мэдээж", "Dialogue"),
        new("Sorry", "Уучлаарай", "Dialogue"),
        new("Excuse me", "Уучлаарай", "Dialogue"),
        new("Please", "Гуйя", "Dialogue"),
        new("Help me", "Надад туслаач", "Dialogue"),
        new("Follow me", "Намайг дагаарай", "Dialogue"),
        new("Wait", "Хүлээгээрэй", "Dialogue"),
        new("Stop", "Зогс", "Dialogue"),
        new("Go", "Яв", "Dialogue"),
        new("Come here", "Энд ир", "Dialogue"),
        new("Look out", "Болгоомжтой", "Dialogue"),
        new("Watch out", "Болгоомжтой", "Dialogue"),
        new("Hurry", "Яараарай", "Dialogue"),
        new("Let's go", "Явцгаая", "Dialogue"),
        new("Over here", "Энд байна", "Dialogue"),
        new("Over there", "Тэнд байна", "Dialogue"),
        new("Who are you?", "Та хэн бэ?", "Dialogue"),
        new("What happened?", "Юу болсон бэ?", "Dialogue"),
        new("Where am I?", "Би хаана байна вэ?", "Dialogue"),
        new("How are you?", "Та сайн байна уу?", "Dialogue"),
        new("I'm fine", "Би зүгээр", "Dialogue"),
        new("Good morning", "Өглөөний мэнд", "Dialogue"),
        new("Good evening", "Оройн мэнд", "Dialogue"),
        new("Good night", "Сайхан амраарай", "Dialogue"),
        new("See you later", "Дараа уулзъя", "Dialogue"),
        new("See you soon", "Удахгүй уулзъя", "Dialogue"),
        new("Goodbye for now", "Одоогоор баяртай", "Dialogue"),
        new("King", "Хаан", "People"),
        new("Queen", "Хатан", "People"),
        new("Prince", "Хунтайж", "People"),
        new("Princess", "Гүнж", "People"),
        new("Lord", "Эрхэм", "People"),
        new("Lady", "Хатагтай", "People"),
        new("Sir", "Ноён", "People"),
        new("Master", "Багш", "People"),
        new("Teacher", "Багш", "People"),
        new("Student", "Сурагч", "People"),
        new("Merchant", "Худалдаач", "People"),
        new("Guard", "Хамгаалагч", "People"),
        new("Soldier", "Цэрэг", "People"),
        new("Captain", "Ахмад", "People"),
        new("Chief", "Ахлагч", "People"),
        new("Elder", "Ахмад", "People"),
        new("Child", "Хүүхэд", "People"),
        new("Man", "Эр хүн", "People"),
        new("Woman", "Эмэгтэй", "People"),
        new("Boy", "Хөвгүүн", "People"),
        new("Girl", "Охин", "People"),
        new("Father", "Аав", "People"),
        new("Mother", "Ээж", "People"),
        new("Brother", "Ах", "People"),
        new("Sister", "Эгч", "People"),
        new("Son", "Хүү", "People"),
        new("Daughter", "Охин", "People"),
        new("Family", "Гэр бүл", "People"),
        new("Dog", "Нохой", "Animals"),
        new("Cat", "Муур", "Animals"),
        new("Wolf", "Чоно", "Animals"),
        new("Bear", "Баавгай", "Animals"),
        new("Dragon", "Луу", "Animals"),
        new("Bird", "Шувуу", "Animals"),
        new("Snake", "Могой", "Animals"),
        new("Spider", "Аалз", "Animals"),
        new("Deer", "Буга", "Animals"),
        new("Sheep", "Хонь", "Animals"),
        new("Goat", "Ямаа", "Animals"),
        new("Cow", "Үхэр", "Animals"),
        new("Camel", "Тэмээ", "Animals"),
        new("Eagle", "Бүргэд", "Animals"),
        new("Fox", "Үнэг", "Animals"),
        new("Rabbit", "Туулай", "Animals"),
        new("Chicken", "Тахиа", "Animals"),
        new("Pig", "Гахай", "Animals"),
        new("Search", "Хайх", "UI"),
        new("Filter", "Шүүлтүүр", "UI"),
        new("Sort", "Эрэмбэлэх", "UI"),
        new("Sort By", "Эрэмбэлэх", "UI"),
        new("Name (A-Z)", "Нэр (А-Я)", "UI"),
        new("Date", "Огноо", "UI"),
        new("Newest", "Хамгийн шинэ", "UI"),
        new("Oldest", "Хамгийн хуучин", "UI"),
        new("All", "Бүгд", "UI"),
        new("None", "Байхгүй", "UI"),
        new("Other", "Бусад", "UI"),
        new("More", "Илүү", "UI"),
        new("Less", "Бага", "UI"),
        new("Details", "Дэлгэрэнгүй", "UI"),
        new("Description", "Тайлбар", "UI"),
        new("Information", "Мэдээлэл", "UI"),
        new("Info", "Мэдээлэл", "UI"),
        new("About", "Тухай", "UI"),
        new("News", "Мэдээ", "UI"),
        new("Events", "Үйл явдлууд", "UI"),
        new("Event", "Үйл явдал", "UI"),
        new("Special Event", "Тусгай үйл явдал", "UI"),
        new("Limited Time", "Хязгаарлагдмал хугацаа", "UI"),
        new("Ends In", "Дуусахад", "UI"),
        new("Starts In", "Эхлэхэд", "UI"),
        new("Coming Soon", "Удахгүй ирнэ", "UI"),
        new("Available", "Боломжтой", "UI"),
        new("Unavailable", "Боломжгүй", "UI"),
        new("In Stock", "Нөөцтэй", "UI"),
        new("Out of Stock", "Нөөц дууссан", "UI"),
        new("Owned", "Эзэмшсэн", "UI"),
        new("Not Owned", "Эзэмшээгүй", "UI"),
        new("Favorite", "Дуртай", "UI"),
        new("Favorites", "Дуртай зүйлс", "UI"),
        new("Recent", "Сүүлийн", "UI"),
        new("History", "Түүх", "UI"),
        new("Clear", "Цэвэрлэх", "UI"),
        new("Clear All", "Бүгдийг цэвэрлэх", "UI"),
        new("Remove", "Хасах", "UI"),
        new("Add", "Нэмэх", "UI"),
        new("Edit", "Засварлах", "UI"),
        new("Rename", "Нэр солих", "UI"),
        new("Copy", "Хуулах", "UI"),
        new("Paste", "Буулгах", "UI"),
        new("Share", "Хуваалцах", "UI"),
        new("Import", "Импортлох", "UI"),
        new("Export", "Экспортлох", "UI"),
        new("Backup", "Нөөцлөх", "UI"),
        new("Restore", "Сэргээх", "UI"),
        new("Account", "Бүртгэл", "UI"),
        new("Sign In", "Нэвтрэх", "UI"),
        new("Sign Up", "Бүртгүүлэх", "UI"),
        new("Register", "Бүртгүүлэх", "UI"),
        new("Guest", "Зочин", "UI"),
        new("Play as Guest", "Зочоор тоглох", "UI"),
        new("Email", "И-мэйл", "UI"),
        new("Phone", "Утас", "UI"),
        new("Address", "Хаяг", "UI"),
        new("Birthday", "Төрсөн өдөр", "UI"),
        new("Country", "Улс", "UI"),
        new("Region", "Бүс нутаг", "UI"),
        new("Privacy Policy", "Нууцлалын бодлого", "UI"),
        new("Terms of Service", "Үйлчилгээний нөхцөл", "UI"),
        new("Accept", "Зөвшөөрөх", "UI"),
        new("Decline", "Татгалзах", "UI"),
        new("Agree", "Зөвшөөрөх", "UI"),
        new("I Agree", "Би зөвшөөрч байна", "UI"),
        new("Disagree", "Зөвшөөрөхгүй", "UI"),
    ];
}
