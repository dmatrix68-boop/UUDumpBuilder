using System.Text;

namespace UUDumpBuilder.Core.Config;

/// <summary>Erzeugt ConvertConfig.ini und CustomAppsList.txt für den uup-converter-wimlib.</summary>
public static class ConvertConfigWriter
{
    public static string BuildIni(ConvertOptions o)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[convert-UUP]");
        Line(sb, "AutoStart", o.AutoStart);
        Line(sb, "AddUpdates", o.AddUpdates);
        Line(sb, "Cleanup", o.Cleanup);
        Line(sb, "ResetBase", o.ResetBase);
        Line(sb, "NetFx3", o.NetFx3);
        Line(sb, "StartVirtual", o.CreateVirtualEditions);
        Line(sb, "wim2esd", o.Wim2Esd);
        Line(sb, "wim2swm", o.Wim2Swm);
        Line(sb, "SkipISO", o.SkipIso);
        Line(sb, "SkipWinRE", o.SkipWinRE);
        Line(sb, "LCUwinre", o.LcuWinRE);
        Line(sb, "LCUmsuExpand", o.LcuMsuExpand);
        Line(sb, "UpdtBootFiles", o.UpdateBootFiles);
        Line(sb, "ForceDism", o.ForceDism);
        Line(sb, "RefESD", o.RefEsd);
        Line(sb, "SkipLCUmsu", o.SkipLcuMsu);
        Line(sb, "SkipEdge", o.SkipEdge);
        Line(sb, "AutoExit", o.AutoExit);
        Line(sb, "DisableUpdatingUpgrade", o.DisableUpdatingUpgrade);
        Line(sb, "AddDrivers", o.AddDrivers);
        Line(sb, "Drv_Source", o.DriverSource);
        sb.AppendLine();

        sb.AppendLine("[Store_Apps]");
        Line(sb, "SkipApps", o.SkipApps);
        Line(sb, "AppsLevel", ((int)o.AppsLevel).ToString());
        Line(sb, "StubAppsFull", o.StubAppsFull);
        Line(sb, "CustomList", o.UseCustomAppList);
        sb.AppendLine();

        sb.AppendLine("[create_virtual_editions]");
        Line(sb, "vUseDism", o.VirtualUseDism);
        Line(sb, "vAutoStart", o.CreateVirtualEditions);
        Line(sb, "vDeleteSource", o.VirtualDeleteSource);
        Line(sb, "vPreserve", o.VirtualPreserve);
        Line(sb, "vwim2esd", o.VirtualWim2Esd);
        Line(sb, "vwim2swm", o.VirtualWim2Swm);
        Line(sb, "vSkipISO", o.VirtualSkipIso);
        Line(sb, "vAutoEditions", string.Join(',', o.VirtualEditions));
        Line(sb, "vSortEditions", string.Join(',', o.VirtualSortEditions));
        return sb.ToString();
    }

    /// <summary>Schreibt nur die gewählten Apps, eine pro Zeile (Format der CustomAppsList.txt).</summary>
    public static string BuildCustomAppsList(IEnumerable<string> apps)
    {
        var sb = new StringBuilder();
        sb.AppendLine("### Erzeugt von UUDumpBuilder");
        foreach (var app in apps.Where(a => !string.IsNullOrWhiteSpace(a)))
        {
            sb.AppendLine(app.Trim());
        }

        return sb.ToString();
    }

    public static async Task WriteAsync(ConvertOptions o, string directory, CancellationToken ct = default)
    {
        Directory.CreateDirectory(directory);
        // Der Converter ist ein CMD-Skript: ANSI/ASCII ohne BOM, CRLF.
        await File.WriteAllTextAsync(Path.Combine(directory, "ConvertConfig.ini"), BuildIni(o).ReplaceLineEndings("\r\n"), Encoding.ASCII, ct);
        if (o.UseCustomAppList)
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "CustomAppsList.txt"), BuildCustomAppsList(o.CustomApps).ReplaceLineEndings("\r\n"), Encoding.ASCII, ct);
        }
    }

    private static void Line(StringBuilder sb, string key, bool value) => Line(sb, key, value ? "1" : "0");

    private static void Line(StringBuilder sb, string key, string value) => sb.Append(key.PadRight(13)).Append('=').AppendLine(value);
}
