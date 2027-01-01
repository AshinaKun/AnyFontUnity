using System.Text.RegularExpressions;

namespace AnyFontUnity.Core.Translation;

/// <summary>One grammar issue found in Mongolian text, with a suggested fix.</summary>
public sealed record GrammarIssue(
    int Start,
    int Length,
    string Text,
    string Suggestion,
    string Message,
    string Kind);

/// <summary>
/// Mongolian grammar validator for fan-translation strings.
///
/// Ported from Tsogt's "Монгол зөв бичих" (Mongolian Spell &amp; Grammar
/// Checker) Chrome extension v62, with the author's permission:
/// curated common-error corrections, phrase/collocation rules
/// (§44/§50 particles), vowel-harmony suffix correction, curated
/// orthography fixes (§19/§25/§27/§34/§40/§44/§49), plus spacing,
/// punctuation and repeated-word checks.
///
/// Deliberately conservative: only unambiguous errors are flagged, so
/// correct Mongolian UI strings pass untouched. This is rule-based
/// orthography checking, not full syntactic parsing.
/// </summary>
public static class MongolianGrammarValidator
{
    private const string Letters = "А-Яа-яӨөҮүЁё";

    private static readonly Regex WordRegex = new(
        $@"[{Letters}]+(?:-[{Letters}]+)*",
        RegexOptions.Compiled);

    // Phrase rules ported from grammar.js PHRASE_RULES. Group 1 is the
    // leading boundary, preserved as-is; the replacement template refers
    // to the remaining groups.
    private static readonly (Regex Pattern, string Replacement, string Message)[] PhraseRules =
    [
        (new($@"(^|[^{Letters}])(аж ахуй) (нэгж[а-яөүё]*)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1аж ахуйн $3", "«аж ахуйн нэгж» гэж «-н»-тэй бичнэ / fixed phrase with genitive -н"),
        (new($@"(^|[^{Letters}])(нийгэм) (даатгал[а-яөүё]*|хамгаалал[а-яөүё]*)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1нийгмийн $3", "«нийгмийн даатгал/хамгаалал» гэж харьяалахын тийн ялгалаар бичнэ"),
        (new($@"(^|[^{Letters}])(байна|болно|юм|явна|сайн) үү(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1$2 уу", "Асуултын сул үг: ар эгшигтэй үгийн дараа «уу» бичнэ / back-vowel words take «уу»"),
        (new($@"(^|[^{Letters}])(ирэх|мэдэх|тийм|хэрэгтэй|өгөх|үзэх) уу(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1$2 үү", "Асуултын сул үг: урд эгшигтэй үгийн дараа «үү» бичнэ / front-vowel words take «үү»"),
        (new($@"(^|[^{Letters}])(үгүй|хэрэгтэй|боломжтой) уу(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1$2 юу", "Эгшигээр төгссөн үгийн дараа «юу» бичнэ / vowel-final words take «юу»"),
        (new($@"(^|[^{Letters}])(эрүүл) (мэндын|мэндыйн)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1эрүүл мэндийн", "«эрүүл мэндийн» гэж бичнэ"),
        (new($@"(^|[^{Letters}])([{Letters}]*[аэоөуү][бвгджзклмнпрстфхцчш]ы) (нь|минь|чинь)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1$2г $3", "§44 «ахыг нь, гарыг минь» гэж г-г гээхгүй бичнэ"),
        (new($@"(^|[^{Letters}])(хэд|хэн|юм|сум) вэ(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1$2 бэ", "§50 В, м, н-ээр төгссөн үгийн дараа «бэ» бичнэ: хэд бэ, хэн бэ"),
        (new($@"(^|[^{Letters}])(газар|гол|хонь|хэлэх|яах) бэ(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1$2 вэ", "§50 Бусад үгийн дараа «вэ» бичнэ: ямар газар вэ"),
        (new($@"(^|[^{Letters}])(уул|гэр|гол|өрөө) (руу|лүү)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1$2 уруу", "§50 «уруу» гэж бүтнээр нь бичнэ, «руу/лүү» гэж бичихгүй: гэр уруу"),
        (new($@"(^|[^{Letters}])(яахав)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1яах вэ", "§50 «яах вэ» гэж салгаж бичнэ"),
        (new($@"(^|[^{Letters}])(явч) (байна|байгаа|байсан)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1явж $3", "«явж байна» гэж ж-тэй бичнэ"),
        (new($@"(^|[^{Letters}])(ирч) (байна|байгаа|байсан)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1ирж $3", "«ирж байна» гэж ж-тэй бичнэ"),
        (new($@"(^|[^{Letters}])(гарж) (байна|байгаа|байсан)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1гарч $3", "«гарч байна» гэж ч-тэй бичнэ"),
        (new($@"(^|[^{Letters}])(хүрж) (байна|байгаа|байсан)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1хүрч $3", "«хүрч байна» гэж ч-тэй бичнэ"),
        (new($@"(^|[^{Letters}])(ширээ) (дээр|доор|дэргэд)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1ширээний $3", "Байр заасан үг харьяалах шаардана: ширээний дээр"),
        (new($@"(^|[^{Letters}])(сургаая)(?![{Letters}])", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            "$1сургая", "«сургая» (бусдыг сургах) эсвэл «суръя» (өөрсдөө сурах); «сургаая» гэж бичихгүй"),
    ];

    // Vowel-harmony suffix families from grammar.js HARMONY_SUFFIXES:
    // ending alternatives + correct ending per harmony series (а/о/э/ө).
    private static readonly (string[] Endings, Dictionary<char, string> BySeries, bool KeepFirstLetter)[] HarmonySuffixes =
    [
        (["тай", "той", "тэй", "төй"], new() { ['а'] = "тай", ['о'] = "той", ['э'] = "тэй", ['ө'] = "тэй" }, false),
        (["даа", "дээ", "доо", "дөө", "таа", "тээ", "тоо", "төө"], new() { ['а'] = "даа", ['о'] = "доо", ['э'] = "дээ", ['ө'] = "дөө" }, true),
        (["аас", "ээс", "оос", "өөс"], new() { ['а'] = "аас", ['о'] = "оос", ['э'] = "ээс", ['ө'] = "өөс" }, false),
        (["аар", "ээр", "оор", "өөр"], new() { ['а'] = "аар", ['о'] = "оор", ['э'] = "ээр", ['ө'] = "өөр" }, false),
        (["даг", "дэг", "дог", "дөг", "таг", "тэг", "тог", "төг"], new() { ['а'] = "даг", ['о'] = "дог", ['э'] = "дэг", ['ө'] = "дөг" }, true),
        (["сан", "сэн", "сон", "сөн"], new() { ['а'] = "сан", ['о'] = "сон", ['э'] = "сэн", ['ө'] = "сөн" }, false),
        (["лаа", "лээ", "лоо", "лөө"], new() { ['а'] = "лаа", ['о'] = "лоо", ['э'] = "лээ", ['ө'] = "лөө" }, false),
    ];

    private static readonly HashSet<string> HarmonyExempt = new(StringComparer.OrdinalIgnoreCase)
    {
        "кресл", "кристалл", "хлорофилл", "берилл", "хувийн", "хувийг",
    };

    /// <summary>Checks Mongolian text and returns issues with suggested fixes.</summary>
    public static IReadOnlyList<GrammarIssue> Check(string? text, bool checkSentenceCapitalization = false)
    {
        var issues = new List<GrammarIssue>();
        if (string.IsNullOrEmpty(text))
        {
            return issues;
        }

        // Phrase rules first (they span two words).
        foreach ((Regex pattern, string replacement, string message) in PhraseRules)
        {
            foreach (Match m in pattern.Matches(text))
            {
                int boundary = m.Groups[1].Length;
                string span = m.Value[boundary..];
                string fix = pattern.Replace(m.Value, replacement)[boundary..];
                fix = PreserveCapital(span, fix);
                if (!string.Equals(span, fix, StringComparison.Ordinal))
                {
                    issues.Add(new GrammarIssue(m.Index + boundary, span.Length, span, fix, message, "phrase"));
                }
            }
        }

        // Word-level: common errors, curated orthography, harmony.
        foreach (Match m in WordRegex.Matches(text))
        {
            string word = m.Value;
            string lower = word.ToLowerInvariant();
            if (CommonErrors.TryGetValue(lower, out (string Correct, string Explanation) common))
            {
                issues.Add(new GrammarIssue(m.Index, word.Length, word,
                    PreserveCapital(word, common.Correct), common.Explanation, "common-error"));
            }
            else if (OrthoCurated.TryGetValue(lower, out (string Correct, string Section) ortho))
            {
                issues.Add(new GrammarIssue(m.Index, word.Length, word,
                    PreserveCapital(word, ortho.Correct),
                    $"Зөв бичих дүрэм §{ortho.Section[1..]} / orthography §{ortho.Section[1..]}", "orthography"));
            }
            else if (!HarmonyExempt.Contains(lower) && HarmonyFix(lower) is string harmony)
            {
                issues.Add(new GrammarIssue(m.Index, word.Length, word,
                    PreserveCapital(word, harmony),
                    "Эгшиг зохицох дүрэм: дагаврын эгшиг үндэстэй зохицно / vowel-harmony suffix", "harmony"));
            }
        }

        // Spacing / punctuation.
        foreach (Match m in Regex.Matches(text, @"[ \t]{2,}"))
        {
            issues.Add(new GrammarIssue(m.Index, m.Length, m.Value, " ",
                "Илүүдэл зай / extra spaces", "spacing"));
        }
        foreach (Match m in Regex.Matches(text, @"[ \t]+(?=[,.!?;:])"))
        {
            issues.Add(new GrammarIssue(m.Index, m.Length, m.Value, "",
                "Цэг тэмдгийн өмнө зай тавихгүй / no space before punctuation", "punctuation"));
        }
        foreach (Match m in Regex.Matches(text, $@"\b([{Letters}]+)[ \t]+\1\b", RegexOptions.IgnoreCase))
        {
            issues.Add(new GrammarIssue(m.Index, m.Length, m.Value, m.Groups[1].Value,
                "Үг давтагдсан / repeated word", "repeated-word"));
        }

        if (checkSentenceCapitalization)
        {
            foreach (Match m in Regex.Matches(text, $@"(^|[.!?]\s+)([а-яөүё])"))
            {
                string letter = m.Groups[2].Value;
                issues.Add(new GrammarIssue(m.Groups[2].Index, 1, letter,
                    letter.ToUpperInvariant(),
                    "Өгүүлбэрийг том үсгээр эхэлнэ / capitalise sentence start", "capitalization"));
            }
        }

        // De-overlap: keep the earliest/longest issue in any span.
        issues.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.Length.CompareTo(a.Length));
        var result = new List<GrammarIssue>();
        int coveredUntil = -1;
        foreach (GrammarIssue issue in issues)
        {
            if (issue.Start < coveredUntil)
            {
                continue;
            }
            result.Add(issue);
            coveredUntil = issue.Start + issue.Length;
        }
        return result;
    }

    /// <summary>Applies all suggested fixes and returns corrected text.</summary>
    public static string Fix(string? text, bool checkSentenceCapitalization = false)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }
        IReadOnlyList<GrammarIssue> issues = Check(text, checkSentenceCapitalization);
        string result = text;
        foreach (GrammarIssue issue in issues.OrderByDescending(i => i.Start))
        {
            result = result[..issue.Start] + issue.Suggestion + result[(issue.Start + issue.Length)..];
        }
        return result;
    }

    private static string PreserveCapital(string original, string fix)
    {
        if (original.Length > 0 && fix.Length > 0 && char.IsUpper(original[0]) && char.IsLower(fix[0]))
        {
            return char.ToUpperInvariant(fix[0]) + fix[1..];
        }
        return fix;
    }

    private static char? HarmonySeries(string stem)
    {
        bool back = stem.Any(c => "аоуяю".Contains(c));
        bool front = stem.Any(c => "эөүе".Contains(c));
        if (back && front)
        {
            return null; // mixed loanword stem: never flag
        }
        for (int i = stem.Length - 1; i >= 0; i--)
        {
            char v = stem[i];
            if (v is 'а' or 'я' or 'у' or 'ю') return 'а';
            if (v is 'о' or 'ё') return 'о';
            if (v is 'э' or 'е' or 'ү') return 'э';
            if (v is 'ө') return 'ө';
        }
        return null;
    }

    private static string? HarmonyFix(string lower)
    {
        if (lower.Length < 5 || lower.Contains('-'))
        {
            return null;
        }
        foreach ((string[] endings, Dictionary<char, string> bySeries, bool keepFirst) in HarmonySuffixes)
        {
            string? ending = endings.FirstOrDefault(e => lower.EndsWith(e, StringComparison.Ordinal));
            if (ending is null)
            {
                continue;
            }
            string stem = lower[..^ending.Length];
            if (stem.Length < 3)
            {
                return null;
            }
            char? series = HarmonySeries(stem);
            if (series is null)
            {
                return null;
            }
            string right = bySeries[series.Value];
            if (keepFirst)
            {
                right = ending[0] + right[1..];
            }
            return right == ending ? null : stem + right;
        }
        return null;
    }

    // Curated common errors from grammar.js COMMON_ERRORS (212 entries):
    // wrong (lowercase) -> (correct, explanation MN / EN).
    private static readonly Dictionary<string, (string Correct, string Explanation)> CommonErrors =
        new(StringComparer.OrdinalIgnoreCase)
    {
        ["автобусс"] = ("автобус", "Давхар гийгүүлэгч / doubled consonant"),
        ["ажилдээ"] = ("ажилдаа", "Эгшиг зохицол: «ажилдаа» гэж бичнэ / vowel harmony"),
        ["альч"] = ("аль ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["амьдардг"] = ("амьдардаг", "Эгшиг орхигдсон / missing vowel"),
        ["асулт"] = ("асуулт", "Эгшиг сунгах «уу»-г орхижээ / missing long vowel"),
        ["ахынхаан"] = ("ахынхан", "«-хан» богино бичнэ: ахынхан / short vowel"),
        ["ахых"] = ("ахынх", "«ахынх» гэж Н-тэй бичнэ / keep the н"),
        ["байгааа"] = ("байгаа", "Давхар эгшиг / extra vowel"),
        ["байгаамуу"] = ("байгаа юм уу", "«байгаа юм уу» гэж салгаж бичнэ / write separately"),
        ["байгаан"] = ("байгаа нь", "«байгаа нь» гэж салгаж бичнэ / write separately"),
        ["байнаа"] = ("байна аа", "«байна аа» гэж салгаж бичнэ / write separately"),
        ["байнадаа"] = ("байна даа", "«байна даа» гэж салгаж бичнэ / write separately"),
        ["байнуу"] = ("байна уу", "«байна уу» гэж салгаж бичнэ / write separately"),
        ["байсанн"] = ("байсан нь", "«нь» сул үгийг салгаж бичнэ / write separately"),
        ["баярлала"] = ("баярлалаа", "Эгшиг сунгах «аа»-г орхижээ / missing long vowel"),
        ["баярллаа"] = ("баярлалаа", "«баярлалаа» гэж бичнэ / correct spelling"),
        ["бгаа"] = ("байгаа", "Чатны хураангуй; «байгаа» гэж бүтнээр бичнэ / chat contraction"),
        ["бидч"] = ("бид ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["биздээ"] = ("биз дээ", "«биз дээ» гэж салгаж бичнэ / write separately"),
        ["бичэх"] = ("бичих", "«бичих» гэж и-тэй бичнэ / correct spelling"),
        ["бна"] = ("байна", "Чатны хураангуй; «байна» гэж бүтнээр бичнэ / chat contraction"),
        ["бнаа"] = ("байна аа", "«байна аа» гэж салгаж бичнэ / write separately"),
        ["бнадаа"] = ("байна даа", "«байна даа» гэж салгаж бичнэ / write separately"),
        ["бнашд"] = ("байна шүү дээ", "«байна шүү дээ» гэж салгаж бичнэ / write separately"),
        ["бнашүү"] = ("байна шүү", "«байна шүү» гэж салгаж бичнэ / write separately"),
        ["бнуу"] = ("байна уу", "«байна уу» гэж салгаж бичнэ / write separately"),
        ["боличихоосой"] = ("больчихоосой", "«больчихоосой» гэж ь-тэй бичнэ / keep ь"),
        ["болнодоо"] = ("болно доо", "«болно доо» гэж салгаж бичнэ / write separately"),
        ["болноо"] = ("болно оо", "«болно оо» гэж салгаж бичнэ / write separately"),
        ["болнуу"] = ("болно уу", "«болно уу» гэж салгаж бичнэ / write separately"),
        ["боломжгү"] = ("боломжгүй", "«-гүй» гэж бүтэн бичнэ / write the full suffix -гүй"),
        ["боломжтойй"] = ("боломжтой", "Давхар үсэг / doubled letter"),
        ["болохн"] = ("болох нь", "«нь» сул үгийг салгаж бичнэ / write separately"),
        ["болохом"] = ("болох юм", "«болох юм» гэж салгаж бичнэ / write separately"),
        ["болохуу"] = ("болох уу", "«болох уу» гэж салгаж бичнэ / write separately"),
        ["болсийм"] = ("болсон юм", "«болсон юм» гэж бүтнээр бичнэ / write in full"),
        ["болчхо"] = ("болчих", "«-чих» тогтмол: болчих / invariant -чих"),
        ["больх"] = ("болих", "«болих» гэж бичнэ / correct spelling"),
        ["бсан"] = ("байсан", "Чатны хураангуй; «байсан» гэж бүтнээр бичнэ / chat contraction"),
        ["бхгүй"] = ("байхгүй", "Чатны хураангуй; «байхгүй» гэж бүтнээр бичнэ / chat contraction"),
        ["бээ"] = ("бэ ээ", "«бэ ээ» гэж салгаж бичнэ / write separately"),
        ["гавъяа"] = ("гавьяа", "Журамласан толийн §1.11: үүсмэл биш үгэнд «я», «ё» үсгийн өмнө зөөлний тэмдэг «ь» бичнэ — гавьяа, харьяа, сүрьеэ. Толгой үг нь ч «гавьяа»."),
        ["гадны"] = ("гаднын", "«гаднын» гэж Н-тэй бичнэ / keep the н"),
        ["гэнээ"] = ("гэнэ ээ", "«гэнэ ээ» гэж сул үгийг салгаж бичнэ / write the particle separately"),
        ["гэрдоо"] = ("гэртээ", "Эгшиг зохицол: «гэртээ» гэж бичнэ / vowel harmony"),
        ["гэрийнхээн"] = ("гэрийнхэн", "«-хэн» богино бичнэ: гэрийнхэн / short vowel"),
        ["гэрийх"] = ("гэрийнх", "«гэрийнх» гэж Н-тэй бичнэ / keep the н"),
        ["гэртаа"] = ("гэртээ", "Эгшиг зохицол: «гэртээ» гэж бичнэ / vowel harmony"),
        ["гэртэ"] = ("гэртээ", "Эгшиг сунгах «ээ»-г орхижээ / missing long vowel"),
        ["гэхдэ"] = ("гэхдээ", "Эгшиг сунгах «ээ»-г орхижээ / missing long vowel"),
        ["дэлгүр"] = ("дэлгүүр", "Эгшиг сунгах «үү»-г орхижээ / missing long vowel"),
        ["жилийнхээн"] = ("жилийнхэн", "«-хэн» богино бичнэ: жилийнхэн / short vowel"),
        ["журмалсан"] = ("журамласан", "«журамласан» гэж бичнэ / correct spelling"),
        ["заалгасанаараа"] = ("заалгаснаараа", "Балархай эгшиг гээгдэнэ: заалгаснаараа / vowel drop"),
        ["заасийм"] = ("заасан юм", "«заасан юм» гэж бүтнээр бичнэ / write in full"),
        ["заасиймаа"] = ("заасан юм аа", "«заасан юм аа» гэж бүтнээр бичнэ / write in full"),
        ["зараулдаг"] = ("зарцуулдаг", "«зарцуулдаг» гэж бичнэ / correct spelling"),
        ["идэдгээрээ"] = ("иддэгээрээ", "«-дэг» дотор эгшиг нэмэхгүй: иддэгээрээ"),
        ["иим"] = ("ийм", "«ийм» гэж й-тэй бичнэ / write «ийм»"),
        ["ирнэдээ"] = ("ирнэ дээ", "«ирнэ дээ» гэж салгаж бичнэ / write separately"),
        ["ирнээ"] = ("ирнэ ээ", "«ирнэ ээ» гэж салгаж бичнэ / write separately"),
        ["ирсийм"] = ("ирсэн юм", "«ирсэн юм» гэж бүтнээр бичнэ / write in full"),
        ["ирсэнн"] = ("ирсэн нь", "«нь» сул үгийг салгаж бичнэ / write separately"),
        ["ирсэнээ"] = ("ирснээ", "Балархай эгшиг гээгдэнэ: ирснээ / vowel drop"),
        ["ирсэнээрээ"] = ("ирснээрээ", "Балархай эгшиг гээгдэнэ: ирснээрээ / vowel drop"),
        ["ирхээ"] = ("ирэхээ", "«ирэхээ» гэж бүтнээр бичнэ / write in full"),
        ["ирчхэ"] = ("ирчих", "«-чих» тогтмол: ирчих / invariant -чих"),
        ["ирэхүү"] = ("ирэх үү", "«ирэх үү» гэж салгаж бичнэ / write separately"),
        ["ирээе"] = ("ирье", "«ирье» гэж бичнэ / correct spelling"),
        ["магадгү"] = ("магадгүй", "«-гүй» гэж бүтэн бичнэ / write the full suffix -гүй"),
        ["манайхаан"] = ("манайхан", "«-хан» богино бичнэ: манайхан / short vowel"),
        ["маргаш"] = ("маргааш", "Эгшиг сунгах «аа»-г орхижээ / missing long vowel"),
        ["монгл"] = ("монгол", "Эгшиг орхигдсон / missing vowel"),
        ["мэднээ"] = ("мэднэ ээ", "«мэднэ ээ» гэж салгаж бичнэ / write separately"),
        ["мэдсийм"] = ("мэдсэн юм", "«мэдсэн юм» гэж бүтнээр бичнэ / write in full"),
        ["мэдсэнээ"] = ("мэдснээ", "Балархай эгшиг гээгдэнэ: мэдснээ / vowel drop"),
        ["мэдсэнээрээ"] = ("мэдснээрээ", "Балархай эгшиг гээгдэнэ: мэдснээрээ / vowel drop"),
        ["мэдхээ"] = ("мэдэхээ", "«мэдэхээ» гэж бүтнээр бичнэ / write in full"),
        ["мэдэлэл"] = ("мэдээлэл", "Эгшиг сунгах «ээ»-г орхижээ / missing long vowel"),
        ["мэдэхгү"] = ("мэдэхгүй", "«-гүй» гэж бүтэн бичнэ / write the full suffix -гүй"),
        ["мэдэхн"] = ("мэдэх нь", "«нь» сул үгийг салгаж бичнэ / write separately"),
        ["мэдэхэм"] = ("мэдэх юм", "«мэдэх юм» гэж салгаж бичнэ / write separately"),
        ["мэдэхүү"] = ("мэдэх үү", "«мэдэх үү» гэж салгаж бичнэ / write separately"),
        ["мөнгөйг"] = ("мөнгийг", "«мөнгийг» гэж н-тэй бичнэ / keep the н"),
        ["номдээ"] = ("номдоо", "Эгшиг зохицол: «номдоо» гэж бичнэ / vowel harmony"),
        ["нохойнууд"] = ("ноход", "Нохойн олон тоо: ноход / plural of нохой"),
        ["нтр"] = ("энэ тэр", "Чатны хураангуй; «энэ тэр» гэж бүтнээр бичнэ / chat contraction"),
        ["объект"] = ("обьект", "Журамласан хэлбэр нь «обьект» гэж ь-тэй бичнэ."),
        ["ойлгохгү"] = ("ойлгохгүй", "«-гүй» гэж бүтэн бичнэ / write the full suffix -гүй"),
        ["очч"] = ("очиж", "«очиж» гэж бичнэ / correct spelling"),
        ["оччээ"] = ("очжээ", "«очжээ» гэж бичнэ / correct spelling"),
        ["редактордууд"] = ("редакторууд", "Олон тоонд илүүдэл «д»: «редакторууд» гэж бичнэ"),
        ["редактордуудад"] = ("редакторуудад", "Олон тоонд илүүдэл «д»: «редакторуудад» гэж бичнэ"),
        ["редактордуудыг"] = ("редакторуудыг", "Олон тоонд илүүдэл «д»: «редакторуудыг» гэж бичнэ"),
        ["редактордуудын"] = ("редакторуудын", "Олон тоонд илүүдэл «д»: «редакторуудын» гэж бичнэ"),
        ["сайнн"] = ("сайн", "Давхар гийгүүлэгч / doubled consonant"),
        ["сайнуу"] = ("сайн уу", "«сайн уу» гэж салгаж бичнэ / write separately"),
        ["субъект"] = ("субьект", "Журамласан хэлбэр нь «субьект» гэж ь-тэй бичнэ."),
        ["сургуулль"] = ("сургууль", "Давхар үсэг / doubled letter"),
        ["сурсанаа"] = ("сурснаа", "Балархай эгшиг гээгдэнэ: сурснаа / vowel drop"),
        ["сурсанаараа"] = ("сурснаараа", "Балархай эгшиг гээгдэнэ: сурснаараа / vowel drop"),
        ["сурсанийгаа"] = ("сурсныгаа", "Балархай эгшиг гээгдэнэ: сурсныгаа / vowel drop"),
        ["сүръеэ"] = ("сүрьеэ", "Журамласан хэлбэр нь «сүрьеэ» гэж ь-тэй бичнэ."),
        ["танайхаан"] = ("танайхан", "«-хан» богино бичнэ: танайхан / short vowel"),
        ["ташрамд"] = ("дашрамд", "«дашрамд» гэж д-гээр бичнэ / correct spelling"),
        ["тиймэ"] = ("тиймээ", "Эгшиг сунгах «ээ»-г орхижээ / missing long vowel"),
        ["тиймээ"] = ("тийм ээ", "«тийм ээ» гэж салгаж бичнэ / write separately"),
        ["тиймүү"] = ("тийм үү", "«тийм үү» гэж салгаж бичнэ / write separately"),
        ["товъёг"] = ("товьёг", "Журамласан хэлбэр нь «товьёг» гэж ь-тэй бичнэ."),
        ["тэгсийм"] = ("тэгсэн юм", "«тэгсэн юм» гэж бүтнээр бичнэ / write in full"),
        ["тэгхээ"] = ("тэгэхээ", "«тэгэхээ» гэж бүтнээр бичнэ / write in full"),
        ["тэгхээр"] = ("тэгэхээр", "«тэгэхээр» гэж бичнэ / correct spelling"),
        ["тэгэд"] = ("тэгээд", "Эгшиг сунгах «ээ»-г орхижээ / missing long vowel"),
        ["тэгэхн"] = ("тэгэх нь", "«нь» сул үгийг салгаж бичнэ / write separately"),
        ["тэгэхэм"] = ("тэгэх юм", "«тэгэх юм» гэж салгаж бичнэ / write separately"),
        ["тэдч"] = ("тэд ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["тэрч"] = ("тэр ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["түгэээрэй"] = ("түгээгээрэй", "«түгээгээрэй» гэж г-тэй бичнэ / correct spelling"),
        ["түүгээрэй"] = ("түүгээрээ", "«түүгээрээ» гэж бичнэ / correct spelling"),
        ["төгргийн"] = ("төгрөгийн", "💰 төгрөгийн ханш ✅ (ө гээгдэхгүй) / of the tugrik"),
        ["төгрүг"] = ("төгрөг", "💰 төгрөг ✅ (ᠲᠥᠭᠦᠷᠢᠭ төгүригээс) / tugrik"),
        ["төгрөгний"] = ("төгрөгийн", "💰 төгрөгийн ✅ / of the tugrik"),
        ["төгрөгын"] = ("төгрөгийн", "💰 г-ийн дараа и: төгрөгийн ✅ / of the tugrik"),
        ["төгрөгө"] = ("төгрөг", "💰 төгрөг ✅, төгрөгө ❌ / tugrik"),
        ["угаасааа"] = ("угаасаа", "Илүүдэл эгшиг / extra vowel"),
        ["угасаа"] = ("угаасаа", "Эгшиг сунгах «аа»-г орхижээ: угаасаа / missing long vowel: угаасаа"),
        ["удахгү"] = ("удахгүй", "«-гүй» гэж бүтэн бичнэ / write the full suffix -гүй"),
        ["улстөр"] = ("улс төр", "Салгаж бичнэ / write separately"),
        ["уучларай"] = ("уучлаарай", "Эгшиг сунгах «аа»-г орхижээ / missing long vowel"),
        ["учираас"] = ("учраас", "«учраас» гэж бичнэ / correct spelling"),
        ["хаанаа"] = ("хаана", "Эгшиг сунгах шаардлагагүй / no long vowel here"),
        ["хаанач"] = ("хаана ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["харъяа"] = ("харьяа", "Журамласан хэлбэр нь «харьяа» гэж ь-тэй бичнэ."),
        ["хийнээ"] = ("хийнэ ээ", "«хийнэ ээ» гэж салгаж бичнэ / write separately"),
        ["хийсийм"] = ("хийсэн юм", "«хийсэн юм» гэж бүтнээр бичнэ / write in full"),
        ["хийсиймээ"] = ("хийсэн юм ээ", "«хийсэн юм ээ» гэж бүтнээр бичнэ / write in full"),
        ["хийсэнн"] = ("хийсэн нь", "«нь» сул үгийг салгаж бичнэ / write separately"),
        ["хийсэнээ"] = ("хийснээ", "Балархай эгшиг гээгдэнэ: хийснээ / vowel drop"),
        ["хийсэнээрээ"] = ("хийснээрээ", "Балархай эгшиг гээгдэнэ: хийснээрээ / vowel drop"),
        ["хийхэм"] = ("хийх юм", "«хийх юм» гэж салгаж бичнэ / write separately"),
        ["хийчэх"] = ("хийчих", "«-чих» тогтмол: хийчих / invariant -чих"),
        ["хийчэхлээ"] = ("хийчихлээ", "«-чих» тогтмол: хийчихлээ / invariant -чих"),
        ["хийээе"] = ("хийе", "«хийе» гэж бичнэ / correct spelling"),
        ["хотдо"] = ("хотод", "«хотод» гэж бичнэ / correct form"),
        ["хотдээ"] = ("хотдоо", "Эгшиг зохицол: «хотдоо» гэж бичнэ / vowel harmony"),
        ["хотынхоон"] = ("хотынхон", "«-хон» богино бичнэ: хотынхон / short vowel"),
        ["хэзэ"] = ("хэзээ", "Эгшиг сунгах «ээ»-г орхижээ / missing long vowel"),
        ["хэзээч"] = ("хэзээ ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["хэлнэдээ"] = ("хэлнэ дээ", "«хэлнэ дээ» гэж салгаж бичнэ / write separately"),
        ["хэлсийм"] = ("хэлсэн юм", "«хэлсэн юм» гэж бүтнээр бичнэ / write in full"),
        ["хэлхээ"] = ("хэлэхээ", "«хэлэхээ» гэж бүтнээр бичнэ / write in full"),
        ["хэлэхэм"] = ("хэлэх юм", "«хэлэх юм» гэж салгаж бичнэ / write separately"),
        ["хэлээе"] = ("хэлье", "«хэлье» гэж бичнэ / correct spelling"),
        ["хэнч"] = ("хэн ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["хэрэггү"] = ("хэрэггүй", "«-гүй» гэж бүтэн бичнэ / write the full suffix -гүй"),
        ["хэрэгтэйй"] = ("хэрэгтэй", "Давхар үсэг / doubled letter"),
        ["хэрэгтэйюу"] = ("хэрэгтэй юу", "«хэрэгтэй юу» гэж салгаж бичнэ / write separately"),
        ["хүүхдэдээ"] = ("хүүхэддээ", "Үсэг дутуу: хүүхэддээ (нэг хүүхэд) эсвэл хүүхдүүддээ (олон хүүхэд) / missing letter"),
        ["хөдөөнийхөөн"] = ("хөдөөнийхөн", "«-хөн» богино бичнэ: хөдөөнийхөн / short vowel"),
        ["цагагаар"] = ("цаг агаар", "Салгаж бичнэ / write separately"),
        ["чадахгү"] = ("чадахгүй", "«-гүй» гэж бүтэн бичнэ / write the full suffix -гүй"),
        ["чадахуу"] = ("чадах уу", "«чадах уу» гэж салгаж бичнэ / write separately"),
        ["шдээ"] = ("шүү дээ", "«шүү дээ» гэж салгаж бичнэ / write separately"),
        ["шүүдээ"] = ("шүү дээ", "«шүү дээ» гэж салгаж бичнэ / write separately"),
        ["эдийнзасаг"] = ("эдийн засаг", "Салгаж бичнэ / write separately"),
        ["энэч"] = ("энэ ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["эрдэл"] = ("эрсдэл", "«эрсдэл» гэж бичнэ / write «эрсдэл» (risk)"),
        ["эрүүлмэнд"] = ("эрүүл мэнд", "Салгаж бичнэ / write separately"),
        ["эрүүлмэндын"] = ("эрүүл мэндийн", "«эрүүл мэндийн» гэж бичнэ / correct phrase"),
        ["эхлэд"] = ("эхлээд", "Эгшиг сунгах «ээ»-г орхижээ / missing long vowel"),
        ["юмаа"] = ("юм аа", "«юм аа» гэж сул үгийг салгаж бичнэ"),
        ["юмбэ"] = ("юм бэ", "«юм бэ» гэж салгаж бичнэ / write separately"),
        ["юмдаа"] = ("юм даа", "«юм даа» гэж салгаж бичнэ / write separately"),
        ["юмуу"] = ("юм уу", "«юм уу» гэж салгаж бичнэ / write separately"),
        ["юмшиг"] = ("юм шиг", "«юм шиг» гэж салгаж бичнэ / write separately"),
        ["юундаа"] = ("юунд аа", "«юунд аа» гэж сул үгийг салгаж бичнэ"),
        ["юуч"] = ("юу ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["яагад"] = ("яагаад", "Эгшиг сунгах «аа»-г орхижээ / missing long vowel"),
        ["яажч"] = ("яаж ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["яанаа"] = ("яана аа", "«яана аа» гэж салгаж бичнэ / write separately"),
        ["яахам"] = ("яах юм", "«яах юм» гэж салгаж бичнэ / write separately"),
        ["яваая"] = ("явъя", "«явъя» гэж ъ-тэй бичнэ / separator ъ"),
        ["явнаа"] = ("явна аа", "«явна аа» гэж салгаж бичнэ / write separately"),
        ["явнадаа"] = ("явна даа", "«явна даа» гэж салгаж бичнэ / write separately"),
        ["явнауу"] = ("явна уу", "«явна уу» гэж салгаж бичнэ / write separately"),
        ["явсам"] = ("явсан юм", "«явсан юм» гэж бүтнээр бичнэ / write in full"),
        ["явсанаа"] = ("явснаа", "Балархай эгшиг гээгдэнэ: явснаа / vowel drop"),
        ["явсанаараа"] = ("явснаараа", "Балархай эгшиг гээгдэнэ: явснаараа / vowel drop"),
        ["явсанийгаа"] = ("явсныгаа", "Балархай эгшиг гээгдэнэ: явсныгаа / vowel drop"),
        ["явсанн"] = ("явсан нь", "«нь» сул үгийг салгаж бичнэ / write separately"),
        ["явсийм"] = ("явсан юм", "«явсан юм» гэж бүтнээр бичнэ / write in full"),
        ["явсиймаа"] = ("явсан юм аа", "«явсан юм аа» гэж бүтнээр бичнэ / write in full"),
        ["явхаа"] = ("явахаа", "«явахаа» гэж бүтнээр бичнэ / write in full"),
        ["явчха"] = ("явчих", "«-чих» тогтмол: явчих / invariant -чих"),
        ["ямарч"] = ("ямар ч", "«ч» сул үгийг салгаж бичнэ / write «ч» separately"),
        ["үгний"] = ("үгийн", "§10: г-ээр төгссөн эр үгэнд харьяалахын -ийн бичнэ, н оруулахгүй: үг + -ийн = үгийн. Жишээ: анги → ангийн, айраг → айргийн, багш → багшийн."),
        ["үгнүүд"] = ("үгс", "Давхар олон тоо: үгсийн олон тоо үгс / double plural"),
        ["үгнүүдийг"] = ("үгсийг", "Давхар олон тоо: үгсийн олон тоо үгс / double plural"),
        ["үгү"] = ("үгүй", "«үгүй» гэж бүтэн бичнэ / write the full word"),
        ["үгүйээ"] = ("үгүй ээ", "«үгүй ээ» гэж салгаж бичнэ / write separately"),
        ["үгүйюу"] = ("үгүй юу", "«үгүй юу» гэж салгаж бичнэ / write separately"),
        ["үзсийм"] = ("үзсэн юм", "«үзсэн юм» гэж бүтнээр бичнэ / write in full"),
        ["үзхээ"] = ("үзэхээ", "«үзэхээ» гэж бүтнээр бичнэ / write in full"),
        ["үндэстэний"] = ("үндэстний", "Балархай эгшиг гээгдэнэ: үндэстний / vowel drop"),
        ["үнэхэр"] = ("үнэхээр", "Эгшиг сунгах «ээ»-г орхижээ / missing long vowel"),
        ["өгнөдөө"] = ("өгнө дөө", "«өгнө дөө» гэж салгаж бичнэ / write separately"),
        ["өгнөө"] = ("өгнө өө", "«өгнө өө» гэж салгаж бичнэ / write separately"),
        ["өгөөе"] = ("өгье", "«өгье» гэж бичнэ / correct spelling"),
        ["өнөдөр"] = ("өнөөдөр", "Эгшиг сунгах «өө»-г орхижээ / missing long vowel"),
        ["өөрийх"] = ("өөрийнх", "«өөрийнх» гэж Н-тэй бичнэ / keep the н"),
        ["өөрийхөө"] = ("өөрийнхөө", "«өөрийнхөө» гэж Н-тэй бичнэ / keep the н"),
        ["өөрийхөөрөө"] = ("өөрийнхөөрөө", "«өөрийнхөөрөө» гэж Н-тэй бичнэ / keep the н"),
    };

    // Curated orthography fixes from grammar.js ORTHO_CURATED:
    // wrong -> (correct, rule section id).
    private static readonly Dictionary<string, (string Correct, string Section)> OrthoCurated =
        new(StringComparer.OrdinalIgnoreCase)
    {
        ["авж"] = ("авч", "s40"),
        ["авжээ"] = ("авчээ", "s40"),
        ["авя"] = ("авъя", "s34"),
        ["аптека"] = ("аптек", "s49"),
        ["банда"] = ("банди", "s19"),
        ["гарха"] = ("гархи", "s19"),
        ["жэл"] = ("жил", "s27"),
        ["комиссиа"] = ("комисс", "s49"),
        ["лекциа"] = ("лекц", "s49"),
        ["мандна"] = ("мандана", "s25"),
        ["мөлхнө"] = ("мөлхөнө", "s25"),
        ["номонд"] = ("номд", "s44"),
        ["номондоо"] = ("номдоо", "s44"),
        ["олё"] = ("олъё", "s34"),
        ["оршно"] = ("оршино", "s25"),
        ["салха"] = ("салхи", "s19"),
        ["станциа"] = ("станц", "s49"),
        ["угтя"] = ("угтъя", "s34"),
        ["урсна"] = ("урсана", "s25"),
        ["фабрика"] = ("фабрик", "s49"),
        ["чэмээ"] = ("чимээ", "s27"),
        ["шэрээ"] = ("ширээ", "s27"),
        ["үзэе"] = ("үзье", "s34"),
        ["өгж"] = ("өгч", "s40"),
        ["өгжээ"] = ("өгчээ", "s40"),
        ["өгөе"] = ("өгье", "s34"),
    };
}
