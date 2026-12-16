<p align="center"><img src="src/UUDumpBuilder.App/Assets/app.png" width="128" alt="UUDumpBuilder logo"></p>

# UUDumpBuilder

**English** | [Deutsch](README.de.md)

Windows tool that builds Windows ISOs from UUP files – with full control over what goes into the ISO,
a modern build view with a live log, and ESD creation via wimlib.
The data source is the public API of [UUP dump](https://uupdump.net/) ([source code](https://git.uupdump.net/uup-dump)).
The user interface is available in English and German.

Details and planning (German): [KONZEPT.md](KONZEPT.md)

## Download

Ready-made packages under [Releases](https://github.com/dmatrix68-boop/UUDumpBuilder/releases):

| File | Contents |
|---|---|
| `UUDumpBuilder-<Version>-win-x64.zip` | **Recommended.** Self-contained – no .NET installation required. |
| `UUDumpBuilder-<Version>-win-x64-light.zip` | Much smaller, uses the installed .NET 10 Desktop Runtime. |
| `SHA256SUMS.txt` | Checksums |

Unzip, start `UUDumpBuilder.exe` – no installation. The program asks for administrator rights.

## Language

UUDumpBuilder starts in the Windows display language: German for a German display language, English otherwise.
You can switch at the bottom of the navigation (globe); the choice is saved in `%LOCALAPPDATA%\UUDumpBuilder\settings.json`
and takes effect after a restart, which the app offers right away – the current selection is kept.
Admin restart and builds in Windows Sandbox keep the language (start argument `--lang de|en`).

## Color scheme

Above the language, also at the bottom of the navigation, you can choose the color scheme: **System default** (follows the
Windows setting, including later changes), **Light** or **Dark**. The change applies immediately and is saved in
`settings.json` as well. The live log keeps its dark console look in every scheme.

## Screenshots

The screenshots show the German user interface.

**Selection** – architecture, latest build of a channel or all builds of a version (here 26H2 Experimental → 26340), then language, editions and options:

![Selection wizard](docs/screenshots/auswahl.png)

**Build** – steps with their own progress, overall progress, remaining time, speed and a colored live log (here the demo run):

![Build view with live log](docs/screenshots/build-livelog.png)

**About** – version, links, licenses and contributors:

| About | Licenses |
|---|---|
| ![About](docs/screenshots/ueber.png) | ![Licenses](docs/screenshots/lizenzen.png) |

## Status

| Area | Status |
|---|---|
| Selection wizard (build, language, editions, additional editions, options) | ✅ connected to the live API |
| Generate ConvertConfig.ini from the selection | ✅ |
| Build view: steps with converter phases, overall progress, elapsed time, live log (filter, debug, auto-scroll, copy, save) | ✅ |
| Download via aria2 (JSON-RPC, progress per file, SHA-1 check, resume/cache, cancel) | ✅ tested with a real set (8.32 GiB, ~50 MiB/s) |
| Download tools (aria2c, 7zr, uup-converter-wimlib) and verify them via SHA-256 | ✅ aria2c tested |
| Automatic retry on UUP dump API rate limits | ✅ |
| Start build from the selection, optionally "Download only" | ✅ download only tested |
| ESD export via wimlib (ManagedWimLib, all cores, exact progress) | ✅ code, not yet tested with a real image |
| Prepare and run the converter (uup-converter-wimlib) with live output, system DISM instead of ADK | ✅ |
| Admin restart keeping the selection | ✅ |
| Build in Windows Sandbox (local sandbox disk, ISO is copied to the working folder) | ✅ code, not yet tested via the button |
| Hint about Defender real-time protection with a command for a folder exclusion | ✅ |
| Remember window position, size and maximized state (%LOCALAPPDATA%\UUDumpBuilder\window.json) | ✅ |
| About page (about, licenses, contributors) as in Win-ProfileKit | ✅ |
| Bilingual user interface and live log (German/English), switch in the navigation | ✅ |
| Complete build up to the ISO | ✅ 29716.1013 Pro for Workstations in Windows Sandbox (conversion 20 min) |

## Structure

```
src/UUDumpBuilder.Core    API client, configuration, editions, build pipeline, wimlib export
src/UUDumpBuilder.App     WPF user interface (WPF-UI, Fluent/Mica), MVVM with CommunityToolkit.Mvvm
tests/UUDumpBuilder.Core.Tests
```

## Build and run

Requirements: .NET 10 SDK, Windows 10/11.

```powershell
dotnet build UUDumpBuilder.slnx
dotnet test UUDumpBuilder.slnx
dotnet run --project src/UUDumpBuilder.App
```

Build the release packages locally as on GitHub (version from the latest Git tag `vX.Y.Z`, output in the `dist` folder in the repository root, ignored by Git). CI builds the same packages on every push and pull request and attaches `dist` to the run as the artifact `UUDumpBuilder-dist`:

```powershell
pwsh tools\build-release.ps1 -SkipGuiTest
```

A release is created by pushing a tag `vX.Y.Z` (workflow `.github/workflows/release.yml`, template: Win-ProfileKit).

Texts of the user interface and the live log are in `src/UUDumpBuilder.Core/Text/Localizer.cs` (program) and
`LocalizerUi.cs` (user interface), used in XAML via `{l:Loc Key=…}`. A test checks that every key exists in both languages
and that every key in use is defined. `README.md` (English) and `README.de.md` (German) have the same structure and
content; always update both in the same commit.

Debug builds start without administrator rights – selection, demo run and "Download only" work that way.
To convert to ISO, start the app as administrator (release builds request this automatically).

The working folder (default `C:\UUDumpBuilder\<Build>_<Arch>_<Language>`) must not contain spaces. A base folder you
chose yourself (e.g. `N:\Builds`) is kept when you switch builds; only the build subfolder is appended.

### Build in Windows Sandbox

"Build in Windows Sandbox" (requires the Windows feature "Windows Sandbox") writes `UUDumpBuilder-Sandbox.wsb`
and `sandbox-state.json` to the working folder and starts the sandbox (default 25000 MB RAM, enough for
ESD compression). The program folder and the host's .NET installation are mapped read-only, the working folder
as `C:\UUDumpBuilder\Ausgabe`. Inside the sandbox UUDumpBuilder starts automatically, builds on the local sandbox
disk under `C:\UUDumpBuilder\Build` – usually much faster without the host's Defender scanning – and at the end
copies only the ISO back to the working folder.
Tools are stored in `%LOCALAPPDATA%\UUDumpBuilder\tools`.

Online test against the real UUP dump and aria2 (downloads three small files):

```powershell
$env:UUDB_ONLINE = "1"; dotnet test UUDumpBuilder.slnx --filter "FullyQualifiedName~OnlineTests"
```

## License

Apache-2.0, see [LICENSE](LICENSE). Libraries used: wimlib/ManagedWimLib (LGPL), Microsoft.Dism (MIT),
WPF-UI (MIT), CommunityToolkit.Mvvm (MIT). aria2 (GPL) is only run as a separate program.
