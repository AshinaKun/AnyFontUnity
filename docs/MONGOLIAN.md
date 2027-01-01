# Mongolian Unity Translation in AnyFontUnity

This fork adds Mongolian (Монгол) support to AnyFontUnity, the runtime
font/image replacement tool for Unity PC games. It is based on
[xSh4r103/AnyFontUnity](https://github.com/xSh4r103/AnyFontUnity) and remains
under the GNU General Public License v3.0 (see `LICENSE`).

## Why Mongolian needed special handling

Mongolian Cyrillic is the Russian alphabet **plus two letters**:

| Letter | Unicode | Why it breaks |
| --- | --- | --- |
| Ө ө | U+04E8 / U+04E9 | Cyrillic Extended, outside U+0400–U+045F |
| Ү ү | U+04AE / U+04AF | Cyrillic Extended, outside U+0400–U+045F |
| ₮ | U+20AE | Tugrik sign, often missing from game fonts |

Most Unity games ship TextMeshPro atlases with only ASCII (or ASCII + Russian),
so Mongolian text renders as `□` boxes — and even a "Cyrillic" font can be
missing Ө/Ү. This fork fixes that at every layer of the tool.

## What was added

### 1. Mongolian glyph coverage everywhere it matters
- **Native SDF atlas baker** (`src/native/common/afu_sdf_baker.cpp`) and the
  **TMP prepopulate charset** (`src/native/common/afu_utf8.cpp`) now include
  Ө ө Ү ү and ₮, so baked/prepopulated atlases contain the Mongolian letters.
- **Runtime warmup probes** (IL2CPP + Mono font factories) include Ө and ү.
- **Font coverage analyzer** has a new `mn` language probe (full 35-letter
  Mongolian alphabet + ₮, sample text “Шинэ тоглоом”). A Russian-only font now
  correctly reports Mongolian as *Partial* and lists the exact missing letters.
- **Font compatibility validator** probes Ө/ү when checking a replacement font
  for Mongolian.

### 2. Mongolian font pack
A new one-click OFL pack, **Монгол (Mongolian)**, in the Font Packs dialog:
Noto Sans, Noto Serif, Exo 2, Lora, Caveat, JetBrains Mono, and
Noto Sans Mongolian (traditional vertical script, experimental — Unity text
engines have limited vertical shaping support, so Cyrillic is the recommended
translation target).

### 3. Mongolian in the UI
- New **MN** chips in Replace Fonts: preview sample language (“Шинэ тоглоом”)
  and required-language filter, so you can find fonts that truly support
  Mongolian before assigning them.
- New UI locale `locales/mn.json` (Монгол). Main screens are translated;
  remaining technical strings fall back to English and are marked as a draft
  for native-speaker review. Select it under **Settings → Display Language**.
  Mongolian Windows installs now default to it.

### 4. Mongolian game-translation dictionary (new)
`AnyFontUnity.Core.Translation.MongolianGameTranslator` plus a CLI command:

```powershell
# Translate strings with the built-in game-UI glossary
AnyFontUnity.Cli translate-mn "New Game" "Settings" "Continue"
# New Game => Шинэ тоглоом
# Settings => Тохиргоо
# Continue => Үргэлжлүүлэх

# Export the glossary, edit it for your game, then use your dictionary
AnyFontUnity.Cli translate-mn --export-glossary glossary.csv
AnyFontUnity.Cli translate-mn --file strings.txt --dict my-game.csv --out translated.txt
```

- Built-in English → Mongolian glossary of 784 common game-UI terms.
- Your CSV/JSON dictionary merges over the glossary (your entries win).
- Placeholder validation warns when a translation drops `{0}`, `%s`,
  `<color>` tags, etc. — the most common fan-translation crash.

### 5. Runtime Mongolian text injection (new)
The native cores (IL2CPP + Mono) now hook the text setters of
TextMeshPro (`TMP_Text.text`), Unity UI (`UI.Text.text`), `TextMesh.text`,
NGUI (`UILabel.text`) and UI Toolkit (`TextElement.text`). When a game sets
an English string that exists in the dictionary, the Mongolian translation
is shown instead — no game files are modified.

- Dictionary layers: built-in glossary → `AnyFontUnity/translation-mn.csv`
  (seeded next to the game on Apply Patch, edit it freely) →
  `AnyFontUnity/translation-mn.json`. Your entries override the glossary.
- Lookup ignores case/extra whitespace and preserves rich-text wrappers
  (`<b>Settings</b>` → `<b>Тохиргоо</b>`).
- Text already on screen when a component enables is translated too.
- Untranslated strings are collected to
  `AnyFontUnity/untranslated-mn.txt` (CSV-ready) so you can translate them,
  paste them into `translation-mn.csv`, and restart the game.
- Config switches in `AnyFontUnity/config.json` → `global_options`:
  `enable_translation` and `collect_untranslated` (both default `true`).
- The core log (`AnyFontUnity/logs/core.log`) reports
  `TRANSLATE_MN ... entries` and `TranslationMN=ON` in the hook summary.

### 6. Mongolian grammar validator (from Монгол зөв бичих)
Ported from Tsogt's **Монгол зөв бичих** Mongolian Spell & Grammar Checker
extension (v62), included with the author's permission:

- 212 curated common-error corrections (байнуу → байна уу,
  өнөдөр → өнөөдөр, гавъяа → гавьяа…), phrase rules (§44/§50 particles:
  хэд вэ → хэд бэ, гэр руу → гэр уруу), vowel-harmony suffix correction
  (мөнгөтой → мөнгөтэй), curated orthography fixes, spacing/punctuation
  and repeated-word checks.
- CLI validation for fan translations:

```powershell
AnyFontUnity.Cli check-mn "та итгэлтэй байнуу?"
# [common-error] 'байнуу' -> 'байна уу' ...  Fixed: та итгэлтэй байна уу?

AnyFontUnity.Cli check-mn --dict translation-mn.csv          # validate
AnyFontUnity.Cli check-mn --dict translation-mn.csv --fix    # auto-correct
```

- The native runtime also auto-fixes common errors in dictionary
  targets when loading `translation-mn.csv/json`, so corrected
  Mongolian is what shows in-game.
- Every built-in glossary entry is test-verified to pass the validator.

### 7. Pattern translation, editor, spellcheck, transliteration, hot-reload
- **Pattern translation**: dynamic strings match templates with
  `{n}`/`{m}` (number) and `{s}` (any text) placeholders:
  `Level {n}` -> `{n}-р түвшин`, `HP: {n}/{m}` -> `Эрүүл мэнд: {n}/{m}`.
  112 built-in patterns (`docs/mongolian-patterns.csv`); rows with
  placeholders in your own `translation-mn.csv` become patterns too.
- **Translation editor**: new "Mongolian Translation" page in the app —
  edit the dictionary, coverage %, inline grammar issues, one-click
  fix, import `untranslated-mn.txt`, spellcheck.
- **Full spellcheck**: `check-mn --spell` uses the dict-mn Hunspell
  dictionary (621k stems, MPL-2.0 by Batmunkh Dorjgotov, embedded
  compressed) with the suffix-stripping engine from Монгол зөв бичих.
- **Name transliteration**: `AnyFontUnity.Cli translit-mn "John Smith"`
  -> `Жон Смит`.
- **Hot-reload + toggle**: editing `translation-mn.csv/json` while the
  game runs reloads it within a second; **F9** toggles translation
  on/off in-game for EN/MN comparison.

### 8. In-game auto-translation (XUnity.AutoTranslator-style)
Unknown English strings are machine-translated inside the game:
queued, debounced 1s until stable (typewriter dialogue), sent one at
a time to Google Translate (en -> mn), grammar auto-fixed, cached
into `translation-mn.csv`, and applied to the waiting text component.
Spam prevention: dedupe, 8000/session cap, pause after 5 failures.
Hotkeys: **F9** or **Alt+T** toggle EN/MN, **Alt+R** reload dictionary.
Disable with `"enable_auto_translate": false` in config global_options.
Note: auto-translation sends game text to Google; dictionary/pattern
hits never leave the machine.

## How to translate a Unity game into Mongolian with this build

1. Build on Windows (see below) and run `AnyFontUnity.exe`.
2. Add the game in **Game Library**, then **Scan Fonts**.
3. In **Replace Fonts**, download the **Монгол** font pack, set the preview
   language to **MN**, and filter the font library by **MN** support.
4. Assign a Mongolian-capable font (Noto Sans is a safe default) to each
   original font, tune scale/line height, and click **Apply Patch**.
5. Launch the game: common UI strings (New Game, Settings, Continue…)
   already appear in Mongolian via runtime injection.
6. Play, then open `AnyFontUnity/untranslated-mn.txt`, translate the
   collected strings into `AnyFontUnity/translation-mn.csv`, restart, repeat.
7. Check Ө/Ү words (e.g. “Өлгий”, “Сүхбаатар”, “төгрөг”) render without
   boxes or fallback glyphs.

## Honest scope / next steps

- Runtime injection translates **exact dictionary matches** at text-set
  time. It is not machine translation: dialogue and dynamic strings
  (names, numbers inside sentences) need dictionary entries, which the
  untranslated-string collector helps you build per game.
- Strings a game builds once and caches, or draws as textures/sprites,
  may not pass through a text setter; texture replacement covers the
  image case.
- Traditional vertical Mongolian script is included as a font only;
  correct vertical shaping in TMP/UI.Text is not guaranteed.
- The Mongolian UI locale is a draft. Corrections from native speakers are
  very welcome — edit `src/dotnet/AnyFontUnity.UI/locales/mn.json`.

## Building from source

Same as upstream: Windows 10/11 x64, Visual Studio 2022/2026 with
*Desktop development with C++* and CMake, and the .NET 10 SDK.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -PackageZip
dotnet test .\src\dotnet\AnyFontUnity.sln -c Release
```

Mongolian-specific tests live in
`src/dotnet/AnyFontUnity.Tests/MongolianTranslationTests.cs`.
