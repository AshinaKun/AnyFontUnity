using System.Text.RegularExpressions;

namespace AnyFontUnity.Core.Translation;

/// <summary>
/// Pattern translation for dynamic game strings.
///
/// Exact-match dictionaries cannot cover strings games generate at
/// runtime ("Level 5", "You have 128 coins", "HP: 45/100"). A pattern
/// entry uses placeholders in the source:
///   {n} / {m}  a number (integer, decimal, thousands separators)
///   {s}        any text (a name, item, quest title…)
///   {0} {1}    same, numbered
/// and reuses them in the Mongolian target, in any order:
///   "Level {n}"        -> "{n}-р түвшин"
///   "{n} of {m}"       -> "{m}-аас {n}"
///   "{s} joined"       -> "{s} нэгдлээ"
/// User dictionary rows containing {n}/{m}/{s} are treated as patterns
/// automatically, in both the CLI and the native runtime.
/// </summary>
public static class MongolianPatternTranslator
{
    private static readonly Regex PlaceholderRegex = new(
        @"\{([nms]|\d+)\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static bool IsPattern(string? source) =>
        !string.IsNullOrEmpty(source) && PlaceholderRegex.IsMatch(source);

    /// <summary>Tries each pattern entry; returns the translated string or null.</summary>
    public static string? TryTranslate(string text, IEnumerable<TranslationEntry> patterns)
    {
        foreach (TranslationEntry pattern in patterns)
        {
            string? result = TryApply(text, pattern);
            if (result is not null)
            {
                return result;
            }
        }
        return null;
    }

    public static string? TryApply(string text, TranslationEntry pattern)
    {
        var names = new List<string>();
        string source = pattern.Source.Trim();
        var regexBuilder = new System.Text.StringBuilder("^");
        int pos = 0;
        foreach (Match ph in PlaceholderRegex.Matches(source))
        {
            regexBuilder.Append(Regex.Escape(source[pos..ph.Index]));
            string name = ph.Groups[1].Value.ToLowerInvariant();
            names.Add(name);
            regexBuilder.Append(name is "n" or "m" ? @"(-?\d[\d.,]*)" : @"(.+?)");
            pos = ph.Index + ph.Length;
        }
        regexBuilder.Append(Regex.Escape(source[pos..]));
        regexBuilder.Append('$');
        string regex = regexBuilder.ToString();
        Match m = Regex.Match(text.Trim(), regex,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!m.Success)
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < names.Count; i++)
        {
            values[names[i]] = m.Groups[i + 1].Value;
            values[i.ToString()] = m.Groups[i + 1].Value;
        }

        return PlaceholderRegex.Replace(pattern.Mongolian, match =>
        {
            string name = match.Groups[1].Value.ToLowerInvariant();
            return values.TryGetValue(name, out string? value) ? value : match.Value;
        });
    }

    /// <summary>Built-in dynamic-string patterns (112).</summary>
    public static IReadOnlyList<TranslationEntry> BuiltInPatterns { get; } =
    [
        new("Level {n}", "{n}-р түвшин", "pattern"),
        new("Level {n} complete", "{n}-р түвшин дууслаа", "pattern"),
        new("Level {n} completed", "{n}-р түвшин дууслаа", "pattern"),
        new("Stage {n}", "{n}-р шат", "pattern"),
        new("Chapter {n}", "{n}-р бүлэг", "pattern"),
        new("Round {n}", "{n}-р үе", "pattern"),
        new("Wave {n}", "{n}-р давалгаа", "pattern"),
        new("Day {n}", "{n}-р өдөр", "pattern"),
        new("HP: {n}/{m}", "Эрүүл мэнд: {n}/{m}", "pattern"),
        new("HP {n}/{m}", "Эрүүл мэнд {n}/{m}", "pattern"),
        new("Health: {n}/{m}", "Эрүүл мэнд: {n}/{m}", "pattern"),
        new("MP: {n}/{m}", "Ид шид: {n}/{m}", "pattern"),
        new("XP: {n}/{m}", "Туршлага: {n}/{m}", "pattern"),
        new("EXP: {n}/{m}", "Туршлага: {n}/{m}", "pattern"),
        new("Score: {n}", "Оноо: {n}", "pattern"),
        new("Score {n}", "Оноо {n}", "pattern"),
        new("Coins: {n}", "Зоос: {n}", "pattern"),
        new("Gold: {n}", "Алт: {n}", "pattern"),
        new("Gems: {n}", "Эрдэнэ: {n}", "pattern"),
        new("You have {n} coins", "Танд {n} зоос байна", "pattern"),
        new("You have {n} gold", "Танд {n} алт байна", "pattern"),
        new("You got {n} coins", "Та {n} зоос авлаа", "pattern"),
        new("You received {n} gold", "Та {n} алт авлаа", "pattern"),
        new("+{n} XP", "+{n} туршлага", "pattern"),
        new("+{n} EXP", "+{n} туршлага", "pattern"),
        new("+{n} coins", "+{n} зоос", "pattern"),
        new("+{n} gold", "+{n} алт", "pattern"),
        new("{n} coins", "{n} зоос", "pattern"),
        new("{n} gold", "{n} алт", "pattern"),
        new("{n} gems", "{n} эрдэнэ", "pattern"),
        new("{n} points", "{n} оноо", "pattern"),
        new("{n} XP", "{n} туршлага", "pattern"),
        new("{n} damage", "{n} хохирол", "pattern"),
        new("Damage: {n}", "Хохирол: {n}", "pattern"),
        new("Attack: {n}", "Довтолгоо: {n}", "pattern"),
        new("Defense: {n}", "Хамгаалалт: {n}", "pattern"),
        new("Speed: {n}", "Хурд: {n}", "pattern"),
        new("Time: {n}", "Хугацаа: {n}", "pattern"),
        new("Time left: {n}", "Үлдсэн хугацаа: {n}", "pattern"),
        new("{n} seconds", "{n} секунд", "pattern"),
        new("{n} minutes", "{n} минут", "pattern"),
        new("{n} hours", "{n} цаг", "pattern"),
        new("{n} days", "{n} өдөр", "pattern"),
        new("{n} players", "{n} тоглогч", "pattern"),
        new("{n} enemies", "{n} дайсан", "pattern"),
        new("{n} items", "{n} зүйл", "pattern"),
        new("{n} left", "{n} үлдлээ", "pattern"),
        new("{n} remaining", "{n} үлдлээ", "pattern"),
        new("{n}/{m}", "{n}/{m}", "pattern"),
        new("{n}%", "{n}%", "pattern"),
        new("Loading {n}%", "Ачаалж байна {n}%", "pattern"),
        new("Progress: {n}%", "Явц: {n}%", "pattern"),
        new("Player {n}", "{n}-р тоглогч", "pattern"),
        new("{s} joined", "{s} нэгдлээ", "pattern"),
        new("{s} joined the game", "{s} тоглоомд нэгдлээ", "pattern"),
        new("{s} left the game", "{s} тоглоомоос гарлаа", "pattern"),
        new("{s} died", "{s} үхлээ", "pattern"),
        new("{s} wins", "{s} яллаа", "pattern"),
        new("{s} wins!", "{s} яллаа!", "pattern"),
        new("Winner: {s}", "Ялагч: {s}", "pattern"),
        new("Quest: {s}", "Даалгавар: {s}", "pattern"),
        new("New quest: {s}", "Шинэ даалгавар: {s}", "pattern"),
        new("Quest complete: {s}", "Даалгавар дууслаа: {s}", "pattern"),
        new("You found {s}", "Та {s} оллоо", "pattern"),
        new("You received {s}", "Та {s} авлаа", "pattern"),
        new("Unlocked: {s}", "Нээгдлээ: {s}", "pattern"),
        new("Achievement unlocked: {s}", "Амжилт нээгдлээ: {s}", "pattern"),
        new("Are you sure you want to delete {s}?", "{s}-г устгахдаа итгэлтэй байна уу?", "pattern"),
        new("Delete {s}?", "{s}-г устгах уу?", "pattern"),
        new("Save slot {n}", "{n}-р хадгалалт", "pattern"),
        new("Slot {n}", "{n}-р үүр", "pattern"),
        new("Version {s}", "Хувилбар {s}", "pattern"),
        new("v{s}", "v{s}", "pattern"),
        new("{n} x {s}", "{n} x {s}", "pattern"),
        new("x{n}", "x{n}", "pattern"),
        new("{s} x{n}", "{s} x{n}", "pattern"),
        new("Floor {n}", "{n}-р давхар", "pattern"),
        new("Room {n}", "{n}-р өрөө", "pattern"),
        new("World {n}", "{n}-р ертөнц", "pattern"),
        new("Mission {n}", "{n}-р даалгавар", "pattern"),
        new("Quest {n}", "{n}-р даалгавар", "pattern"),
        new("Part {n}", "{n}-р хэсэг", "pattern"),
        new("Episode {n}", "{n}-р анги", "pattern"),
        new("Season {n}", "{n}-р улирал", "pattern"),
        new("Rank {n}", "{n}-р байр", "pattern"),
        new("#{n}", "#{n}", "pattern"),
        new("Top {n}", "Шилдэг {n}", "pattern"),
        new("{n} kills", "{n} алалт", "pattern"),
        new("Kills: {n}", "Алалт: {n}", "pattern"),
        new("Deaths: {n}", "Үхэл: {n}", "pattern"),
        new("Wins: {n}", "Ялалт: {n}", "pattern"),
        new("Losses: {n}", "Ялагдал: {n}", "pattern"),
        new("Combo x{n}", "Хослол x{n}", "pattern"),
        new("{n} combo", "{n} хослол", "pattern"),
        new("Critical hit! {n}", "Хүчтэй цохилт! {n}", "pattern"),
        new("-{n} HP", "-{n} эрүүл мэнд", "pattern"),
        new("+{n} HP", "+{n} эрүүл мэнд", "pattern"),
        new("Heal {n}", "{n} эдгээх", "pattern"),
        new("Cost: {n}", "Үнэ: {n}", "pattern"),
        new("Price: {n}", "Үнэ: {n}", "pattern"),
        new("Buy for {n}?", "{n}-ээр авах уу?", "pattern"),
        new("Sell for {n}?", "{n}-ээр зарах уу?", "pattern"),
        new("Not enough {s}", "{s} хүрэлцэхгүй байна", "pattern"),
        new("{s} is locked", "{s} түгжигдсэн байна", "pattern"),
        new("{s} is required", "{s} шаардлагатай", "pattern"),
        new("Requires level {n}", "{n}-р түвшин шаардлагатай", "pattern"),
        new("Unlock at level {n}", "{n}-р түвшинд нээгдэнэ", "pattern"),
        new("Press {s}", "{s} дарна уу", "pattern"),
        new("Press {s} to continue", "Үргэлжлүүлэхийн тулд {s} дарна уу", "pattern"),
        new("{n} of {m}", "{m}-аас {n}", "pattern"),
        new("Page {n} of {m}", "{m} хуудасны {n}-р нь", "pattern"),
        new("{n} / {m}", "{n} / {m}", "pattern"),
    ];
}
