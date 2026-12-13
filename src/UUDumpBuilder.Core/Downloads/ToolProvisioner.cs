using System.Security.Cryptography;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Processes;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.Core.Downloads;

/// <summary>Ein externes Werkzeug mit festem Download und SHA-256 (Werte aus dem Skriptpaket von uupdump.net).</summary>
public sealed record ToolFile(string FileName, string Url, string Sha256);

/// <summary>
/// Lädt aria2c, 7zr und den uup-converter-wimlib einmalig nach %LOCALAPPDATA%\UUDumpBuilder\tools
/// und prüft sie per SHA-256 – genau wie get_aria2.ps1 und converter_windows im Originalpaket.
/// </summary>
public sealed class ToolProvisioner(HttpClient? http = null)
{
    public static readonly ToolFile Aria2 = new("aria2c.exe", "https://uupdump.net/misc/aria2c.exe",
        "b9cd71b275af11b63c33457b0f43f2f2675937070c563e195f223efd7fa4c74b");

    public static readonly ToolFile SevenZip = new("7zr.exe", "https://uupdump.net/misc/7zr.exe",
        "72c98287b2e8f85ea7bb87834b6ce1ce7ce7f41a8c97a81b307d4d4bf900922b");

    public static readonly ToolFile Converter = new("uup-converter-wimlib.7z", "https://uupdump.net/misc/uup-converter-wimlib-v128m.7z",
        "1597f39d614529843dcadf630ed6dd4543c955ea703b6b0d1fdbe65aa078a5f1");

    public static string ToolsDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UUDumpBuilder", "tools");

    private readonly HttpClient _http = http ?? new HttpClient();

    /// <summary>Stellt sicher, dass die Datei vorhanden und unverändert ist; lädt sie sonst (neu).</summary>
    public async Task<string> EnsureAsync(ToolFile tool, ILogSink log, string? stepId, CancellationToken ct)
    {
        Directory.CreateDirectory(ToolsDirectory);
        var path = Path.Combine(ToolsDirectory, tool.FileName);
        if (File.Exists(path) && await HashMatchesAsync(path, tool.Sha256, ct))
        {
            log.Log(LogLevel.Debug, "tools", stepId, Localizer.T("tool-present", tool.FileName));
            return path;
        }

        log.Log(LogLevel.Info, "tools", stepId, Localizer.T("tool-loading", tool.FileName));
        var tmp = path + ".part";
        using (var resp = await _http.GetAsync(tool.Url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var fs = File.Create(tmp);
            await resp.Content.CopyToAsync(fs, ct);
        }

        if (!await HashMatchesAsync(tmp, tool.Sha256, ct))
        {
            File.Delete(tmp);
            throw new InvalidOperationException(Localizer.T("tool-hash-mismatch", tool.FileName));
        }

        File.Move(tmp, path, overwrite: true);
        log.Log(LogLevel.Success, "tools", stepId, Localizer.T("tool-loaded", tool.FileName));
        return path;
    }

    /// <summary>
    /// Entpackt den Converter ins Arbeitsverzeichnis. ConvertConfig.ini und CustomAppsList.txt werden
    /// ausgelassen, weil die App sie selbst aus der Auswahl erzeugt (wie -x! im Originalskript).
    /// </summary>
    public async Task ExtractConverterAsync(string workDirectory, ILogSink log, string? stepId, CancellationToken ct)
    {
        var sevenZip = await EnsureAsync(SevenZip, log, stepId, ct);
        var archive = await EnsureAsync(Converter, log, stepId, ct);
        var exit = await ProcessRunner.RunAsync(sevenZip,
            $"x \"{archive}\" -o\"{workDirectory}\" -x!ConvertConfig.ini -x!CustomAppsList.txt -y -bso0 -bsp0",
            workDirectory, log, "7zip", stepId, ct: ct);
        if (exit != 0)
        {
            throw new InvalidOperationException(Localizer.T("converter-extract-failed", exit));
        }
    }

    private static async Task<bool> HashMatchesAsync(string path, string expected, CancellationToken ct)
    {
        await using var fs = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexStringLower(hash) == expected;
    }
}
