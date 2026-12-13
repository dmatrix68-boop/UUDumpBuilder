using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace UUDumpBuilder.Core.Sandbox;

/// <summary>Einstellungen für eine Windows-Sandbox, in der ein Build läuft.</summary>
public sealed record SandboxSettings
{
    /// <summary>Programmordner von UUDumpBuilder auf dem Host (wird schreibgeschützt eingebunden).</summary>
    public required string AppDirectory { get; init; }

    /// <summary>Ordner auf dem Host, in den das fertige ISO kopiert wird (beschreibbar eingebunden).</summary>
    public required string OutputDirectory { get; init; }

    /// <summary>.NET-Installation des Hosts (z. B. C:\Program Files\dotnet), wenn die App nicht eigenständig veröffentlicht ist.</summary>
    public string? DotnetRoot { get; init; }

    /// <summary>Arbeitsspeicher der Sandbox in MB. 25000 reicht für die ESD-Kompression.</summary>
    public int MemoryMb { get; init; } = WindowsSandbox.DefaultMemoryMb;

    /// <summary>Sprache der Oberfläche in der Sandbox („de“/„en“, Startargument „--lang“); null = Sprache der Sandbox.</summary>
    public string? UiLanguage { get; init; }

    /// <summary>Name der Zustandsdatei im Ausgabeordner.</summary>
    public string StateFileName { get; init; } = WindowsSandbox.StateFileName;
}

/// <summary>
/// Erzeugt die Startdatei (.wsb) für die Windows-Sandbox. Gebaut wird auf der lokalen Platte der Sandbox
/// (schnell, ohne Defender-Echtzeitprüfung des Hosts); nur das fertige ISO wird in den Ausgabeordner kopiert.
/// </summary>
public static class WindowsSandbox
{
    public const int DefaultMemoryMb = 25000;
    public const string StateFileName = "sandbox-state.json";
    public const string StateArgument = "--sandbox-state";

    /// <summary>Startargument für die Sprache der Oberfläche (z. B. „--lang en“).</summary>
    public const string LanguageArgument = "--lang";

    /// <summary>Pfade innerhalb der Sandbox.</summary>
    public const string SandboxRoot = @"C:\UUDumpBuilder";
    public const string SandboxAppDirectory = SandboxRoot + @"\App";
    public const string SandboxOutputDirectory = SandboxRoot + @"\Ausgabe";
    public const string SandboxBuildDirectory = SandboxRoot + @"\Build";
    public const string SandboxDotnetRoot = @"C:\Program Files\dotnet";

    private const string SandboxUser = "WDAGUtilityAccount";

    /// <summary>Ist die Windows-Sandbox (optionales Windows-Feature) installiert?</summary>
    public static bool IsAvailable => File.Exists(ExecutablePath);

    public static string ExecutablePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsSandbox.exe");

    /// <summary>Läuft dieser Prozess selbst in einer Windows-Sandbox?</summary>
    public static bool IsInsideSandbox =>
        string.Equals(Environment.UserName, SandboxUser, StringComparison.OrdinalIgnoreCase);

    /// <summary>Arbeitsordner in der Sandbox für einen Build-Namen (z. B. „29716.1013_amd64_de-de“).</summary>
    public static string SandboxWorkDirectory(string name) => Path.Combine(SandboxBuildDirectory, name);

    /// <summary>
    /// Ermittelt die .NET-Installation, mit der die App läuft – nötig in der Sandbox, wenn die App nicht
    /// eigenständig (self-contained) veröffentlicht ist. Null, wenn die App ihre Runtime selbst mitbringt.
    /// </summary>
    public static string? FindDotnetRoot(string appDirectory)
    {
        if (File.Exists(Path.Combine(appDirectory, "hostfxr.dll")))
        {
            return null; // eigenständige Veröffentlichung
        }

        // …\dotnet\shared\Microsoft.NETCore.App\10.0.x\ → …\dotnet
        var runtime = RuntimeEnvironment.GetRuntimeDirectory().TrimEnd(Path.DirectorySeparatorChar);
        var root = Directory.GetParent(runtime)?.Parent?.Parent?.FullName;
        return root is not null && File.Exists(Path.Combine(root, "dotnet.exe")) ? root : null;
    }

    /// <summary>Erzeugt den Inhalt der .wsb-Datei.</summary>
    public static string CreateConfiguration(SandboxSettings settings, string appExeName)
    {
        var folders = new XElement("MappedFolders",
            Mapped(settings.AppDirectory, SandboxAppDirectory, readOnly: true),
            Mapped(settings.OutputDirectory, SandboxOutputDirectory, readOnly: false));
        if (settings.DotnetRoot is { } dotnet)
        {
            folders.Add(Mapped(dotnet, SandboxDotnetRoot, readOnly: true));
        }

        var command = $"\"{Path.Combine(SandboxAppDirectory, appExeName)}\" {StateArgument} " +
                      $"\"{Path.Combine(SandboxOutputDirectory, settings.StateFileName)}\"";
        if (settings.UiLanguage is { } lang)
        {
            command += $" {LanguageArgument} {lang}";
        }

        var doc = new XElement("Configuration",
            new XElement("vGPU", "Disable"),
            new XElement("Networking", "Default"),
            new XElement("AudioInput", "Enable"),
            new XElement("VideoInput", "Enable"),
            new XElement("PrinterRedirection", "Enable"),
            new XElement("ClipboardRedirection", "Default"),
            new XElement("ProtectedClient", "Disable"),
            new XElement("MemoryInMB", settings.MemoryMb),
            folders,
            new XElement("LogonCommand", new XElement("Command", command)));
        return doc.ToString();
    }

    private static XElement Mapped(string host, string sandbox, bool readOnly) =>
        new("MappedFolder",
            new XElement("HostFolder", host.TrimEnd(Path.DirectorySeparatorChar)),
            new XElement("SandboxFolder", sandbox),
            new XElement("ReadOnly", readOnly ? "true" : "false"));
}
