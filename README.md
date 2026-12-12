# UUDumpBuilder

Windows-Tool, das Windows-ISOs aus UUP-Dateien baut – mit voller Auswahl, was ins ISO kommt,
einer modernen Build-Ansicht mit Livelog und ESD-Erzeugung per wimlib.
Datenquelle ist die öffentliche API von [UUP dump](https://uupdump.net/) ([Quellcode](https://git.uupdump.net/uup-dump)).

Details und Planung: [KONZEPT.md](KONZEPT.md)

## Screenshots

**Auswahl** – Build, Sprache, Editionen und Optionen direkt über die UUP-dump-API:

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
| Build-Ansicht: Schritte, Gesamtfortschritt, Restzeit, Livelog (Filter, Debug, Mitscrollen, Kopieren, Speichern) | ✅ (Demo-Lauf) |
| ESD-Export per wimlib (ManagedWimLib, alle Kerne, exakter Fortschritt) | ✅ Code, noch nicht mit echtem Image getestet |
| Converter-Aufruf (uup-converter-wimlib) mit Live-Ausgabe | ✅ Code, noch nicht getestet |
| Fensterposition, -größe und Maximiert-Zustand merken (%LOCALAPPDATA%\UUDumpBuilder\window.json) | ✅ |
| Über-Seite (Über, Lizenzen, Mitwirkende) wie in Win-ProfileKit | ✅ |
| Download per aria2 (JSON-RPC) | ⏳ offen |
| Echter Build-Start aus der Auswahl | ⏳ offen (nach Download-Schritt) |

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

Debug-Builds starten ohne Administratorrechte. Release-Builds fordern sie an, weil DISM und Image-Mounts sie brauchen.

## Lizenz

Apache-2.0, siehe [LICENSE](LICENSE). Eingesetzte Bibliotheken: wimlib/ManagedWimLib (LGPL), Microsoft.Dism (MIT),
WPF-UI (MIT), CommunityToolkit.Mvvm (MIT). aria2 (GPL) wird nur als separates Programm aufgerufen.
