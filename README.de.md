<p align="center"><img src="src/UUDumpBuilder.App/Assets/app.png" width="128" alt="UUDumpBuilder-Logo"></p>

# UUDumpBuilder

[English](README.md) | **Deutsch**

Windows-Tool, das Windows-ISOs aus UUP-Dateien baut – mit voller Auswahl, was ins ISO kommt,
einer modernen Build-Ansicht mit Livelog und ESD-Erzeugung per wimlib.
Datenquelle ist die öffentliche API von [UUP dump](https://uupdump.net/) ([Quellcode](https://git.uupdump.net/uup-dump)).
Die Oberfläche gibt es auf Deutsch und Englisch.

Details und Planung: [KONZEPT.md](KONZEPT.md)

## Download

Fertige Pakete unter [Releases](https://github.com/dmatrix68-boop/UUDumpBuilder/releases):

| Datei | Inhalt |
|---|---|
| `UUDumpBuilder-<Version>-win-x64.zip` | **Empfohlen.** Self-contained – keine .NET-Installation nötig. |
| `UUDumpBuilder-<Version>-win-x64-light.zip` | Deutlich kleiner, nutzt die installierte .NET 10 Desktop Runtime. |
| `SHA256SUMS.txt` | Prüfsummen |

ZIP entpacken, `UUDumpBuilder.exe` starten – keine Installation. Das Programm fordert Administratorrechte an.

## Sprache

UUDumpBuilder startet in der Sprache von Windows: Deutsch bei deutscher Anzeigesprache, sonst Englisch.
Umschalten lässt sich unten in der Navigation (Weltkugel); die Wahl wird in `%LOCALAPPDATA%\UUDumpBuilder\settings.json`
gespeichert und gilt nach einem Neustart, den die App direkt anbietet – die aktuelle Auswahl bleibt erhalten.
Admin-Neustart und Build in der Windows-Sandbox übernehmen die Sprache (Startargument `--lang de|en`).

## Farbschema

Über der Sprache, ebenfalls unten in der Navigation, lässt sich das Farbschema wählen: **Systemstandard** (folgt der
Windows-Einstellung, auch bei späteren Wechseln), **Hell** oder **Dunkel**. Der Wechsel gilt sofort und wird ebenfalls
in `settings.json` gespeichert. Der Livelog behält in jedem Schema seine dunkle Konsolen-Optik.

## Screenshots

Die Screenshots zeigen die deutsche Oberfläche.

**Auswahl** – Architektur, neuester Build eines Kanals oder alle Builds einer Version (hier 26H2 Experimental → 26340), dann Sprache, Editionen und Optionen:

![Auswahl-Assistent](docs/screenshots/auswahl.png)

**Build** – Schritte mit eigenem Fortschritt, Gesamtfortschritt, Restzeit, Geschwindigkeit und farbiges Livelog (hier der Demo-Lauf):

![Build-Ansicht mit Livelog](docs/screenshots/build-livelog.png)

**Über** – Version, Links, Lizenzen und Mitwirkende:

| Über | Lizenzen |
|---|---|
| ![Über](docs/screenshots/ueber.png) | ![Lizenzen](docs/screenshots/lizenzen.png) |

## Stand

| Bereich | Status |
|---|---|
| Auswahl-Assistent (Build, Sprache, Editionen, Zusatz-Editionen, Optionen) | ✅ an die Live-API angebunden |
| ConvertConfig.ini aus der Auswahl erzeugen | ✅ |
| Build-Ansicht: Schritte mit Converter-Phasen, Gesamtfortschritt, Laufzeit, Livelog (Filter, Debug, Mitscrollen, Kopieren, Speichern) | ✅ |
| Download per aria2 (JSON-RPC, Fortschritt je Datei, SHA-1-Prüfung, Fortsetzen/Cache, Abbrechen) | ✅ getestet mit echtem Set (8,32 GiB, ~50 MiB/s) |
| Werkzeuge (aria2c, 7zr, uup-converter-wimlib) laden und per SHA-256 prüfen | ✅ aria2c getestet |
| Automatische Wiederholung bei Rate-Limit der UUP-dump-API | ✅ |
| Build starten aus der Auswahl, wahlweise „Nur herunterladen“ | ✅ Nur-Download getestet |
| ESD-Export per wimlib (ManagedWimLib, alle Kerne, exakter Fortschritt) | ✅ Code, noch nicht mit echtem Image getestet |
| Converter bereitstellen und aufrufen (uup-converter-wimlib) mit Live-Ausgabe, System-DISM statt ADK | ✅ |
| Admin-Neustart mit Übernahme der Auswahl | ✅ |
| Build in der Windows-Sandbox (lokale Sandbox-Platte, ISO wird in den Arbeitsordner kopiert) | ✅ Code, noch nicht per Knopf getestet |
| Hinweis auf Defender-Echtzeitschutz mit Befehl für eine Ordner-Ausnahme | ✅ |
| Fensterposition, -größe und Maximiert-Zustand merken (%LOCALAPPDATA%\UUDumpBuilder\window.json) | ✅ |
| Über-Seite (Über, Lizenzen, Mitwirkende) wie in Win-ProfileKit | ✅ |
| Oberfläche und Livelog zweisprachig (Deutsch/Englisch), Umschalter in der Navigation | ✅ |
| Kompletter Build bis zum ISO | ✅ 29716.1013 Pro for Workstations in der Windows-Sandbox (Konvertierung 20 min) |

## Aufbau

```
src/UUDumpBuilder.Core    API-Client, Konfiguration, Editionen, Build-Pipeline, wimlib-Export
src/UUDumpBuilder.App     WPF-Oberfläche (WPF-UI, Fluent/Mica), MVVM mit CommunityToolkit.Mvvm
tests/UUDumpBuilder.Core.Tests
```

## Bauen und starten

Voraussetzung: .NET 10 SDK, Windows 10/11.

```powershell
dotnet build UUDumpBuilder.slnx
dotnet test UUDumpBuilder.slnx
dotnet run --project src/UUDumpBuilder.App
```

Release-Pakete wie auf GitHub lokal bauen (Version aus dem letzten Git-Tag `vX.Y.Z`, Ergebnis im Ordner `dist` im Repo-Root, von Git ignoriert). Die CI baut dieselben Pakete bei jedem Push und Pull Request und hängt `dist` als Artefakt `UUDumpBuilder-dist` an den Lauf:

```powershell
pwsh tools\build-release.ps1 -SkipGuiTest
```

Ein Release entsteht durch das Pushen eines Tags `vX.Y.Z` (Workflow `.github/workflows/release.yml`, Vorlage: Win-ProfileKit).

Texte der Oberfläche und des Livelogs stehen in `src/UUDumpBuilder.Core/Text/Localizer.cs` (Programm) und
`LocalizerUi.cs` (Oberfläche), in XAML über `{l:Loc Key=…}`. Ein Test prüft, dass jeder Schlüssel in beiden Sprachen
existiert und jeder verwendete Schlüssel bekannt ist. `README.md` (Englisch) und `README.de.md` (Deutsch) haben denselben
Aufbau und Inhalt; Änderungen immer im selben Commit in beiden nachziehen.

Debug-Builds starten ohne Administratorrechte – damit funktionieren Auswahl, Demo-Lauf und „Nur herunterladen“.
Für die Konvertierung zum ISO die App als Administrator starten (Release-Builds fordern das automatisch an).

Der Arbeitsordner (Standard `C:\UUDumpBuilder\<Build>_<Arch>_<Sprache>`) darf keine Leerzeichen enthalten. Ein selbst
gewählter Basisordner (z. B. `N:\Builds`) bleibt beim Wechsel des Builds erhalten; nur der Build-Unterordner wird angehängt.

### Build in der Windows-Sandbox

„In Windows-Sandbox bauen“ (braucht das Windows-Feature „Windows-Sandbox“) schreibt `UUDumpBuilder-Sandbox.wsb`
und `sandbox-state.json` in den Arbeitsordner und startet die Sandbox (Standard 25000 MB RAM, genug für die
ESD-Kompression). Eingebunden werden der Programmordner und die .NET-Installation des Hosts (schreibgeschützt)
sowie der Arbeitsordner als `C:\UUDumpBuilder\Ausgabe`. In der Sandbox startet UUDumpBuilder automatisch, baut
auf der lokalen Sandbox-Platte unter `C:\UUDumpBuilder\Build` – ohne die Defender-Prüfung des Hosts meist deutlich
schneller – und kopiert am Ende nur das ISO in den Arbeitsordner zurück.
Werkzeuge landen in `%LOCALAPPDATA%\UUDumpBuilder\tools`.

Online-Test gegen das echte UUP dump und aria2 (lädt drei kleine Dateien):

```powershell
$env:UUDB_ONLINE = "1"; dotnet test UUDumpBuilder.slnx --filter "FullyQualifiedName~OnlineTests"
```

## Lizenz

Apache-2.0, siehe [LICENSE](LICENSE). Eingesetzte Bibliotheken: wimlib/ManagedWimLib (LGPL), Microsoft.Dism (MIT),
WPF-UI (MIT), CommunityToolkit.Mvvm (MIT). aria2 (GPL) wird nur als separates Programm aufgerufen.
