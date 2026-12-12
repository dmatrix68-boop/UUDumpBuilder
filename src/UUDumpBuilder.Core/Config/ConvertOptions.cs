namespace UUDumpBuilder.Core.Config;

/// <summary>Store-Apps-Umfang (AppsLevel im Converter).</summary>
public enum AppsLevel
{
    All = 0,
    Minimal = 1,
    Basic = 2,
    Extended = 3,
}

/// <summary>
/// Alle Optionen, die in die ConvertConfig.ini des uup-converter-wimlib wandern.
/// Standardwerte entsprechen dem Beispielpaket von uupdump.net, außer AutoExit: das ist an,
/// damit der Converter am Ende nicht auf eine Taste wartet (die App steuert ihn).
/// </summary>
public sealed class ConvertOptions
{
    // [convert-UUP]
    public bool AutoStart { get; set; } = true;
    public bool AddUpdates { get; set; } = true;
    public bool Cleanup { get; set; } = true;
    public bool ResetBase { get; set; }
    public bool NetFx3 { get; set; }
    public bool CreateVirtualEditions { get; set; } = true;
    public bool Wim2Esd { get; set; } = true;
    public bool Wim2Swm { get; set; }
    public bool SkipIso { get; set; }
    public bool SkipWinRE { get; set; }
    public bool LcuWinRE { get; set; }
    public bool LcuMsuExpand { get; set; }
    public bool UpdateBootFiles { get; set; }
    public bool ForceDism { get; set; }

    /// <summary>
    /// Kein INI-Schlüssel des Converters: UUDumpBuilder sorgt dafür, dass convert-UUP.cmd die DISM von Windows
    /// (System32) nimmt, auch wenn ein Windows ADK installiert ist (das Skript würde sonst dessen DISM wählen).
    /// </summary>
    public bool UseSystemDism { get; set; } = true;
    public bool RefEsd { get; set; }
    public bool SkipLcuMsu { get; set; }
    public bool SkipEdge { get; set; }
    public bool AutoExit { get; set; } = true;
    public bool DisableUpdatingUpgrade { get; set; }
    public bool AddDrivers { get; set; }
    public string DriverSource { get; set; } = @"\Drivers";

    // [Store_Apps]
    public bool SkipApps { get; set; }
    public AppsLevel AppsLevel { get; set; } = AppsLevel.All;
    public bool StubAppsFull { get; set; }
    public bool UseCustomAppList { get; set; }

    /// <summary>Paketnamen aus CustomAppsList.txt, die ins Image sollen (nur mit <see cref="UseCustomAppList"/>).</summary>
    public List<string> CustomApps { get; set; } = [];

    // [create_virtual_editions]
    public bool VirtualUseDism { get; set; } = true;
    public bool VirtualDeleteSource { get; set; }
    public bool VirtualPreserve { get; set; }
    public bool VirtualWim2Esd { get; set; } = true;
    public bool VirtualWim2Swm { get; set; }
    public bool VirtualSkipIso { get; set; }
    public List<string> VirtualEditions { get; set; } = [];
    public List<string> VirtualSortEditions { get; set; } = [];
}
