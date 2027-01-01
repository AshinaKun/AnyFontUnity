using System.Text.RegularExpressions;

namespace AnyFontUnity.Core.Translation;

/// <summary>
/// Mongolian Smart Engine ("Монгол Ухаан") — our own grammar-correct
/// translation engine built from the ground up from what we have:
/// 784-entry game glossary, 112 patterns, translation memory, name
/// transliteration, the Монгол зөв бичих grammar validator (§ rules,
/// vowel harmony, common errors) and the 621k-stem dict-mn spellchecker.
///
/// Pipeline (like XUnity/Translator++ engines, but Mongolian-first):
/// 1. Exact glossary / translation-memory hit  -> confidence 100
/// 2. Pattern translation ({n}/{s})            -> confidence 95
/// 3. Protect names, placeholders and rich-text tags, send the rest to
///    a raw MT provider (Google free by default), restore protected
///    parts with transliterated names
/// 4. Grammar-correct post-edit: common errors, phrase rules, vowel
///    harmony suffixes, spacing/punctuation, capitalization
/// 5. Spellcheck scoring: unknown-word ratio lowers confidence and
///    tags the row for human review instead of silently shipping it
/// </summary>
public sealed class MongolianSmartEngine
{
    public sealed record SmartResult(
        string Mongolian,
        int Confidence,
        string Method,
        IReadOnlyList<string> Notes);

    private readonly MongolianGameTranslator _translator;
    private readonly Dictionary<string, string> _memory;
    private readonly Func<string, Task<string?>>? _rawMt;

    public MongolianSmartEngine(
        IEnumerable<TranslationEntry>? userEntries = null,
        Func<string, Task<string?>>? rawMt = null)
    {
        var entries = MongolianGameTranslator.BuiltInGlossary
            .Concat(MongolianPatternTranslator.BuiltInPatterns)
            .Concat(userEntries ?? []);
        _translator = new MongolianGameTranslator(entries);
        _memory = (userEntries ?? [])
            .Where(e => e.Mongolian.Trim().Length > 0)
            .GroupBy(e => e.Source, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Mongolian, StringComparer.OrdinalIgnoreCase);
        _rawMt = rawMt;
    }

    /// <summary>Offline stages only: memory, glossary, patterns.</summary>
    public SmartResult? TranslateOffline(string source)
    {
        string text = (source ?? string.Empty).Trim();
        if (text.Length == 0) return null;
        if (_memory.TryGetValue(text, out string? remembered))
        {
            return new SmartResult(PostEdit(remembered), 100, "🧠 memory", []);
        }
        TranslationResult result = _translator.Translate(text);
        if (result.Found && result.Mongolian != text)
        {
            bool isPattern = text.Any(char.IsDigit);
            return new SmartResult(PostEdit(result.Mongolian), isPattern ? 95 : 100,
                isPattern ? "🧩 pattern" : "📖 glossary", []);
        }
        return null;
    }

    /// <summary>Full pipeline with raw MT fallback + grammar post-edit.</summary>
    public async Task<SmartResult?> TranslateAsync(string source)
    {
        SmartResult? offline = TranslateOffline(source);
        if (offline is not null) return offline;
        if (_rawMt is null) return null;

        string text = (source ?? string.Empty).Trim();
        var (protectedText, restorations) = Protect(text);
        string? raw = await _rawMt(protectedText).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(raw)) return null;

        string restored = raw.Trim();
        foreach ((string token, string replacement) in restorations)
        {
            restored = restored.Replace(token, replacement);
        }
        string edited = PostEdit(restored);
        var notes = new List<string>();
        int confidence = 80;
        try
        {
            IReadOnlyList<string> unknown = MongolianSpellChecker.Shared.FindUnknownWords(edited);
            int words = Math.Max(1, edited.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
            double unknownRatio = (double)unknown.Count / words;
            confidence -= (int)(unknownRatio * 50);
            if (unknown.Count > 0)
            {
                notes.Add($"spellcheck unknown: {string.Join(", ", unknown.Take(5))}");
            }
        }
        catch
        {
            // Spellchecker is advisory; never block translation on it.
        }
        IReadOnlyList<GrammarIssue> remaining = MongolianGrammarValidator.Check(edited);
        if (remaining.Count > 0)
        {
            confidence -= remaining.Count * 5;
            notes.Add($"{remaining.Count} grammar issue(s) remain");
        }
        return new SmartResult(edited, Math.Clamp(confidence, 5, 95), "🤖 smart MT + grammar", notes);
    }

    /// <summary>Grammar-correct post-editing of any Mongolian text.</summary>
    public static string PostEdit(string mongolian)
    {
        string text = MongolianGrammarValidator.Fix(mongolian ?? string.Empty);
        text = Regex.Replace(text, @"\s+", " ").Trim();
        text = Regex.Replace(text, @"\s+([,.!?;:])", "$1");
        if (text.Length > 0 && char.IsLower(text[0]))
        {
            text = char.ToUpperInvariant(text[0]) + text[1..];
        }
        return text;
    }

    // Protect placeholders {0} %s, rich-text tags <b>...</b> and
    // Capitalized names (transliterated on restore, XUnity-style
    // substitution protection so MT cannot mangle them).
    private static (string, List<(string, string)>) Protect(string text)
    {
        var restorations = new List<(string, string)>();
        int index = 0;
        string Replace(Match match, Func<string, string> restore)
        {
            string token = $"⟦{index++}⟧";
            restorations.Add((token, restore(match.Value)));
            return token;
        }
        string result = Regex.Replace(text, @"\{[0-9a-zA-Z_]+\}|%[sdif]|</?[a-zA-Z][^>]*>",
            m => Replace(m, v => v));
        result = Regex.Replace(result, @"(?<=\s|^)[A-Z][a-z]{2,}(?=\s|[,.!?;:]|$)",
            m => MongolianGameTranslator.BuiltInGlossary.Any(e =>
                    string.Equals(e.Source, m.Value, StringComparison.OrdinalIgnoreCase))
                ? m.Value
                : Replace(m, v => MongolianTransliterator.Transliterate(v)));
        return (result, restorations);
    }
}
