using System.Globalization;
using System.Text.RegularExpressions;
using UUDumpBuilder.Core.Config;
using UUDumpBuilder.Core.Text;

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
            new(Localizer.T("phase-check-info")),
            new(Localizer.T("phase-setup-layout")),
            new(Localizer.T("phase-install-wim-create")),
        };

        if (!o.SkipWinRE)
        {
            plan.Add(new(Localizer.T("phase-create-winre")));
            plan.Add(new(Localizer.T("phase-install-wim-add-winre")));
        }

        if (o.AddUpdates)
        {
            plan.Add(new(Localizer.T("phase-install-wim-update"), Localizer.T("phase-install-wim-update")));
            plan.Add(new(Localizer.T("phase-mount")));
        }

        if (!o.SkipEdge)
        {
            plan.Add(new(Localizer.T("phase-edge")));
        }

        if (!o.SkipApps)
        {
            plan.Add(new(Localizer.T("phase-apps")));
        }

        if (o.AddUpdates)
        {
            plan.Add(o.Cleanup && !separateCleanup
                ? new(Localizer.T("phase-updates-cleanup"), Localizer.T("phase-updates"))
                : new(Localizer.T("phase-updates")));
        }

        if (o.NetFx3)
        {
            plan.Add(new(Localizer.T("phase-netfx3")));
        }

        if (o.AddUpdates)
        {
            if (o.Cleanup && separateCleanup)
            {
                plan.Add(new(Localizer.T("phase-dism-cleanup")));
            }

            plan.Add(new(Localizer.T("phase-unmount")));
            // Bei ESD-Ausgabe baut der Converter install.wim nicht neu auf, sondern exportiert direkt nach install.esd.
            if (!o.Wim2Esd)
            {
                plan.Add(new(Localizer.T("phase-install-wim-rebuild")));
            }
        }

        plan.Add(new(Localizer.T("phase-boot-wim")));

        if (o.CreateVirtualEditions && o.VirtualEditions.Count > 0)
        {
            plan.Add(new(Localizer.T("phase-virtual-editions", o.VirtualEditions.Count), Localizer.T("phase-virtual-editions-prefix")));
        }

        if (o.Wim2Esd)
        {
            plan.Add(new(Localizer.T("phase-install-esd"), "install.wim → install.esd"));
        }
        else if (o.Wim2Swm)
        {
            plan.Add(new(Localizer.T("phase-install-wim-split"), Localizer.T("phase-install-wim-split")));
        }

        if (!o.SkipIso)
        {
            plan.Add(new(Localizer.T("phase-create-iso")));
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

    /// <summary>Titel in der aktuellen Sprache, wenn die Zeile eine neue Phase oder einen DISM-Vorgang ankündigt, sonst null.</summary>
    internal static string? PhaseTitle(string line)
    {
        var m = PhaseRegex().Match(line);
        if (m.Success)
        {
            var text = m.Groups["t"].Value.Trim();
            return IgnoredPhases.Any(i => text.StartsWith(i, StringComparison.OrdinalIgnoreCase)) ? null : Translate(text);
        }

        foreach (var (prefix, key) in DismOperations)
        {
            if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return Localizer.T(key);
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

    private static readonly (string Prefix, string Key)[] DismOperations =
    [
        ("Mounting image", "phase-mount"),
        ("Unmounting image", "phase-unmount"),
        ("Saving image", "phase-save"),
        ("Applying image", "phase-apply"),
        ("Exporting image", "phase-export"),
        ("Capturing image", "phase-capture"),
    ];

    /// <summary>Converter-Meldung → Schlüssel des Titels (mit $1, $2 aus der Meldung).</summary>
    private static readonly (Regex Pattern, string Key)[] Translations =
    [
        (new(@"^Detecting UUP editions files", RegexOptions.IgnoreCase), "phase-detect-editions"),
        (new(@"^Checking UUP Info", RegexOptions.IgnoreCase), "phase-check-info"),
        (new(@"^Preparing Reference ESDs", RegexOptions.IgnoreCase), "phase-prepare-ref"),
        (new(@"^Backing up Reference ESDs", RegexOptions.IgnoreCase), "phase-backup-ref"),
        (new(@"^Creating Cumulative Update MSU", RegexOptions.IgnoreCase), "phase-create-msu"),
        (new(@"^Creating Setup Media Layout", RegexOptions.IgnoreCase), "phase-setup-layout"),
        (new(@"^Creating winre\.wim", RegexOptions.IgnoreCase), "phase-create-winre"),
        (new(@"^Adding winre\.wim to (.+)", RegexOptions.IgnoreCase), "phase-add-winre"),
        (new(@"^Creating Edition:\s*(.+)", RegexOptions.IgnoreCase), "phase-create-edition"),
        (new(@"^Creating ISO", RegexOptions.IgnoreCase), "phase-create-iso"),
        (new(@"^Creating (\S+)", RegexOptions.IgnoreCase), "phase-create"),
        (new(@"^Rebuilding (\S+)", RegexOptions.IgnoreCase), "phase-rebuild"),
        (new(@"^Updating (\S+) registry", RegexOptions.IgnoreCase), "phase-update-registry"),
        (new(@"^Updating (\S+) / 1 image", RegexOptions.IgnoreCase), "phase-update-1"),
        (new(@"^Updating (\S+) / (\d+) image", RegexOptions.IgnoreCase), "phase-update-n"),
        (new(@"^Servicing Index:\s*(\d+)", RegexOptions.IgnoreCase), "phase-servicing-index"),
        (new(@"^Remounting image", RegexOptions.IgnoreCase), "phase-remount"),
        (new(@"^Adding Defender update", RegexOptions.IgnoreCase), "phase-defender"),
        (new(@"^Adding LCU for (.+)", RegexOptions.IgnoreCase), "phase-lcu-for"),
        (new(@"^Adding LCU (.+)", RegexOptions.IgnoreCase), "phase-lcu"),
        (new(@"^Adding Microsoft Edge", RegexOptions.IgnoreCase), "phase-edge"),
        (new(@"^Adding Apps", RegexOptions.IgnoreCase), "phase-apps"),
        (new(@"^Adding Updates", RegexOptions.IgnoreCase), "phase-updates"),
        (new(@"^Adding Drivers", RegexOptions.IgnoreCase), "phase-drivers"),
        (new(@"^Adding setup dynamic update", RegexOptions.IgnoreCase), "phase-setup-du"),
        (new(@"^Adding updates files to ISO", RegexOptions.IgnoreCase), "phase-iso-updates"),
        (new(@"^Checking LCU MumX version", RegexOptions.IgnoreCase), "phase-lcu-version"),
        (new(@"^Running DISM Cleanup", RegexOptions.IgnoreCase), "phase-dism-cleanup"),
        (new(@"^Processing NetFx3", RegexOptions.IgnoreCase), "phase-netfx3"),
        (new(@"^Parsing Apps CompDB", RegexOptions.IgnoreCase), "phase-apps-compdb"),
        (new(@"^Deleting Source Edition", RegexOptions.IgnoreCase), "phase-delete-source"),
        (new(@"^Removing temporary files", RegexOptions.IgnoreCase), "phase-remove-temp"),
        (new(@"^Sorting Edition", RegexOptions.IgnoreCase), "phase-sort-editions"),
        (new(@"^Converting (\S+) to (\S+)", RegexOptions.IgnoreCase), "phase-convert-esd"),
        (new(@"^Splitting (\S+) into (\S+)", RegexOptions.IgnoreCase), "phase-split"),
    ];

    private static string Translate(string text)
    {
        text = text.Replace("{s}", "s").Replace("{", "").Replace("}", "");
        foreach (var (pattern, key) in Translations)
        {
            var m = pattern.Match(text);
            if (m.Success)
            {
                return m.Result(Localizer.T(key)).Trim();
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
