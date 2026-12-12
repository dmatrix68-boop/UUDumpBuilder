namespace UUDumpBuilder.Core.Api;

public enum ProductFamily
{
    Client,
    Server,
}

/// <summary>
/// Eine Version wie im Dropdown von uupdump.net. Die JSON-API kennt die Kategorien der Website
/// (category:w11-26h2 …) nicht, deshalb wird über den Build-Nummern-Präfix gesucht.
/// </summary>
/// <param name="Name">Anzeigename.</param>
/// <param name="BuildPrefix">Suchbegriff für listid.php, z. B. "26300".</param>
/// <param name="Family">Client oder Server – filtert die Treffer nach Titel.</param>
public sealed record VersionPreset(string Name, string BuildPrefix, ProductFamily Family = ProductFamily.Client)
{
    public bool Matches(Models.BuildInfo build)
    {
        if (!build.Build.StartsWith(BuildPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var isServer = build.Title.Contains("Server", StringComparison.OrdinalIgnoreCase);
        return Family == ProductFamily.Server ? isServer : !isServer;
    }
}

public static class VersionCatalog
{
    /// <summary>Stand 12.12.2026. Neue Versionen hier ergänzen.</summary>
    public static IReadOnlyList<VersionPreset> All { get; } =
    [
        new("Windows 11 26H2 Experimental", "2634"),
        new("Windows 11 26H2 Beta", "2632"),
        new("Windows 11 26H2", "26300"),
        new("Windows 11 26H1", "28000"),
        new("Windows 11 25H2", "26200"),
        new("Windows 11 24H2", "26100"),
        new("Windows 11 23H2", "22631"),
        new("Windows 11 22H2", "22621"),
        new("Windows 11 21H2", "22000"),
        new("Future Platforms", "29"),
        new("Windows Server 2025 (24H2)", "26100", ProductFamily.Server),
        new("Windows Server 23H2", "25398", ProductFamily.Server),
        new("Windows Server 2022 (21H2)", "20348", ProductFamily.Server),
        new("Windows 10 22H2", "19045"),
        new("Windows 10 21H2", "19044"),
        new("Windows 10 1809", "17763"),
    ];
}
