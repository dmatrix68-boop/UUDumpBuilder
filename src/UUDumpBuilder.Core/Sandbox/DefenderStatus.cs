using System.Management;

namespace UUDumpBuilder.Core.Sandbox;

/// <summary>Was über Microsoft Defender bekannt ist. Null-Werte bedeuten „ließ sich nicht ermitteln“.</summary>
public sealed record DefenderInfo(bool? RealTimeProtection, IReadOnlyList<string>? ExclusionPaths)
{
    /// <summary>
    /// Wird <paramref name="folder"/> vom Echtzeitschutz gescannt? True = ja, false = nein (Schutz aus oder
    /// Ordner ausgenommen), null = unbekannt (z. B. Ausnahmen ohne Administratorrechte nicht lesbar).
    /// </summary>
    public bool? Scans(string folder)
    {
        if (RealTimeProtection is not true)
        {
            return RealTimeProtection is false ? false : null;
        }

        if (ExclusionPaths is null)
        {
            return null;
        }

        var full = Normalize(folder);
        return !ExclusionPaths.Any(e => full.Equals(Normalize(e), StringComparison.OrdinalIgnoreCase)
                                        || full.StartsWith(Normalize(e) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalize(string p) => p.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}

/// <summary>
/// Liest den Zustand von Microsoft Defender über WMI (nur lesend – UUDumpBuilder ändert keine Sicherheitseinstellungen).
/// </summary>
public static class DefenderStatus
{
    private const string Scope = @"root\Microsoft\Windows\Defender";

    public static DefenderInfo Query()
    {
        bool? realtime = null;
        List<string>? exclusions = null;

        try
        {
            using var status = new ManagementObjectSearcher(Scope, "SELECT RealTimeProtectionEnabled FROM MSFT_MpComputerStatus");
            foreach (var o in status.Get())
            {
                realtime = o["RealTimeProtectionEnabled"] as bool?;
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // Defender nicht vorhanden oder durch anderes Virenschutzprogramm ersetzt
        }

        try
        {
            using var pref = new ManagementObjectSearcher(Scope, "SELECT ExclusionPath FROM MSFT_MpPreference");
            foreach (var o in pref.Get())
            {
                var paths = (o["ExclusionPath"] as string[]) ?? [];
                // Ohne Administratorrechte liefert Defender nur einen Hinweistext statt der Liste.
                exclusions = paths.Any(p => p.StartsWith("N/A", StringComparison.OrdinalIgnoreCase)) ? null : paths.ToList();
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            exclusions = null;
        }

        return new DefenderInfo(realtime, exclusions);
    }

    /// <summary>
    /// Ordner, für den eine Ausnahme vorgeschlagen wird: der oberste Ordner unter dem Laufwerk
    /// (C:\UUDumpBuilder\26100… → C:\UUDumpBuilder), damit sie für alle künftigen Builds gilt.
    /// </summary>
    public static string SuggestedExclusion(string workDirectory)
    {
        var full = Path.GetFullPath(workDirectory);
        var root = Path.GetPathRoot(full) ?? "";
        var rest = full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        return rest.Length == 0 ? full : Path.Combine(root, rest[0]);
    }

    /// <summary>PowerShell-Befehl (als Administrator auszuführen), der die Ausnahme einrichtet.</summary>
    public static string ExclusionCommand(string folder) => $"Add-MpPreference -ExclusionPath \"{folder}\"";
}
