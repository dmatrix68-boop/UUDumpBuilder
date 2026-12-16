# Projekt-Notizen für Claude

## Zusammenarbeit

- **Anrede: Du.** Wir duzen uns – auch in Antworten, Rückfragen und Zusammenfassungen.
- Antworten auf Deutsch, sofern nicht anders gewünscht.
- **README in zwei Sprachen, immer synchron:** `README.md` (Englisch, Standard) und `README.de.md`
  (Deutsch) haben denselben Aufbau und Inhalt. Jede Änderung an einer der beiden im selben Commit
  auch in der anderen nachziehen.

## Projekt

UUDumpBuilder baut Windows-ISOs aus UUP-Dateien (Datenquelle: API von UUP dump). WPF-Oberfläche,
Build-Pipeline mit aria2, uup-converter-wimlib und wimlib. Verwandte Repos: `dmatrix68-boop/Win-ProfileKit`
(Vorlage für Lokalisierung, Release und Über-Seite), `dmatrix68-boop/OEM-script-gen`. Planung: `KONZEPT.md`.

## Zweisprachigkeit (Deutsch/Englisch)

- **Alle Texte für Benutzer zweisprachig** über `Localizer` (`src/UUDumpBuilder.Core/Text`):
  Programm und Livelog in `Localizer.cs`, Oberfläche (Schlüssel `ui-…`) in `LocalizerUi.cs`.
  Im Code `Localizer.T("schluessel", args…)`, in XAML `{l:Loc Key=ui-…}`. Keine deutschen oder englischen
  Texte direkt in XAML oder ViewModels.
- Neuer Text: Schlüssel in **beiden** Tabellen (De und En) mit denselben Platzhaltern anlegen. Die Tests in
  `LocalizationTests.cs` prüfen gleiche Schlüssel, gleiche Platzhalter und dass jeder verwendete Schlüssel existiert.
- Sprache: Startargument `--lang de|en`, sonst `%LOCALAPPDATA%\UUDumpBuilder\settings.json`, sonst Windows-Anzeigesprache.
  Ein Wechsel gilt nach einem Neustart (Auswahl wird übernommen); Admin-Neustart und Sandbox geben `--lang` weiter.
- Die übrigen Tests prüfen deutsche Texte; die Testassembly stellt dafür beim Laden auf Deutsch um
  (`TestLanguage.UseGerman`) und läuft nicht parallel.

## Bauen und testen

Ziel ist .NET 10 (`net10.0-windows`). Maßgeblich ist die CI auf `windows-latest` (`.github/workflows/build.yml`).

```powershell
dotnet build UUDumpBuilder.slnx
dotnet test tests/UUDumpBuilder.Core.Tests
```

Im Linux-Container gibt es nur das .NET-8-SDK aus den Ubuntu-Paketen. Core und Tests lassen sich in einer Kopie
mit `net8.0-windows`, `EnableWindowsTargeting=true`, `System.Management` 8.0.0 und Ersatz für die .NET-9/10-APIs
(`Lock`, `Convert.ToHexStringLower`) bauen; die Tests mit Windows-Pfaden (`SandboxTests`) scheitern dort erwartungsgemäß.
Die WPF-Oberfläche baut nur unter Windows.

Die Version steht nirgends fest im Code: Ohne `-p:Version` liest `Directory.Build.targets` den letzten Git-Tag `vX.Y.Z`.
Ein neues Release ist ein neuer Tag. Release-Pakete baut `tools/build-release.ps1` nach `dist\` im Repo-Root
(von Git ignoriert) – lokal, im CI-Job `dist` (Artefakt `UUDumpBuilder-dist`) und in `release.yml`.
