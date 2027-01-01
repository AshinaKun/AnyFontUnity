using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;

namespace AnyFontUnity.Core.Translation;

/// <summary>
/// Full Mongolian spellcheck using the dict-mn Hunspell dictionary
/// (621k stems, MPL-2.0, by Batmunkh Dorjgotov — see
/// Translation/dict/LICENSE-dict-mn.txt), embedded gzip-compressed.
///
/// Engine ported from Tsogt's Монгол зөв бичих extension (engine.js):
/// validates words by reverse suffix stripping with continuation
/// flags, conditions, compounds and number compounds. Loading is lazy
/// and one-time; checking is memoised.
/// </summary>
public sealed class MongolianSpellChecker
{
    private sealed record Rule(string Flag, string Strip, string Add, string[] Continuation, Regex? Condition);

    private readonly Dictionary<string, string> _stems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Rule>> _rulesByAdd = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _memo = new(StringComparer.Ordinal);
    private const string Forbidden = "!!";
    private const string OnlyInCompound = "oc";
    private const string CompoundFlag = "++";

    private static readonly Lazy<MongolianSpellChecker> SharedInstance = new(() => new MongolianSpellChecker());
    public static MongolianSpellChecker Shared => SharedInstance.Value;

    public int StemCount => _stems.Count;

    public MongolianSpellChecker()
    {
        ParseAff(ReadEmbeddedGzip("AnyFontUnity.Core.Translation.dict.mn_MN.aff.gz.b64"));
        ParseDic(ReadEmbeddedGzip("AnyFontUnity.Core.Translation.dict.mn_MN.dic.gz.b64"));
    }

    private static string ReadEmbeddedGzip(string logicalName)
    {
        Assembly assembly = typeof(MongolianSpellChecker).Assembly;
        using Stream? stream = assembly.GetManifestResourceStream(logicalName)
            ?? throw new InvalidOperationException($"Embedded dictionary resource missing: {logicalName}");
        using var reader0 = new StreamReader(stream);
        byte[] compressed = Convert.FromBase64String(reader0.ReadToEnd());
        using var gzip = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        return reader.ReadToEnd();
    }

    private void ParseAff(string text)
    {
        var conditionCache = new Dictionary<string, Regex?>(StringComparer.Ordinal);
        foreach (string line in text.Split('\n'))
        {
            string[] p = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 5 || p[0] != "SFX" || p[2] is "Y" or "N")
            {
                continue;
            }
            string flag = p[1];
            string strip = p[2] == "0" ? string.Empty : p[2];
            string add = p[3];
            string[] continuation = [];
            int slash = add.IndexOf('/');
            if (slash >= 0)
            {
                string cont = add[(slash + 1)..];
                add = add[..slash];
                continuation = Enumerable.Range(0, cont.Length / 2)
                    .Select(i => cont.Substring(i * 2, 2)).ToArray();
            }
            if (add == "0") add = string.Empty;
            Regex? condition = null;
            if (p[4] != ".")
            {
                if (!conditionCache.TryGetValue(p[4], out condition))
                {
                    try { condition = new Regex("(?: " + p[4] + ")$".Replace(" ", ""), RegexOptions.Compiled); }
                    catch { condition = null; }
                    conditionCache[p[4]] = condition;
                }
            }
            if (!_rulesByAdd.TryGetValue(add, out List<Rule>? list))
            {
                list = [];
                _rulesByAdd[add] = list;
            }
            list.Add(new Rule(flag, strip, add, continuation, condition));
        }
    }

    private void ParseDic(string text)
    {
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line.All(char.IsDigit))
            {
                continue;
            }
            int slash = line.LastIndexOf('/');
            if (slash > 0)
            {
                _stems[line[..slash]] = line[(slash + 1)..];
            }
            else
            {
                _stems[line] = string.Empty;
            }
        }
    }

    private static bool HasFlag(string flags, string flag)
    {
        for (int i = 0; i + 1 < flags.Length; i += 2)
        {
            if (flags.AsSpan(i, 2).SequenceEqual(flag))
            {
                return true;
            }
        }
        return false;
    }

    private bool StemOk(string form, string? required, string? stemFlag)
    {
        if (!_stems.TryGetValue(form, out string? flags))
        {
            return false;
        }
        if (HasFlag(flags, Forbidden)) return false;
        if (required is not null && !HasFlag(flags, required)) return false;
        if (stemFlag is not null && !HasFlag(flags, stemFlag)) return false;
        if (stemFlag is null && HasFlag(flags, OnlyInCompound)) return false;
        return true;
    }

    private bool CanDerive(string form, string? required, int depth, string? stemFlag)
    {
        string key = $"{form}|{required}|{depth}|{stemFlag}";
        if (_memo.TryGetValue(key, out bool hit))
        {
            return hit;
        }
        bool ok = StemOk(form, required, stemFlag);
        if (!ok && depth < 6 && form.Length >= 2)
        {
            bool lastLevel = depth >= 5;
            int maxK = Math.Min(10, form.Length); // FULLSTRIP
            for (int k = 1; k <= maxK && !ok; k++)
            {
                string add = form[^k..];
                if (!_rulesByAdd.TryGetValue(add, out List<Rule>? rules)) continue;
                string baseForm = form[..^k];
                foreach (Rule rule in rules)
                {
                    if (required is not null && !rule.Continuation.Contains(required)) continue;
                    string prev = baseForm + rule.Strip;
                    if (prev.Length == 0) continue;
                    if (rule.Condition is not null && !rule.Condition.IsMatch(prev)) continue;
                    if (lastLevel || prev.Length < 2
                        ? StemOk(prev, rule.Flag, stemFlag)
                        : CanDerive(prev, rule.Flag, depth + 1, stemFlag))
                    {
                        ok = true;
                        break;
                    }
                }
            }
            if (!ok && _rulesByAdd.TryGetValue(string.Empty, out List<Rule>? zeroRules))
            {
                foreach (Rule rule in zeroRules)
                {
                    if (required is not null && !rule.Continuation.Contains(required)) continue;
                    string prev = form + rule.Strip;
                    if (rule.Condition is not null && !rule.Condition.IsMatch(prev)) continue;
                    if (lastLevel || prev.Length < 2
                        ? StemOk(prev, rule.Flag, stemFlag)
                        : CanDerive(prev, rule.Flag, depth + 1, stemFlag))
                    {
                        ok = true;
                        break;
                    }
                }
            }
        }
        if (_memo.Count > 400_000) _memo.Clear();
        _memo[key] = ok;
        return ok;
    }

    private bool IsCompound(string word)
    {
        for (int i = 2; i < word.Length - 1; i++)
        {
            string left = word[..i];
            string right = word[i..];
            bool leftOk = (_stems.TryGetValue(left, out string? flags)
                           && HasFlag(flags, CompoundFlag) && !HasFlag(flags, Forbidden))
                          || (left.Length >= 5 && IsCompound(left));
            if (leftOk && CanDerive(right, null, 0, CompoundFlag))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>True when the word is a known Mongolian form.</summary>
    public bool IsCorrect(string? word)
    {
        if (string.IsNullOrWhiteSpace(word))
        {
            return true;
        }
        string w = word.Trim();
        if (w.All(c => !char.IsLetter(c)))
        {
            return true; // numbers/punctuation
        }
        string lower = w.ToLowerInvariant();
        string capitalised = char.ToUpperInvariant(lower[0]) + lower[1..];
        return CanDerive(w, null, 0, null)
               || CanDerive(lower, null, 0, null)
               || CanDerive(capitalised, null, 0, null)
               || IsCompound(lower);
    }

    /// <summary>Returns Mongolian words in the text that are not recognised.</summary>
    public IReadOnlyList<string> FindUnknownWords(string text)
    {
        var unknown = new List<string>();
        foreach (Match m in Regex.Matches(text ?? string.Empty, @"[А-Яа-яӨөҮүЁё]+(?:-[А-Яа-яӨөҮүЁё]+)*"))
        {
            if (!IsCorrect(m.Value) && !unknown.Contains(m.Value))
            {
                unknown.Add(m.Value);
            }
        }
        return unknown;
    }
}
