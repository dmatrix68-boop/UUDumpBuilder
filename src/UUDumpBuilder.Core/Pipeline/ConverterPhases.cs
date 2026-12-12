using System.Globalization;
using System.Text.RegularExpressions;
using UUDumpBuilder.Core.Config;

namespace UUDumpBuilder.Core.Pipeline;

/// <summary>Momentaufnahme eines Unterschritts (z. B. „WinRE erstellen“ innerhalb der Konvertierung).</summary>
public sealed record SubStepSnapshot(string Title, StepState State, double? Fraction, TimeSpan? Duration);

/// <summary>
/// Liest die Ausgabe von convert-UUP.cmd mit und ordnet sie Phasen zu. Die zu erwartenden Phasen werden vorab
/// aus den Optionen geplant und stehen von Anfang an als „ausstehend“ in der Liste; meldet der Converter eine
/// Phase, wird sie aktiv und danach grün. Unerwartete Phasen (z. B. ein zusätzliches „Image einbinden“) werden
/// nach der zuletzt begonnenen eingefügt. Prozentangaben gelten nur für den laufenden Vorgang.
/// </summary>
public sealed partial class ConverterPhaseTracker
{
    /// <summary>Geplante Phase. <paramref name="MatchPrefix"/> fasst gleichartige Meldungen zusammen (z. B. alle „Edition erzeugen: …“).</summary>
    public sealed record PlannedPhase(string Title, string? MatchPrefix = null)
    {
        public bool Matches(string title) =>
            title == Title || (MatchPrefix is not null && title.StartsWith(MatchPrefix, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class Phase(PlannedPhase plan)
    {
        public PlannedPhase Plan { get; } = plan;
        public DateTimeOffset Started { get; set; }
        public StepState State { get; set; } = StepState.Pending;
        public double? Fraction { get; set; }
        public TimeSpan? Duration { get; set; }
    }

    private readonly List<Phase> _phases;
    private Phase? _current;
    private int _cursor = -1;
    private double _fraction;

    public ConverterPhaseTracker(IEnumerable<PlannedPhase> plan)
    {
        _phases = plan.Select(p => new Phase(p)).ToList();
    }

    /// <summary>Titel der laufenden Phase.</summary>
    public string? Current => _current?.Plan.Title;

    /// <summary>
    /// Gesamtfortschritt der Konvertierung: erledigte Phasen im Verhältnis zu allen geplanten und erkannten.
    /// Steigt nur an und bleibt unter 97 %, bis der Converter wirklich fertig ist.
    /// </summary>
    public double Fraction => _fraction;

    /// <summary>Verarbeitet eine Ausgabezeile. Gibt true zurück, wenn sich Phasen oder Fortschritt geändert haben.</summary>
    public bool Feed(string rawLine, DateTimeOffset now)
    {
        var line = StripAnsi(rawLine).Trim();
        if (line.Length == 0)
        {
            return false;
        }

        if (PhaseTitle(line) is { } title)
        {
            if (_current is not null && _current.Plan.Matches(title))
            {
                return false; // gleiche Phase noch einmal (z. B. die nächste „Edition erzeugen: …“)
            }

            CloseCurrent(now, StepState.Completed);
            var index = _phases.FindIndex(p => p.State == StepState.Pending && p.Plan.Matches(title));
            if (index < 0)
            {
                index = _cursor + 1;
                _phases.Insert(index, new Phase(new PlannedPhase(title)));
            }

            _current = _phases[index];
            _current.State = StepState.Running;
            _current.Started = now;
            _cursor = index;
            Recalculate();
            return true;
        }

        if (_current is not null && Percent(line) is { } pct)
        {
            _current.Fraction = pct;
            Recalculate();
            return true;
        }

        return false;
    }

    /// <summary>Converter beendet: laufende Phase abschließen; nicht erreichte geplante Phasen gelten als übersprungen.</summary>
    public void Finish(DateTimeOffset now, bool success)
    {
        CloseCurrent(now, success ? StepState.Completed : StepState.Failed);
        if (!success)
        {
            return;
        }

        foreach (var p in _phases.Where(p => p.State == StepState.Pending))
        {
            p.State = StepState.Skipped;
        }

        _fraction = 1;
    }

    public IReadOnlyList<SubStepSnapshot> Snapshot(DateTimeOffset now) =>
        _phases.Select(p => new SubStepSnapshot(
                p.Plan.Title,
                p.State,
                p.Fraction,
                p.Duration ?? (p.State == StepState.Running ? now - p.Started : null)))
            .ToList();

    /// <summary>
    /// Phasen, die convert-UUP.cmd mit diesen Optionen voraussichtlich durchläuft, in der üblichen Reihenfolge.
    /// Die Reihenfolge dient nur der Anzeige; zugeordnet wird über den Titel.
    /// </summary>
    public static IReadOnlyList<PlannedPhase> Plan(ConvertOptions? options, int? build = null)
    {
        var o = options ?? new ConvertOptions();
        // convert-UUP.cmd meldet die DISM-Bereinigung nur bei Builds 25380–25999 mit eigener Überschrift;
        // sonst läuft sie still am Ende von „Updates integrieren“ (ohne Build-Nummer: wie bei aktuellen Builds).
        var separateCleanup = build is >= 25380 and < 26000;
        var plan = new List<PlannedPhase>
        {
            new("UUP-Informationen prüfen"),
            new("Setup-Medienstruktur erstellen"),
            new("install.wim erstellen"),
        };

        if (!o.SkipWinRE)
        {
            plan.Add(new("WinRE (winre.wim) erstellen"));
            plan.Add(new("WinRE in install.wim einfügen"));
        }

        if (o.AddUpdates)
        {
            plan.Add(new("install.wim aktualisieren", "install.wim aktualisieren"));
            plan.Add(new("Image einbinden (Mount)"));
        }

        if (!o.SkipEdge)
        {
            plan.Add(new("Microsoft Edge integrieren"));
        }

        if (!o.SkipApps)
        {
            plan.Add(new("Store-Apps integrieren"));
        }

        if (o.AddUpdates)
        {
            plan.Add(o.Cleanup && !separateCleanup
                ? new("Updates integrieren (inkl. DISM-Bereinigung)", "Updates integrieren")
                : new("Updates integrieren"));
        }

        if (o.NetFx3)
        {
            plan.Add(new(".NET Framework 3.5 integrieren"));
        }

        if (o.AddUpdates)
        {
            if (o.Cleanup && separateCleanup)
            {
                plan.Add(new("DISM-Bereinigung"));
            }

            plan.Add(new("Image aushängen (Unmount)"));
            // Bei ESD-Ausgabe baut der Converter install.wim nicht neu auf, sondern exportiert direkt nach install.esd.
            if (!o.Wim2Esd)
            {
                plan.Add(new("install.wim neu aufbauen"));
            }
        }

        plan.Add(new("boot.wim erstellen"));

        if (o.CreateVirtualEditions && o.VirtualEditions.Count > 0)
        {
            plan.Add(new($"Zusätzliche Editionen erzeugen ({o.VirtualEditions.Count})", "Edition erzeugen"));
        }

        if (o.Wim2Esd)
        {
            plan.Add(new("install.wim → install.esd (ESD-Kompression)", "install.wim → install.esd"));
        }
        else if (o.Wim2Swm)
        {
            plan.Add(new("install.wim aufteilen", "install.wim aufteilen"));
        }

        if (!o.SkipIso)
        {
            plan.Add(new("ISO erstellen"));
        }

        return plan;
    }

    private void CloseCurrent(DateTimeOffset now, StepState state)
    {
        if (_current is not { } p)
        {
            return;
        }

        p.State = state;
        p.Duration = now - p.Started;
        if (state == StepState.Completed)
        {
            p.Fraction = 1;
        }

        _current = null;
    }

    private void Recalculate()
    {
        var total = _phases.Count(p => p.State != StepState.Skipped);
        if (total == 0)
        {
            return;
        }

        var done = _phases.Count(p => p.State == StepState.Completed);
        var current = _current?.Fraction ?? 0;
        _fraction = Math.Max(_fraction, Math.Min(0.97, (done + current) / total));
    }

    // ── Erkennung ───────────────────────────────────────────────────────

    /// <summary>Deutscher Titel, wenn die Zeile eine neue Phase oder einen DISM-Vorgang ankündigt, sonst null.</summary>
    internal static string? PhaseTitle(string line)
    {
        var m = PhaseRegex().Match(line);
        if (m.Success)
        {
            var text = m.Groups["t"].Value.Trim();
            return IgnoredPhases.Any(i => text.StartsWith(i, StringComparison.OrdinalIgnoreCase)) ? null : Translate(text);
        }

        foreach (var (prefix, title) in DismOperations)
        {
            if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return title;
            }
        }

        return null;
    }

    /// <summary>Prozentwert einer Fortschrittszeile (DISM-Balken, wimlib „… (45%) done“) als Anteil, sonst null.</summary>
    internal static double? Percent(string line)
    {
        var m = PercentRegex().Match(line);
        return m.Success && double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? Math.Clamp(v / 100, 0, 1)
            : null;
    }

    /// <summary>Ist die Zeile ein reiner Fortschrittsbalken, der im Livelog die vorige Balkenzeile ersetzen soll?</summary>
    public static bool IsProgressLine(string line)
    {
        var l = StripAnsi(line).Trim();
        return ProgressBarRegex().IsMatch(l) || WimlibProgressRegex().IsMatch(l) || OscdimgProgressRegex().IsMatch(l);
    }

    public static string StripAnsi(string line) => AnsiRegex().Replace(line, "");

    private static readonly string[] IgnoredPhases = ["Running UUP Converter", "Configured Options", "UUP Contents Info"];

    private static readonly (string Prefix, string Title)[] DismOperations =
    [
        ("Mounting image", "Image einbinden (Mount)"),
        ("Unmounting image", "Image aushängen (Unmount)"),
        ("Saving image", "Image speichern"),
        ("Applying image", "Image anwenden"),
        ("Exporting image", "Image exportieren"),
        ("Capturing image", "Image erfassen"),
    ];

    private static readonly (Regex Pattern, string Replacement)[] Translations =
    [
        (new(@"^Detecting UUP editions files", RegexOptions.IgnoreCase), "UUP-Editionen erkennen"),
        (new(@"^Checking UUP Info", RegexOptions.IgnoreCase), "UUP-Informationen prüfen"),
        (new(@"^Preparing Reference ESDs", RegexOptions.IgnoreCase), "Referenz-ESDs vorbereiten"),
        (new(@"^Backing up Reference ESDs", RegexOptions.IgnoreCase), "Referenz-ESDs sichern"),
        (new(@"^Creating Cumulative Update MSU", RegexOptions.IgnoreCase), "Kumulatives Update (MSU) erstellen"),
        (new(@"^Creating Setup Media Layout", RegexOptions.IgnoreCase), "Setup-Medienstruktur erstellen"),
        (new(@"^Creating winre\.wim", RegexOptions.IgnoreCase), "WinRE (winre.wim) erstellen"),
        (new(@"^Adding winre\.wim to (.+)", RegexOptions.IgnoreCase), "WinRE in $1 einfügen"),
        (new(@"^Creating Edition:\s*(.+)", RegexOptions.IgnoreCase), "Edition erzeugen: $1"),
        (new(@"^Creating ISO", RegexOptions.IgnoreCase), "ISO erstellen"),
        (new(@"^Creating (\S+)", RegexOptions.IgnoreCase), "$1 erstellen"),
        (new(@"^Rebuilding (\S+)", RegexOptions.IgnoreCase), "$1 neu aufbauen"),
        (new(@"^Updating (\S+) registry", RegexOptions.IgnoreCase), "Registrierung von $1 aktualisieren"),
        (new(@"^Updating (\S+) / 1 image", RegexOptions.IgnoreCase), "$1 aktualisieren (1 Image)"),
        (new(@"^Updating (\S+) / (\d+) image", RegexOptions.IgnoreCase), "$1 aktualisieren ($2 Images)"),
        (new(@"^Servicing Index:\s*(\d+)", RegexOptions.IgnoreCase), "Image-Index $1 bearbeiten"),
        (new(@"^Remounting image", RegexOptions.IgnoreCase), "Image erneut einbinden"),
        (new(@"^Adding Defender update", RegexOptions.IgnoreCase), "Defender-Update integrieren"),
        (new(@"^Adding LCU for (.+)", RegexOptions.IgnoreCase), "Kumulatives Update für $1 integrieren"),
        (new(@"^Adding LCU (.+)", RegexOptions.IgnoreCase), "Kumulatives Update integrieren: $1"),
        (new(@"^Adding Microsoft Edge", RegexOptions.IgnoreCase), "Microsoft Edge integrieren"),
        (new(@"^Adding Apps", RegexOptions.IgnoreCase), "Store-Apps integrieren"),
        (new(@"^Adding Updates", RegexOptions.IgnoreCase), "Updates integrieren"),
        (new(@"^Adding Drivers", RegexOptions.IgnoreCase), "Treiber integrieren"),
        (new(@"^Adding setup dynamic update", RegexOptions.IgnoreCase), "Setup-Updates integrieren"),
        (new(@"^Adding updates files to ISO", RegexOptions.IgnoreCase), "Update-Dateien ins ISO übernehmen"),
        (new(@"^Checking LCU MumX version", RegexOptions.IgnoreCase), "Version des kumulativen Updates prüfen"),
        (new(@"^Running DISM Cleanup", RegexOptions.IgnoreCase), "DISM-Bereinigung"),
        (new(@"^Processing NetFx3", RegexOptions.IgnoreCase), ".NET Framework 3.5 integrieren"),
        (new(@"^Parsing Apps CompDB", RegexOptions.IgnoreCase), "App-Katalog auswerten"),
        (new(@"^Deleting Source Edition", RegexOptions.IgnoreCase), "Quell-Editionen entfernen"),
        (new(@"^Removing temporary files", RegexOptions.IgnoreCase), "Temporäre Dateien entfernen"),
        (new(@"^Sorting Edition", RegexOptions.IgnoreCase), "Editionen sortieren"),
        (new(@"^Converting (\S+) to (\S+)", RegexOptions.IgnoreCase), "$1 → $2 (ESD-Kompression)"),
        (new(@"^Splitting (\S+) into (\S+)", RegexOptions.IgnoreCase), "$1 aufteilen ($2)"),
    ];

    private static string Translate(string text)
    {
        text = text.Replace("{s}", "s").Replace("{", "").Replace("}", "");
        foreach (var (pattern, replacement) in Translations)
        {
            var m = pattern.Match(text);
            if (m.Success)
            {
                return m.Result(replacement).Trim();
            }
        }

        return text;
    }

    // „=== Creating boot.wim . . .“ – genau drei „=“, damit „==== ERROR ====“ nicht als Phase gilt.
    [GeneratedRegex(@"^={3}(?!=)\s*(?<t>.+?)[\s.]*(?:={3})?\s*$")]
    private static partial Regex PhaseRegex();

    [GeneratedRegex(@"(\d{1,3}(?:[.,]\d+)?)\s?%")]
    private static partial Regex PercentRegex();

    // DISM: „[==========    81.0%     ]“
    [GeneratedRegex(@"^\[[=\s]*\d{1,3}(?:[.,]\d+)?%[=\s]*\]$")]
    private static partial Regex ProgressBarRegex();

    // wimlib: „Archiving file data: 1234 MiB of 5678 MiB (21%) done“, „Applying …: 50% done“
    [GeneratedRegex(@"\d{1,3}%\)?\s*done$", RegexOptions.IgnoreCase)]
    private static partial Regex WimlibProgressRegex();

    // oscdimg (ISO erstellen): „37% complete“ bzw. „Scanning source tree (500 files in 44 directories) 0% complete“
    [GeneratedRegex(@"\d{1,3}%\s+complete$", RegexOptions.IgnoreCase)]
    private static partial Regex OscdimgProgressRegex();

    [GeneratedRegex(@"\x1B?\[[0-9;]*m")]
    private static partial Regex AnsiRegex();
}
