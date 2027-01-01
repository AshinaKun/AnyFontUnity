# Building AnyFontUnity Mongolian on Windows

Step-by-step for a Windows 10/11 x64 PC. Total time: ~10 minutes if the
prerequisites are already installed, longer for the first Visual Studio
install (several GB download).

## 1. Unzip the source

Unzip `AnyFontUnity-Mongolian.zip` to a short, simple path, for example:

```
C:\Dev\AnyFontUnity-Mongolian
```

Avoid OneDrive folders and very long paths — native C++ builds dislike both.

## 2. Install the prerequisites (once)

### .NET 10 SDK
Open PowerShell and run:

```powershell
winget install Microsoft.DotNet.SDK.10
```

You need the **SDK**, not only the runtime. Check with:

```powershell
dotnet --list-sdks
```

You should see a `10.x` line.

### Visual Studio with C++
Install **Visual Studio Community** (2022 or 2026) from Microsoft, and in the
installer tick exactly this workload:

- ✅ **Desktop development with C++**

Leave its default optional components ticked (MSVC x64/x86 build tools,
Windows SDK, and C++ CMake tools). If Visual Studio is already installed,
open **Visual Studio Installer → Modify** and add that workload instead of
reinstalling.

## 3. Build (one command)

Open PowerShell in the unzipped folder (`Shift + Right-click` in the folder →
*Open PowerShell window here*, or `cd C:\Dev\AnyFontUnity-Mongolian`), then:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-mongolian.ps1
```

This helper script:

1. Checks the .NET 10 SDK, Visual Studio, and CMake, with a clear message if
   something is missing.
2. Runs the upstream `build.ps1 -PackageZip` pipeline: native DLLs (x64 +
   x86), .NET build, **full test suite**, self-contained publish, release ZIP.
3. Verifies `AnyFontUnity.exe`, `locales\mn.json`, and the core DLLs exist.
4. Smoke-tests the Mongolian translator:
   `translate-mn "New Game" "Settings" "Continue"`.
5. Saves everything to `build-mongolian.log`.

## 4. Run it

```
dist\AnyFontUnity\AnyFontUnity.exe
```

First checks inside the app:

1. **Settings → Display Language → Монгол** — UI switches to Mongolian.
2. **Replace Fonts** — click the **MN** preview chip; sample shows
   “Шинэ тоглоом”. Use the **MN** support filter to find Mongolian-capable fonts.
3. **Font Packs** — download the **Монгол (Mongolian)** pack.
4. Add a Unity game, scan fonts, assign Noto Sans, apply the patch, and check
   Ө/Ү words render in-game (e.g. Өлгий, Сүхбаатар, төгрөг).

The shareable release is the ZIP in `dist\`:
`AnyFontUnity-v<version>-win-x64-portable.zip` (plus its `.sha256` file).

## Troubleshooting

| Error | Fix |
| --- | --- |
| `dotnet is not recognized` | Install the SDK (step 2), then close and reopen PowerShell. |
| No `10.x` in `dotnet --list-sdks` | You have a runtime or older SDK. Run `winget install Microsoft.DotNet.SDK.10`. |
| `cmake.exe not found` | Visual Studio Installer → Modify → add **Desktop development with C++** (includes C++ CMake tools). |
| `No supported Visual Studio installation` | Install Visual Studio 2022 or 2026 Community (not VS Code). |
| Scripts are disabled / execution policy | Use the exact command in step 3 — `-ExecutionPolicy Bypass` applies only to that run. |
| Antivirus flags the proxy DLL | Expected for this kind of tool: it drops an unsigned `winhttp.dll`/`version.dll` next to the game. The full source is in the zip if you want to inspect it; only allow it for builds you made yourself. |
| A test fails | The build stops before packaging. Send `build-mongolian.log` to Muse — the failing test name is in there. |
| Build works but Mongolian shows boxes in-game | The assigned font lacks Ө/Ү. Filter fonts by **MN**, assign Noto Sans from the Mongolian pack, and re-apply the patch. |

## Manual build (without the helper)

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -PackageZip
dotnet test .\src\dotnet\AnyFontUnity.sln -c Release
dotnet run --project .\src\dotnet\AnyFontUnity.Cli -c Release -- translate-mn "New Game"
```
