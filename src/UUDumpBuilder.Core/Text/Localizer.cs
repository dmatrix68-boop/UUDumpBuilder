using System.Globalization;

namespace UUDumpBuilder.Core.Text;

/// <summary>
/// Zweisprachige Texte (Deutsch/Englisch) für Programm und Oberfläche. Standard ist die UI-Sprache des Systems:
/// Deutsch für „de-*“, sonst Englisch. Fehlt ein Schlüssel in der gewählten Sprache, gilt der englische Text,
/// fehlt er ganz, der Schlüssel selbst. Texte der Oberfläche stehen in <c>LocalizerUi.cs</c>.
/// Vorlage: Win-ProfileKit.
/// </summary>
public static partial class Localizer
{
    public const string German = "de";
    public const string English = "en";

    /// <summary>Aktuelle Sprache: „de“ oder „en“.</summary>
    public static string Language { get; private set; } = Normalize(CultureInfo.CurrentUICulture.Name) ?? English;

    public static bool IsGerman => Language == German;

    /// <summary>Setzt die Sprache („de“, „de-DE“, „en“ …). Leere oder unbekannte Werte ändern nichts.</summary>
    public static void SetLanguage(string? language)
    {
        if (Normalize(language) is { } lang)
        {
            Language = lang;
        }
    }

    /// <summary>„de“ für deutsche Kulturen, „en“ für englische, sonst null.</summary>
    public static string? Normalize(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        var l = language.Trim();
        if (l.StartsWith(German, StringComparison.OrdinalIgnoreCase))
        {
            return German;
        }

        return l.StartsWith(English, StringComparison.OrdinalIgnoreCase) ? English : null;
    }

    static Localizer()
    {
        // Texte der Oberfläche (LocalizerUi.cs) in dieselben Tabellen übernehmen.
        foreach (var (k, v) in UiDe)
        {
            De[k] = v;
        }

        foreach (var (k, v) in UiEn)
        {
            En[k] = v;
        }
    }

    /// <summary>Text in der aktuellen Sprache; mit Argumenten wie <see cref="string.Format(IFormatProvider, string, object[])"/>.</summary>
    public static string T(string key, params object?[] args) => Get(Language, key, args);

    /// <summary>Text in einer bestimmten Sprache (für Tests, ohne die globale Sprache zu ändern).</summary>
    public static string Get(string language, string key, params object?[] args)
    {
        var table = Normalize(language) == German ? De : En;
        var text = table.TryGetValue(key, out var t) ? t : En.TryGetValue(key, out var e) ? e : key;
        return args.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, args);
    }

    /// <summary>Alle Schlüssel müssen in beiden Sprachen vorhanden sein (von Tests geprüft).</summary>
    public static IReadOnlyDictionary<string, string> GermanTexts => De;

    public static IReadOnlyDictionary<string, string> EnglishTexts => En;

    // ── Programm: Build-Schritte, Livelog, Fehlermeldungen ─────────────────────────────────────────

    private static readonly Dictionary<string, string> De = new()
    {
        // UUP-dump-API
        ["api-rate-limit-retry"] = "{0}: Rate-Limit, neuer Versuch in {1:N0} s ({2}/{3})",
        ["api-invalid-response"] = "Ungültige Antwort von {0} (HTTP {1}).",
        ["api-rate-limit-hint"] = " (Rate-Limit, bitte kurz warten)",

        // Schritte
        ["step-files"] = "Dateiliste von UUP dump holen",
        ["step-download"] = "UUP-Set herunterladen (aria2)",
        ["step-converter"] = "Converter bereitstellen",
        ["step-config"] = "Konfiguration schreiben",
        ["step-convert"] = "UUP → ISO konvertieren",
        ["step-copyiso"] = "ISO in den Ausgabeordner kopieren",
        ["pipeline-canceled"] = "Abgebrochen: {0}",

        // Arbeitsordner
        ["workdir-empty"] = "Bitte einen Arbeitsordner angeben.",
        ["workdir-spaces"] = "Der Arbeitsordner darf keine Leerzeichen enthalten (Einschränkung des Converters).",
        ["workdir-relative"] = "Bitte einen vollständigen Pfad angeben, z. B. C:\\UUDumpBuilder.",

        // Dateiliste
        ["files-main"] = "Hauptpaket …",
        ["files-summary"] = "{0}: {1} Dateien, {2:N2} GiB",
        ["files-apps-progress"] = "Store-Apps …",
        ["files-apps"] = "Store-Apps: {0} Dateien, {1:N2} GiB",
        ["files-no-apps"] = "Keine separaten Store-Apps: {0}",
        ["files-none"] = "Die API hat keine Dateien geliefert.",
        ["files-expiring"] = "{0} Links laufen in weniger als 30 Minuten ab.",
        ["files-count"] = "{0} Dateien, {1:N2} GiB",

        // Download
        ["download-no-list"] = "Keine Dateiliste vorhanden.",
        ["download-prepare"] = "aria2 vorbereiten …",
        ["aria2-start"] = "{0} Dateien, {1:N2} GiB → {2} (je {3} parallel, {4} Verbindungen)",
        ["aria2-exited"] = "aria2 wurde unerwartet beendet (Code {0}).",
        ["aria2-unknown-error"] = "unbekannter Fehler",
        ["aria2-progress"] = "{0}/{1} Dateien · {2:N2} / {3:N2} GiB",
        ["aria2-failed"] = "{0} Datei(en) konnten nicht geladen werden, z. B. {1}",
        ["aria2-empty-response"] = "aria2 {0}: leere Antwort",
        ["aria2-start-failed"] = "aria2 konnte nicht gestartet werden (Code {0}).",
        ["aria2-rpc-timeout"] = "aria2 hat den RPC-Server nicht gestartet.",

        // Werkzeuge
        ["tool-present"] = "{0} vorhanden, SHA-256 geprüft",
        ["tool-loading"] = "Lade {0} …",
        ["tool-hash-mismatch"] = "{0}: SHA-256 stimmt nicht – Datei wurde verworfen.",
        ["tool-loaded"] = "{0} geladen und geprüft",
        ["converter-extract-failed"] = "Entpacken des Converters fehlgeschlagen (Code {0}).",
        ["converter-needs-admin"] = "Für die Konvertierung sind Administratorrechte nötig. Bitte UUDumpBuilder als Administrator starten – die Downloads bleiben erhalten.",

        // Konvertierung
        ["convert-script-missing"] = "convert-UUP.cmd fehlt im Arbeitsverzeichnis (Converter noch nicht entpackt).",
        ["convert-lcu-winre-unsupported"] = "„LCU auch in WinRE“ wird ab Build {0} vom Converter nicht unterstützt – WinRE erhält nur das SafeOS-Update, das LCU nur boot.wim.",
        ["dism-system-noadk"] = "DISM: System {0} (kein Windows ADK installiert)",
        ["dism-adk"] = "DISM: Windows ADK {0} (System-DISM {1} abgewählt)",
        ["dism-system"] = "DISM: System {0} (Windows ADK {1} wird nicht verwendet)",
        ["dism-patch-failed"] = "DISM: Stelle für die ADK-Erkennung in convert-UUP.cmd nicht gefunden – der Converter nimmt die ADK-DISM {0}.",
        ["convert-phases-done"] = "{0} Phasen",
        ["convert-running"] = "läuft …",
        ["convert-starting"] = "startet …",
        ["convert-exit-code"] = "convert-UUP.cmd endete mit Code {0}.",

        // ESD / ISO
        ["wimlib-missing"] = "libwim-15.dll nicht gefunden.",
        ["wimlib-compress"] = "Komprimiere: {0} %",
        ["wimlib-done"] = "ESD geschrieben: {0:N0} MiB",
        ["copyiso-none"] = "Im Arbeitsordner {0} wurde kein ISO gefunden.",
        ["copyiso-done"] = "ISO liegt im Ausgabeordner{0}. Die Sandbox kann jetzt geschlossen werden.",

        // Demo-Lauf
        ["demo-retry"] = "WARN: Verbindung zurückgesetzt, neuer Versuch (1/5)",
        ["demo-download-done"] = "Download abgeschlossen, SHA-1 geprüft",

        // Phasen des Converters ($1, $2: Teile der Converter-Meldung)
        ["phase-detect-editions"] = "UUP-Editionen erkennen",
        ["phase-check-info"] = "UUP-Informationen prüfen",
        ["phase-prepare-ref"] = "Referenz-ESDs vorbereiten",
        ["phase-backup-ref"] = "Referenz-ESDs sichern",
        ["phase-create-msu"] = "Kumulatives Update (MSU) erstellen",
        ["phase-setup-layout"] = "Setup-Medienstruktur erstellen",
        ["phase-create-winre"] = "WinRE (winre.wim) erstellen",
        ["phase-add-winre"] = "WinRE in $1 einfügen",
        ["phase-create-edition"] = "Edition erzeugen: $1",
        ["phase-create-iso"] = "ISO erstellen",
        ["phase-create"] = "$1 erstellen",
        ["phase-rebuild"] = "$1 neu aufbauen",
        ["phase-update-registry"] = "Registrierung von $1 aktualisieren",
        ["phase-update-1"] = "$1 aktualisieren (1 Image)",
        ["phase-update-n"] = "$1 aktualisieren ($2 Images)",
        ["phase-servicing-index"] = "Image-Index $1 bearbeiten",
        ["phase-remount"] = "Image erneut einbinden",
        ["phase-defender"] = "Defender-Update integrieren",
        ["phase-lcu-for"] = "Kumulatives Update für $1 integrieren",
        ["phase-lcu"] = "Kumulatives Update integrieren: $1",
        ["phase-edge"] = "Microsoft Edge integrieren",
        ["phase-apps"] = "Store-Apps integrieren",
        ["phase-updates"] = "Updates integrieren",
        ["phase-updates-cleanup"] = "Updates integrieren (inkl. DISM-Bereinigung)",
        ["phase-drivers"] = "Treiber integrieren",
        ["phase-setup-du"] = "Setup-Updates integrieren",
        ["phase-iso-updates"] = "Update-Dateien ins ISO übernehmen",
        ["phase-lcu-version"] = "Version des kumulativen Updates prüfen",
        ["phase-dism-cleanup"] = "DISM-Bereinigung",
        ["phase-netfx3"] = ".NET Framework 3.5 integrieren",
        ["phase-apps-compdb"] = "App-Katalog auswerten",
        ["phase-delete-source"] = "Quell-Editionen entfernen",
        ["phase-remove-temp"] = "Temporäre Dateien entfernen",
        ["phase-sort-editions"] = "Editionen sortieren",
        ["phase-convert-esd"] = "$1 → $2 (ESD-Kompression)",
        ["phase-split"] = "$1 aufteilen ($2)",
        ["phase-mount"] = "Image einbinden (Mount)",
        ["phase-unmount"] = "Image aushängen (Unmount)",
        ["phase-save"] = "Image speichern",
        ["phase-apply"] = "Image anwenden",
        ["phase-export"] = "Image exportieren",
        ["phase-capture"] = "Image erfassen",
        ["phase-install-wim-create"] = "install.wim erstellen",
        ["phase-install-wim-add-winre"] = "WinRE in install.wim einfügen",
        ["phase-install-wim-update"] = "install.wim aktualisieren",
        ["phase-install-wim-rebuild"] = "install.wim neu aufbauen",
        ["phase-boot-wim"] = "boot.wim erstellen",
        ["phase-virtual-editions"] = "Zusätzliche Editionen erzeugen ({0})",
        ["phase-virtual-editions-prefix"] = "Edition erzeugen",
        ["phase-install-esd"] = "install.wim → install.esd (ESD-Kompression)",
        ["phase-install-wim-split"] = "install.wim aufteilen",

        // Zusätzliche (virtuelle) Editionen, Namen wie auf uupdump.net
        ["edition-CoreSingleLanguage"] = "Windows Home (eine Sprache)",
        ["edition-ProfessionalWorkstation"] = "Windows Pro für Workstations",
        ["edition-ProfessionalEducation"] = "Windows Pro Education",
        ["edition-Education"] = "Windows im Bildungsbereich",
        ["edition-Enterprise"] = "Windows Enterprise",
        ["edition-ServerRdsh"] = "Windows Enterprise – Multisession / Virtuelle Desktops",
        ["edition-IoTEnterprise"] = "Windows IoT Enterprise",
        ["edition-IoTEnterpriseK"] = "Windows IoT Enterprise-Abonnement",
        ["edition-ProfessionalWorkstationN"] = "Windows Pro N für Workstations",
        ["edition-ProfessionalEducationN"] = "Windows Pro Education N",
        ["edition-EducationN"] = "Windows Education N",
        ["edition-EnterpriseN"] = "Windows Enterprise N",
    };

    private static readonly Dictionary<string, string> En = new()
    {
        // UUP dump API
        ["api-rate-limit-retry"] = "{0}: rate limit, retrying in {1:N0} s ({2}/{3})",
        ["api-invalid-response"] = "Invalid response from {0} (HTTP {1}).",
        ["api-rate-limit-hint"] = " (rate limit, please wait a moment)",

        // Steps
        ["step-files"] = "Get file list from UUP dump",
        ["step-download"] = "Download UUP set (aria2)",
        ["step-converter"] = "Prepare converter",
        ["step-config"] = "Write configuration",
        ["step-convert"] = "Convert UUP → ISO",
        ["step-copyiso"] = "Copy ISO to the output folder",
        ["pipeline-canceled"] = "Canceled: {0}",

        // Working folder
        ["workdir-empty"] = "Please enter a working folder.",
        ["workdir-spaces"] = "The working folder must not contain spaces (converter limitation).",
        ["workdir-relative"] = "Please enter a full path, e.g. C:\\UUDumpBuilder.",

        // File list
        ["files-main"] = "Main package …",
        ["files-summary"] = "{0}: {1} files, {2:N2} GiB",
        ["files-apps-progress"] = "Store apps …",
        ["files-apps"] = "Store apps: {0} files, {1:N2} GiB",
        ["files-no-apps"] = "No separate Store apps: {0}",
        ["files-none"] = "The API returned no files.",
        ["files-expiring"] = "{0} links expire in less than 30 minutes.",
        ["files-count"] = "{0} files, {1:N2} GiB",

        // Download
        ["download-no-list"] = "No file list available.",
        ["download-prepare"] = "Preparing aria2 …",
        ["aria2-start"] = "{0} files, {1:N2} GiB → {2} ({3} in parallel, {4} connections each)",
        ["aria2-exited"] = "aria2 exited unexpectedly (code {0}).",
        ["aria2-unknown-error"] = "unknown error",
        ["aria2-progress"] = "{0}/{1} files · {2:N2} / {3:N2} GiB",
        ["aria2-failed"] = "{0} file(s) could not be downloaded, e.g. {1}",
        ["aria2-empty-response"] = "aria2 {0}: empty response",
        ["aria2-start-failed"] = "aria2 could not be started (code {0}).",
        ["aria2-rpc-timeout"] = "aria2 did not start its RPC server.",

        // Tools
        ["tool-present"] = "{0} present, SHA-256 verified",
        ["tool-loading"] = "Downloading {0} …",
        ["tool-hash-mismatch"] = "{0}: SHA-256 mismatch – file discarded.",
        ["tool-loaded"] = "{0} downloaded and verified",
        ["converter-extract-failed"] = "Extracting the converter failed (code {0}).",
        ["converter-needs-admin"] = "Converting requires administrator rights. Please start UUDumpBuilder as administrator – the downloads are kept.",

        // Conversion
        ["convert-script-missing"] = "convert-UUP.cmd is missing in the working folder (converter not extracted yet).",
        ["convert-lcu-winre-unsupported"] = "\"LCU in WinRE too\" is not supported by the converter from build {0} on – WinRE only gets the SafeOS update, the LCU only goes into boot.wim.",
        ["dism-system-noadk"] = "DISM: system {0} (no Windows ADK installed)",
        ["dism-adk"] = "DISM: Windows ADK {0} (system DISM {1} deselected)",
        ["dism-system"] = "DISM: system {0} (Windows ADK {1} is not used)",
        ["dism-patch-failed"] = "DISM: ADK detection not found in convert-UUP.cmd – the converter uses the ADK DISM {0}.",
        ["convert-phases-done"] = "{0} phases",
        ["convert-running"] = "running …",
        ["convert-starting"] = "starting …",
        ["convert-exit-code"] = "convert-UUP.cmd exited with code {0}.",

        // ESD / ISO
        ["wimlib-missing"] = "libwim-15.dll not found.",
        ["wimlib-compress"] = "Compressing: {0} %",
        ["wimlib-done"] = "ESD written: {0:N0} MiB",
        ["copyiso-none"] = "No ISO found in the working folder {0}.",
        ["copyiso-done"] = "The ISO is in the output folder{0}. You can close the sandbox now.",

        // Demo run
        ["demo-retry"] = "WARN: connection reset, retrying (1/5)",
        ["demo-download-done"] = "Download complete, SHA-1 verified",

        // Converter phases ($1, $2: parts of the converter message)
        ["phase-detect-editions"] = "Detect UUP editions",
        ["phase-check-info"] = "Check UUP info",
        ["phase-prepare-ref"] = "Prepare reference ESDs",
        ["phase-backup-ref"] = "Back up reference ESDs",
        ["phase-create-msu"] = "Create cumulative update (MSU)",
        ["phase-setup-layout"] = "Create setup media layout",
        ["phase-create-winre"] = "Create WinRE (winre.wim)",
        ["phase-add-winre"] = "Add WinRE to $1",
        ["phase-create-edition"] = "Create edition: $1",
        ["phase-create-iso"] = "Create ISO",
        ["phase-create"] = "Create $1",
        ["phase-rebuild"] = "Rebuild $1",
        ["phase-update-registry"] = "Update registry of $1",
        ["phase-update-1"] = "Update $1 (1 image)",
        ["phase-update-n"] = "Update $1 ($2 images)",
        ["phase-servicing-index"] = "Service image index $1",
        ["phase-remount"] = "Remount image",
        ["phase-defender"] = "Add Defender update",
        ["phase-lcu-for"] = "Add cumulative update for $1",
        ["phase-lcu"] = "Add cumulative update: $1",
        ["phase-edge"] = "Add Microsoft Edge",
        ["phase-apps"] = "Add Store apps",
        ["phase-updates"] = "Add updates",
        ["phase-updates-cleanup"] = "Add updates (incl. DISM cleanup)",
        ["phase-drivers"] = "Add drivers",
        ["phase-setup-du"] = "Add setup dynamic update",
        ["phase-iso-updates"] = "Add update files to the ISO",
        ["phase-lcu-version"] = "Check cumulative update version",
        ["phase-dism-cleanup"] = "DISM cleanup",
        ["phase-netfx3"] = "Add .NET Framework 3.5",
        ["phase-apps-compdb"] = "Parse apps catalog",
        ["phase-delete-source"] = "Delete source editions",
        ["phase-remove-temp"] = "Remove temporary files",
        ["phase-sort-editions"] = "Sort editions",
        ["phase-convert-esd"] = "$1 → $2 (ESD compression)",
        ["phase-split"] = "Split $1 ($2)",
        ["phase-mount"] = "Mount image",
        ["phase-unmount"] = "Unmount image",
        ["phase-save"] = "Save image",
        ["phase-apply"] = "Apply image",
        ["phase-export"] = "Export image",
        ["phase-capture"] = "Capture image",
        ["phase-install-wim-create"] = "Create install.wim",
        ["phase-install-wim-add-winre"] = "Add WinRE to install.wim",
        ["phase-install-wim-update"] = "Update install.wim",
        ["phase-install-wim-rebuild"] = "Rebuild install.wim",
        ["phase-boot-wim"] = "Create boot.wim",
        ["phase-virtual-editions"] = "Create additional editions ({0})",
        ["phase-virtual-editions-prefix"] = "Create edition",
        ["phase-install-esd"] = "install.wim → install.esd (ESD compression)",
        ["phase-install-wim-split"] = "Split install.wim",

        // Additional (virtual) editions, names as on uupdump.net
        ["edition-CoreSingleLanguage"] = "Windows Home Single Language",
        ["edition-ProfessionalWorkstation"] = "Windows Pro for Workstations",
        ["edition-ProfessionalEducation"] = "Windows Pro Education",
        ["edition-Education"] = "Windows Education",
        ["edition-Enterprise"] = "Windows Enterprise",
        ["edition-ServerRdsh"] = "Windows Enterprise multi-session / Virtual Desktops",
        ["edition-IoTEnterprise"] = "Windows IoT Enterprise",
        ["edition-IoTEnterpriseK"] = "Windows IoT Enterprise Subscription",
        ["edition-ProfessionalWorkstationN"] = "Windows Pro N for Workstations",
        ["edition-ProfessionalEducationN"] = "Windows Pro Education N",
        ["edition-EducationN"] = "Windows Education N",
        ["edition-EnterpriseN"] = "Windows Enterprise N",
    };
}
