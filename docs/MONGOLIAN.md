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

- Built-in English → Mongolian glossary of ~100 common game-UI terms.
- Your CSV/JSON dictionary merges over the glossary (your entries win).
- Placeholder validation warns when a translation drops `{0}`, `%s`,
  `<color>` tags, etc. — the most common fan-translation crash.

## How to translate a Unity game into Mongolian with this build

1. Build on Windows (see below) and run `AnyFontUnity.exe`.
2. Add the game in **Game Library**, then **Scan Fonts**.
3. In **Replace Fonts**, download the **Монгол** font pack, set the preview
   language to **MN**, and filter the font library by **MN** support.
4. Assign a Mongolian-capable font (Noto Sans is a safe default) to each
   original font, tune scale/line height, and click **Apply Patch**.
5. Translate the game's text with the dictionary tool above (or your own
   fan-translation files), keeping placeholders intact.
6. Launch the game and check Ө/Ү words (e.g. “Өлгий”, “Сүхбаатар”, “төгрөг”)
   render without boxes or fallback glyphs.

## Honest scope / next steps

- This build makes Mongolian text **render correctly** in Unity games and
  provides the **translation dictionary workflow**. It does not yet inject
  translated strings into a running game automatically; runtime text
  replacement hooks (per text engine: TMP, UI.Text, NGUI) are the next phase.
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
