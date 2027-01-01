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
}
