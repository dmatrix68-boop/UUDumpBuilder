# UUDumpBuilder – Konzept

> Quellen: Sprachaufnahme „Aufzeichnung (2).m4a“ (12.12.2026, ca. 1:36 min, automatisch transkribiert),
> Beispielpaket `26300.10253_amd64_de-de_professional_a6bcbeb7_convert_virtual.zip`, uupdump.net, git.uupdump.net, uup.rg-adguard.net.
> Stellen, an denen das Transkript unklar war, sind mit **(?)** markiert.

## 0. Prioritäten (festgelegt am 12.12.2026)

1. **Volle Auswahl, was ins fertige ISO kommt** – mindestens alles, was der Assistent auf uupdump.net bietet (siehe 5.1), plus die Converter-Optionen.
2. **Moderne, optisch ansprechende Visualisierung des Builds** inklusive **Livelog**.
3. **ESD-Erzeugung mit wimlib** (nicht DISM).

Alles andere (Beschleunigung, ProfileKit, Fallback-Quelle) ist nachrangig.

## 1. Projekt

- **Arbeitstitel:** UUDumpBuilder
- **Name:** offen – alternative Namensvorschläge sind ausdrücklich erwünscht.
- **Zielplattform / Architektur:** Windows 10 und Windows 11 **(?)** *(im Transkript „Windows 3“, vermutlich Windows 11 gemeint)*; Builds für amd64 (arm64 optional).

## 2. Ausgangslage – heutiger Ablauf mit UUP dump

### 2.1 Bedienung
1. Auf **uupdump.net** wird über einen Assistenten Build, Sprache und Edition gewählt.
2. Man erhält eine **ZIP-Datei** mit Skripten (Beispiel: Build 26300.10253, amd64, de-de, Professional, „convert_virtual“).
3. Das Skript lädt Werkzeuge und **UUP-Pakete** und baut daraus das ISO.

### 2.2 Inhalt der ZIP (Beispielpaket)
| Datei | Zweck |
|---|---|
| `uup_download_windows.cmd` | Hauptskript: Admin-Rechte holen, Werkzeuge laden, Apps + UUP-Set laden, `convert-UUP.cmd` starten |
| `files\get_aria2.ps1` | lädt `aria2c.exe` von uupdump.net und prüft SHA-256 |
| `files\converter_windows` | aria2-Liste für `7zr.exe` und `uup-converter-wimlib-v128m.7z` (mit SHA-256) |
| `files\converter_multi` | Linux/macOS-Variante: `convert.sh` aus git.uupdump.net (festgelegter Commit) |
| `ConvertConfig.ini` | Optionen für den Converter (siehe 2.4) |
| `CustomAppsList.txt` | Auswahl der Store-Apps (nur wirksam mit `CustomList=1`, ab Build 22563) |
| `uup_download_linux.sh` / `_macos.sh`, `readme.unix.md` | Varianten für andere Systeme |

### 2.3 Tatsächlicher Ablauf des Skripts
1. Prüfung: Pfad ohne Leerzeichen, sonst Abbruch.
2. Selbst-Neustart mit Admin-Rechten (UAC).
3. `aria2c.exe` laden + Hash prüfen.
4. Converter (`7zr.exe`, `uup-converter-wimlib.7z`) laden und entpacken.
5. aria2-Skript für **Store-Apps** von `uupdump.net/get.php?...&edition=app&aria2=2` holen, Apps laden (`-j25`).
6. aria2-Skript für das **UUP-Set** holen, Pakete laden (`-x16 -s16 -j5`). Bei Fehler: Endlosschleife zurück zum Download.
7. `convert-UUP.cmd` (wimlib/DISM) erzeugt: install.wim → Updates integrieren → **virtuelle Editionen** → **WIM → ESD** → ISO.

### 2.4 Relevante Optionen in `ConvertConfig.ini`
| Option | Wert im Beispiel | Bedeutung / Zeitfaktor |
|---|---|---|
| `AddUpdates` | 1 | Updates integrieren – zeitintensiv |
| `ResetBase` | 0 | Komponenten bereinigen – sehr zeitintensiv, hier aus |
| `Cleanup` | 1 | Bereinigung des Images |
| `StartVirtual` | 1 | virtuelle Editionen erzeugen |
| `vAutoEditions` | ProfessionalWorkstation, ProfessionalEducation, Education, Enterprise, ServerRdsh, IoTEnterprise, IoTEnterpriseK | **7 zusätzliche Editionen** – jede kostet Zeit |
| `wim2esd` / `vwim2esd` | 1 / 1 | **WIM → ESD** (LZMS-Kompression) – einer der langsamsten Schritte |
| `vUseDism` | 1 | DISM statt wimlib für virtuelle Editionen |
| `SkipISO`, `SkipWinRE`, `SkipEdge`, `NetFx3`, `AddDrivers` | 0 | weitere Schalter für Inhalt/Umfang |

## 3. Ziel 1 – Beschleunigung des Build-Prozesses

Den gesamten Prozess analysieren: **Was kann beschleunigt werden?** Erkannte Ansatzpunkte:

| Ansatz | Erwarteter Effekt | Nachteil |
|---|---|---|
| **ESD-Export mit wimlib** (`wimlib-imagex export … --solid`, alle CPU-Kerne über `--threads`) statt DISM | ESD bleibt, Kompression nutzt alle Kerne | – (festgelegt, Priorität 3) |
| Wahlweise `wim2esd=0` (WIM behalten) | spart den ESD-Schritt komplett | ISO deutlich größer |
| Nur benötigte virtuelle Editionen erzeugen (`vAutoEditions` kürzen) | weniger Export-/Mount-Vorgänge | weniger Editionen im ISO |
| Apps- und UUP-Download **parallel** statt nacheinander | kürzere Download-Phase | – |
| aria2 `-j5` für das UUP-Set erhöhen | schnellere Downloads | höhere Last / Rate-Limit (HTTP 429) |
| **Cache**: aria2c, Converter, bereits geladene UUPs/Apps wiederverwenden (`-c` + gemeinsamer Ordner) | kein erneuter Download bei Wiederholung | Speicherplatz |
| Arbeitsverzeichnis auf schneller SSD / RAM-Disk | schnellere Image-Operationen | Speicherbedarf |
| wimlib mit mehreren Threads statt DISM (`vUseDism=0` prüfen) | ggf. schneller **(?)** | erst messen |
| Fehlerschleife beim Download begrenzen (Retry-Zähler) | kein endloses Hängen | – |

- Diese Optionen sollen in der Oberfläche **anklickbar** sein (ein-/ausschalten, mit Hinweis auf Zeit- und Größeneffekt).
- Erst **messen** (Zeit pro Schritt), dann optimieren.

## 4. Ziel 2 – Visualisierung (Priorität 2)

- Moderne, optisch ansprechende Oberfläche (dunkles/helles Design, klare Typografie, flüssige Animationen).
- **Livelog** neben der Schrittanzeige:
  - Ausgabe von aria2, wimlib und DISM in Echtzeit, zeilenweise gestreamt.
  - Farbig nach Schwere (Info / Warnung / Fehler), filterbar nach Schritt und Quelle, Suchfeld.
  - Automatisches Mitscrollen, pausierbar; Klick auf einen Schritt springt zu dessen Logabschnitt.
  - Log komplett als Datei speichern bzw. kopieren.
- Sehr gute grafische Oberfläche für den Build.
- Die **einzelnen Build-Schritte** aus 2.3 werden abgebildet (Status: wartend / läuft / fertig / Fehler).
- **Fortschrittsbalken** (grün, ggf. rund/kreisförmig **(?)**) mit **geschätzter Restzeit**, die herunterläuft.
  - Downloads: Fortschritt über aria2 (RPC-Schnittstelle oder Log) und Dateigrößen aus `get.php`.
  - Konvertierung: Fortschritt aus der Ausgabe von wimlib/DISM.
- Am Ende eine übersichtliche Zusammenfassung (Dauer je Schritt, Größe des ISO) – „richtig schön grafisch“.

## 5. Ziel 3 – Ergebnis-ISO gestalten (Priorität 1)

### 5.1 Auswahlkatalog (nach dem Vorbild von uupdump.net)

Die Auswahl läuft als geführter Assistent in vier Schritten; jeder Schritt bezieht seine Daten live über die JSON-API.

**Schritt 1 – Build wählen**
| Auswahl | Werte (Stand Website) | API |
|---|---|---|
| Release-Typ | Public Release, Release Preview, Beta, Experimental, Future Platforms | `fetchupd.php` (ring) |
| Produkt / Version | Windows 11: 26H2 Experimental, 26H2, 26H1, 25H2 Beta, 25H2, 24H2 Beta, 24H2, 23H2, 22H2, 21H2 · Windows Server: 24H2, 23H2, 22H2, 21H2 · Windows 10: 22H2, 21H2, 1809 · Future Platforms | `listid.php` (search) |
| Architektur | x64 (amd64), arm64 | `fetchupd.php` (arch) |
| Freie Suche | Build-Nummer oder Titel | `listid.php` (search) |

**Schritt 2 – Sprache** – Liste aus `listlangs.php`, z. B. Deutsch (de-de).

**Schritt 3 – Editionen**
- Basis-Editionen aus `listeditions.php`, z. B. Home, Home N, Pro, Pro N.
- **Zusätzliche (virtuelle) Editionen**, jeweils abhängig von einer Basis-Edition – das Tool zeigt die Abhängigkeit an und wählt die nötige Basis automatisch mit:

| Zusätzliche Edition | Benötigt |
|---|---|
| Home (eine Sprache) | Home |
| Pro für Workstations, Pro Education, Education, Enterprise, Enterprise Multisession, IoT Enterprise, IoT Enterprise-Abonnement | Pro |
| Pro N für Workstations, Pro Education N, Education N, Enterprise N | Pro N |

**Schritt 4 – Download-/Konvertierungsoptionen**
| Option | Website | ConvertConfig.ini |
|---|---|---|
| Vorgehensweise: nur UUP-Set laden / laden + ISO / laden + weitere Editionen + ISO | ✓ | `AutoStart`, `StartVirtual` |
| Updates einbeziehen | ✓ | `AddUpdates` |
| Komponentenbereinigung | ✓ | `ResetBase` |
| .NET Framework 3.5 integrieren | ✓ | `NetFx3` |
| Solid-Kompression (ESD) – **per wimlib** | ✓ | `wim2esd`, `vwim2esd` |
| Image aufteilen (SWM, für FAT32-Sticks) | – | `wim2swm`, `vwim2swm` |
| WinRE weglassen / LCU in WinRE | – | `SkipWinRE`, `LCUwinre` |
| Edge weglassen | – | `SkipEdge` |
| Store-Apps: weglassen / Umfang / eigene Liste (Checkliste aus `CustomAppsList.txt`) | – | `SkipApps`, `AppsLevel`, `StubAppsFull`, `CustomList` |
| Treiber integrieren (Ordner wählen) | – | `AddDrivers`, `Drv_Source` |
| Boot-Dateien aktualisieren | – | `UpdtBootFiles` |
| Kein ISO, nur Image | – | `SkipISO`, `vSkipISO` |
| Quell-Editionen nach Erzeugung löschen / behalten | – | `vDeleteSource`, `vPreserve` |
| Reihenfolge der Editionen im ISO | – | `vSortEditions` |

**Zusammenfassung vor dem Start** (wie auf der Website, aber erweitert):
- Build, Sprache, Editionen, Download-Größe (Summe der `size`-Werte aus `get.php`, im Beispiel ~11,57 GiB).
- Liste der enthaltenen Zusatz-Updates und Hinweis, dass sie die Build-Zeit deutlich verlängern.
- Dateiliste durchsuchen.
- **Vorschau des fertigen ISO**: Editionen in Reihenfolge, Apps, Optionen, geschätzte ISO-Größe und Build-Dauer.
- Auswahl als **Profil speichern/laden** (z. B. „Pro + Enterprise, ESD, ohne Edge“).

### 5.2 Weitere Anpassungen

- Vor dem Build festlegen bzw. ansehen, **wie das fertige ISO-Paket aussehen soll**: Editionen, Store-Apps (`CustomAppsList.txt`), Updates, WinRE, Edge, .NET 3.5, Treiber.
- Direkt **in das ISO eingreifen** können (Dateien/Anpassungen integrieren, z. B. über `AddDrivers` / `Drv_Source` oder eigene Schritte).
- **Win-ProfileKit einbinden**, damit Programmeinstellungen/Profile mit ins Image wandern.

## 6. Datenquellen & Basis

### 6.1 Primär: UUP dump
- **JSON-API** `https://api.uupdump.net/` (Repo `json-api`, MIT-Lizenz):
  - `listid.php` – bekannte Builds (title, build, arch, uuid)
  - `fetchupd.php` – neueste Builds direkt von Windows Update abfragen (arch, ring)
  - `listlangs.php` / `listeditions.php` – Sprachen bzw. Editionen zu einer ID
  - `get.php` – Dateiliste mit sha1, size, url, expire (Links laufen ab!)
  - Fehlercodes 400 / 429 (Rate-Limit) / 500
- **Converter**: Windows-Converter `uup-converter-wimlib` (von uupdump.net, per SHA-256 geprüft); `converter`-Repo (MIT) mit `convert.sh` als Referenz für die Schritte.
- Weitere Repos auf git.uupdump.net: `api`, `standalone` (Kommandozeilen-Version), `misc`, `contrib`, `lightuup`.
- Damit kann das Tool den Website-Assistenten **komplett ersetzen**: Build/Sprache/Edition in der eigenen Oberfläche wählen, ohne ZIP-Umweg.
- Optional: **Importer** **(?)** für bereits heruntergeladene UUP-dump-ZIPs (liest `ConvertConfig.ini`, `CustomAppsList.txt` und die `get.php`-Parameter aus dem Skript).

### 6.2 Fallback: uup.rg-adguard.net
- Web-Oberfläche (Cumulative Update / Final / Insider, Version, Sprache, Edition), RSS-Feed, aria2-Paket.
- **Keine dokumentierte API** gefunden, keine Nutzungsbedingungen sichtbar → als Fallback nur nach weiterer Prüfung (Unterseiten, Linkformat, Stabilität).

### 6.3 Recherche
- Auf **GitHub und allgemein** nach weiteren Tools als Basis suchen (UUP-Converter-GUIs, aria2-Frontends) und Lizenzen prüfen.
- Danach gemeinsam entscheiden, **wie wir das einbauen**.

## 6a. Technik (Vorschlag)

**Empfehlung: C# / .NET 9 + WPF mit der Bibliothek WPF-UI (Fluent-Design, Mica, Dark/Light).**

| Baustein | Wahl | Warum |
|---|---|---|
| Sprache / Laufzeit | C# / .NET 9 | DISM, wimlib und Prozesssteuerung sind unter .NET am einfachsten anzusprechen |
| Oberfläche | WPF + **WPF-UI** (Fluent, Mica, Windows-11-Look) | modern, ausgereift, ein einzelnes EXE möglich, gute Listen-Virtualisierung für das Livelog |
| ESD / WIM | **ManagedWimLib** (.NET-Wrapper für wimlib) | Export `--solid` mit allen Kernen **und Fortschritts-Callbacks** → exakte Balken statt Log-Parsing |
| DISM-Schritte | **ManagedDism** (Microsoft.Dism) | Update-Integration und Editionen mit Fortschritts-Callbacks |
| Downloads | aria2c über **JSON-RPC** | Fortschritt, Geschwindigkeit und Restzeit pro Datei live abfragbar |
| Datenquelle | eigener Client für `api.uupdump.net` | ersetzt den Website-Assistenten |
| Diagramme | LiveCharts2 | Download-Geschwindigkeit, CPU-Auslastung während der Kompression |
| Rechte | App startet mit Admin-Rechten (Manifest) | DISM und Image-Mounts brauchen sie ohnehin |

**Aufbau in zwei Schichten**
- `UUDumpBuilder.Core`: API-Client, Profilverwaltung, Build-Pipeline (Schritte als einzelne Bausteine mit Fortschritt + Logausgabe).
- `UUDumpBuilder.App`: Assistent (5.1), Build-Ansicht mit Schritten, Restzeit und Livelog (4).

**Vorgehen beim Converter in zwei Stufen**
1. Zunächst den bewährten `uup-converter-wimlib` aufrufen (`ConvertConfig.ini` aus der Auswahl erzeugen, Ausgabe live ins Log, Schritte aus der Ausgabe erkennen).
2. Danach einzelne Schritte schrittweise selbst übernehmen – zuerst den **ESD-Export über ManagedWimLib** (Priorität 3, genaueste Fortschrittsanzeige).

**Alternativen**
- **WinUI 3**: noch nativerer Windows-11-Look, aber aufwendigere Auslieferung und Einschränkungen bei Apps mit Admin-Rechten.
- **Tauri** (Rust + Web-Oberfläche): sehr freie Gestaltung, aber DISM/wimlib müssten über Rust bzw. Kommandozeile angebunden werden.

Lizenzen vor dem Start prüfen: wimlib/ManagedWimLib (LGPL), ManagedDism, WPF-UI (MIT), aria2 (GPL, nur als separates Programm aufgerufen).

## 7. Nächste Schritte (Vorschlag)

1. Beispielpaket einmal original durchlaufen lassen und **Zeit pro Schritt messen**.
2. JSON-API testen (listid → listlangs → listeditions → get).
3. Fallback rg-adguard genauer prüfen.
4. Technologie für die GUI festlegen.
5. Prototyp: Auswahl über API + Schrittanzeige + Fortschritt + Restzeit.
6. Optionen aus 3. anklickbar machen, ISO-Anpassung und ProfileKit-Integration ergänzen.
7. Namen festlegen.

## Entscheidungen

- ESD wird gebraucht und mit **wimlib** erzeugt.
- Welche Editionen ins ISO kommen, entscheidet der Nutzer pro Build in der Auswahl (5.1).

## Offene Fragen

- Ist mit „Windows 3“ tatsächlich Windows 11 gemeint – oder eine Architektur (x64 / ARM64)? *(Die Website-Auswahl deckt Windows 10, 11 und Server sowie x64/arm64 ab.)*
- Nutzt `uup-converter-wimlib` für den ESD-Export schon wimlib mit allen Kernen, oder muss das Tool diesen Schritt selbst übernehmen? → beim ersten Messlauf prüfen.
- Was genau ist mit „Importer“ gemeint – Import von UUP-dump-ZIPs?
- Soll rg-adguard automatisch einspringen oder nur manuell wählbar sein?
