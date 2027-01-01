namespace AnyFontUnity.Core.Translation;

/// <summary>
/// English name -> Mongolian Cyrillic transliteration for dialogue and
/// nameplates (John -> Жон, Sarah -> Сара, Michael -> Майкл).
///
/// Rule-based phonetic mapping with a small exception table for very
/// common names whose established Mongolian spelling differs from the
/// rules. It is an aid for fan translators, not a guarantee: review
/// names that matter to the story.
/// </summary>
public static class MongolianTransliterator
{
    private static readonly Dictionary<string, string> Exceptions =
        new(StringComparer.OrdinalIgnoreCase)
    {
        ["John"] = "Жон", ["James"] = "Жеймс", ["Michael"] = "Майкл",
        ["Sarah"] = "Сара", ["Sara"] = "Сара", ["Mary"] = "Мэри",
        ["David"] = "Дэвид", ["Peter"] = "Петер", ["Paul"] = "Пол",
        ["George"] = "Жорж", ["Charles"] = "Чарльз", ["William"] = "Уильям",
        ["Robert"] = "Роберт", ["Richard"] = "Ричард", ["Thomas"] = "Томас",
        ["Elizabeth"] = "Элизабет", ["Katherine"] = "Кэтрин", ["Catherine"] = "Кэтрин",
        ["Alexander"] = "Александр", ["Nicholas"] = "Николас", ["Christopher"] = "Кристофер",
        ["Matthew"] = "Мэттью", ["Andrew"] = "Эндрю", ["Joseph"] = "Жозеф",
        ["Daniel"] = "Даниел", ["Samuel"] = "Самуэл", ["Benjamin"] = "Бенжамин",
        ["Henry"] = "Хенри", ["Edward"] = "Эдвард", ["Arthur"] = "Артур",
        ["Jack"] = "Жак", ["Tom"] = "Том", ["Bob"] = "Боб", ["Alice"] = "Алис",
        ["Anna"] = "Анна", ["Emma"] = "Эмма", ["Olivia"] = "Оливиа",
        ["Sophia"] = "Софиа", ["Lucas"] = "Лукас", ["Liam"] = "Лиам",
        ["Noah"] = "Ноа", ["Ethan"] = "Итан", ["Mia"] = "Миа",
        ["Ava"] = "Ава", ["Ella"] = "Элла", ["Grace"] = "Грэйс",
        ["Lily"] = "Лили", ["Scarlet"] = "Скарлет", ["Rose"] = "Рөүз",
        ["King"] = "Кинг", ["Queen"] = "Куин", ["Prince"] = "Принс",
        ["London"] = "Лондон", ["Paris"] = "Парис", ["Berlin"] = "Берлин",
        ["Prague"] = "Праг", ["Tokyo"] = "Токио", ["Beijing"] = "Бээжин",
        ["Moscow"] = "Москва", ["America"] = "Америк", ["England"] = "Англи",
        ["Germany"] = "Герман", ["France"] = "Франц", ["Russia"] = "Орос",
        ["China"] = "Хятад", ["Japan"] = "Япон", ["Korea"] = "Солонгос",
    };

    // Longest-first digraph rules (lowercase input).
    private static readonly (string From, string To)[] Digraphs =
    [
        ("sch", "ш"), ("tch", "ч"), ("dge", "ж"),
        ("sh", "ш"), ("ch", "ч"), ("th", "т"), ("ph", "ф"),
        ("ck", "к"), ("qu", "ку"), ("wh", "у"), ("wr", "р"),
        ("kn", "н"), ("gn", "н"), ("gh", "г"),
        ("ee", "и"), ("ea", "и"), ("oo", "у"), ("ou", "ау"),
        ("ow", "оу"), ("ai", "эй"), ("ay", "эй"), ("ei", "эй"),
        ("ey", "эй"), ("oa", "оу"), ("au", "о"), ("aw", "о"),
        ("ie", "и"), ("ue", "у"), ("ui", "уй"), ("ia", "иа"),
        ("io", "ио"), ("iu", "иу"), ("ya", "я"), ("yo", "ё"),
        ("yu", "ю"), ("ye", "е"), ("ja", "жа"), ("jo", "жо"),
        ("ju", "жу"), ("je", "же"), ("ji", "жи"),
    ];

    public static string Transliterate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return name ?? string.Empty;
        }
        return string.Join(" ", name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(TransliterateWord));
    }

    private static string TransliterateWord(string word)
    {
        if (Exceptions.TryGetValue(word, out string? known))
        {
            return known;
        }
        bool capitalised = char.IsUpper(word[0]);
        string w = word.ToLowerInvariant();
        var result = new System.Text.StringBuilder();
        int i = 0;
        while (i < w.Length)
        {
            bool matched = false;
            foreach ((string from, string to) in Digraphs)
            {
                if (w.AsSpan(i).StartsWith(from, StringComparison.Ordinal))
                {
                    result.Append(to);
                    i += from.Length;
                    matched = true;
                    break;
                }
            }
            if (matched) continue;

            char c = w[i];
            // Silent final e after a consonant (Jane -> Жэйн handled by digraphs/exceptions).
            if (c == 'e' && i == w.Length - 1 && w.Length > 2)
            {
                i++;
                continue;
            }
            result.Append(c switch
            {
                'a' => "а", 'b' => "б", 'c' => NextIs(w, i, "ei y") ? "с" : "к",
                'd' => "д", 'e' => "э", 'f' => "ф", 'g' => NextIs(w, i, "ei y") ? "ж" : "г",
                'h' => "х", 'i' => "и", 'j' => "ж", 'k' => "к", 'l' => "л",
                'm' => "м", 'n' => "н", 'o' => "о", 'p' => "п", 'q' => "к",
                'r' => "р", 's' => "с", 't' => "т", 'u' => "у", 'v' => "в",
                'w' => "у", 'x' => "кс", 'y' => i == w.Length - 1 ? "и" : "й",
                'z' => "з",
                _ => c.ToString(),
            });
            i++;
        }
        string text = result.ToString();
        if (capitalised && text.Length > 0)
        {
            text = char.ToUpperInvariant(text[0]) + text[1..];
        }
        return text;
    }

    private static bool NextIs(string w, int i, string chars) =>
        i + 1 < w.Length && chars.Contains(w[i + 1]);
}
