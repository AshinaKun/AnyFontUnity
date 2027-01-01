using System.Text;
using AnyFontUnity.Core.Extraction;
using AnyFontUnity.Core.Fonts;
using AnyFontUnity.Core.Translation;
using Xunit;

namespace AnyFontUnity.Tests;

public sealed class MongolianTranslationTests
{
    [Fact]
    public void BuiltInGlossary_TranslatesCommonGameUiToMongolian()
    {
        MongolianGameTranslator translator = MongolianGameTranslator.CreateWithBuiltInGlossary();

        Assert.Equal("Шинэ тоглоом", translator.Translate("New Game").Mongolian);
        Assert.Equal("Тохиргоо", translator.Translate("settings").Mongolian);
        Assert.Equal("Үргэлжлүүлэх", translator.Translate("  Continue  ").Mongolian);
        Assert.True(translator.Translate("New Game").Found);
        Assert.False(translator.Translate("Some untranslated sentence").Found);
    }

    [Fact]
    public void UserDictionary_OverridesBuiltInGlossary()
    {
        MongolianGameTranslator translator = MongolianGameTranslator.CreateWithBuiltInGlossary();
        translator.Merge([new TranslationEntry("Settings", "Тохиргооны цэс")]);

        Assert.Equal("Тохиргооны цэс", translator.Translate("Settings").Mongolian);
    }

    [Fact]
    public void Csv_RoundTripsEntriesWithCommasAndQuotes()
    {
        var translator = new MongolianGameTranslator(
        [
            new TranslationEntry("Hello, traveler", "Сайн байна уу, аялагч аа", "NPC greeting"),
            new TranslationEntry("Say \"yes\"", "«Тийм» гэж хэл", null)
        ]);

        IReadOnlyList<TranslationEntry> imported =
            MongolianGameTranslator.ImportCsv(translator.ExportCsv());

        Assert.Equal(2, imported.Count);
        Assert.Contains(imported, e => e.Source == "Hello, traveler" && e.Mongolian == "Сайн байна уу, аялагч аа");
        Assert.Contains(imported, e => e.Source == "Say \"yes\"");
    }

    [Fact]
    public void Json_RoundTripsEntries()
    {
        MongolianGameTranslator translator = MongolianGameTranslator.CreateWithBuiltInGlossary();

        IReadOnlyList<TranslationEntry> imported =
            MongolianGameTranslator.ImportJson(translator.ExportJson());

        Assert.Equal(translator.Count, imported.Count);
        Assert.Contains(imported, e => e.Source == "New Game" && e.Mongolian == "Шинэ тоглоом");
    }

    [Fact]
    public void ValidatePlaceholders_WarnsWhenPlaceholderOrTagIsDropped()
    {
        IReadOnlyList<string> warnings = MongolianGameTranslator.ValidatePlaceholders(
            "You found {0} <color=red>gold</color>",
            "Та алт оллоо");

        Assert.Equal(3, warnings.Count);
        Assert.Empty(MongolianGameTranslator.ValidatePlaceholders(
            "You found {0} gold",
            "Та {0} алт оллоо"));
    }

    [Fact]
    public void FontCoverage_MongolianProbeRequiresOeAndUe()
    {
        // Every Mongolian probe character except Ө/ө and Ү/ү: a Russian-only font.
        var russianOnly = new HashSet<int>();
        foreach (Rune r in "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя₮".EnumerateRunes())
        {
            russianOnly.Add(r.Value);
        }

        LanguageMissingGlyphsResult result =
            FontCoverageAnalyzer.FindMissingCharactersForLanguage(russianOnly, "mn");

        Assert.Equal("mn", result.Code);
        Assert.Equal(71, result.TotalProbeChars);
        Assert.Equal(67, result.SupportedChars);
        Assert.Equal(["Ө", "Ү", "ө", "ү"], result.MissingCharacters);

        FontCoverageReport report = FontCoverageAnalyzer.Analyze(russianOnly);
        LanguageCoverageItem mongolian = report.Languages.Single(l => l.Code == "mn");
        Assert.Equal(LanguageSupportStatus.Partial, mongolian.Status);
        Assert.Equal("Шинэ тоглоом", mongolian.SampleText);
    }

    [Fact]
    public void MongolianFontPack_IsDefinedWithMongolianLanguageCode()
    {
        var packService = new FontPackService();
        FontPackDefinition? pack = packService.GetPacks().FirstOrDefault(p => p.PackId == "mongolian");

        Assert.NotNull(pack);
        Assert.Contains("mn", pack!.LanguageCodes);
        Assert.True(pack.Fonts.Count >= 5);
        Assert.All(pack.Fonts, f => Assert.StartsWith("https://", f.DownloadUrl, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(pack.Fonts, f => f.FileName == "NotoSansMongolian-Regular.ttf");
    }

    [Fact]
    public void GrammarValidator_FixesCommonErrorsFromExtension()
    {
        Assert.Equal("та итгэлтэй байна уу?", MongolianGrammarValidator.Fix("та итгэлтэй байнуу?"));
        Assert.Equal("Өнөөдөр сайхан байна", MongolianGrammarValidator.Fix("Өнөдөр сайхан байна"));
        Assert.Equal("гавьяа", MongolianGrammarValidator.Fix("гавъяа"));
        Assert.Equal("үгийн", MongolianGrammarValidator.Fix("үгний"));
    }

    [Fact]
    public void GrammarValidator_FixesPhraseRules()
    {
        Assert.Equal("хэд бэ", MongolianGrammarValidator.Fix("хэд вэ"));
        Assert.Equal("гэр уруу", MongolianGrammarValidator.Fix("гэр руу"));
        Assert.Equal("байна уу", MongolianGrammarValidator.Fix("байна үү"));
        Assert.Equal("ирэх үү", MongolianGrammarValidator.Fix("ирэх уу"));
        Assert.Equal("явж байна", MongolianGrammarValidator.Fix("явч байна"));
    }

    [Fact]
    public void GrammarValidator_FixesHarmonyAndSpacing()
    {
        Assert.Equal("Шинэ тоглоом", MongolianGrammarValidator.Fix("Шинэ  тоглоом"));
        Assert.Equal("Сайн байна уу?", MongolianGrammarValidator.Fix("Сайн байна уу ?"));
        // ө-stem with wrong comitative vowel -> -тэй
        Assert.Equal("мөнгөтэй", MongolianGrammarValidator.Fix("мөнгөтой"));
    }

    [Fact]
    public void GrammarValidator_CorrectTextPassesUntouched()
    {
        foreach (string text in new[] { "Шинэ тоглоом", "Тохиргоо", "Үргэлжлүүлэх", "Өлгий", "Сүхбаатар", "төгрөг", "Та итгэлтэй байна уу?" })
        {
            Assert.Empty(MongolianGrammarValidator.Check(text));
            Assert.Equal(text, MongolianGrammarValidator.Fix(text));
        }
    }

    [Fact]
    public void GrammarValidator_BuiltInGlossaryIsClean()
    {
        // Every built-in glossary translation must pass the validator,
        // so runtime injection never shows a flagged string.
        foreach (TranslationEntry entry in MongolianGameTranslator.BuiltInGlossary)
        {
            IReadOnlyList<GrammarIssue> issues = MongolianGrammarValidator.Check(entry.Mongolian);
            Assert.True(issues.Count == 0,
                $"{entry.Source} => {entry.Mongolian}: {string.Join("; ", issues.Select(i => i.Text + "->" + i.Suggestion))}");
        }
    }

    [Fact]
    public void PatternTranslation_TranslatesDynamicStrings()
    {
        var translator = MongolianGameTranslator.CreateWithBuiltInGlossary();
        Assert.Equal("5-р түвшин", translator.Translate("Level 5").Mongolian);
        Assert.Equal("Танд 128 зоос байна", translator.Translate("You have 128 coins").Mongolian);
        Assert.Equal("Эрүүл мэнд: 45/100", translator.Translate("HP: 45/100").Mongolian);
        Assert.Equal("3-аас 1", translator.Translate("1 of 3").Mongolian);
        Assert.Equal("Жон нэгдлээ", translator.Translate("Жон joined").Mongolian);
        Assert.True(translator.Translate("Level 12").Found);
    }

    [Fact]
    public void PatternTranslation_UserPatternsWin()
    {
        var translator = new MongolianGameTranslator(
            [new TranslationEntry("Level {n}", "Түвшин {n}")]);
        Assert.Equal("Түвшин 7", translator.Translate("Level 7").Mongolian);
    }

    [Fact]
    public void Transliterator_ConvertsEnglishNames()
    {
        Assert.Equal("Жон", MongolianTransliterator.Transliterate("John"));
        Assert.Equal("Сара", MongolianTransliterator.Transliterate("Sarah"));
        Assert.Equal("Майкл", MongolianTransliterator.Transliterate("Michael"));
        Assert.Equal("Жон Смит", MongolianTransliterator.Transliterate("John Smith"));
    }

    [Fact]
    public void SpellChecker_RecognisesMongolianForms()
    {
        MongolianSpellChecker checker = MongolianSpellChecker.Shared;
        Assert.True(checker.StemCount > 600_000);
        Assert.True(checker.IsCorrect("тоглоом"));
        Assert.True(checker.IsCorrect("Шинэ"));
        Assert.True(checker.IsCorrect("тохиргоо"));
        Assert.False(checker.IsCorrect("тоглооммм"));
        Assert.Contains("алдаатайй", checker.FindUnknownWords("Шинэ алдаатайй тоглоом"));
    }

    [Fact]
    public void SmartEngine_OfflineGlossaryAndPattern()
    {
        var engine = new MongolianSmartEngine();
        Assert.Equal("Шинэ тоглоом", engine.TranslateOffline("New Game")?.Mongolian);
        Assert.Equal(100, engine.TranslateOffline("New Game")?.Confidence);
        Assert.Equal("5-р түвшин", engine.TranslateOffline("Level 5")?.Mongolian);
    }

    [Fact]
    public void SmartEngine_PostEditFixesGrammar()
    {
        Assert.Equal("Та итгэлтэй байна уу?", MongolianSmartEngine.PostEdit("та итгэлтэй байнуу?"));
    }

    [Fact]
    public async Task SmartEngine_ProtectsNamesAndPlaceholders()
    {
        var engine = new MongolianSmartEngine(rawMt: text => Task.FromResult<string?>(text.Replace("⟦", "⟦")));
        MongolianSmartEngine.SmartResult? result = await engine.TranslateAsync("John has {0} coins");
        Assert.NotNull(result);
        Assert.Contains("Жон", result!.Mongolian);
        Assert.Contains("{0}", result.Mongolian);
    }
}
