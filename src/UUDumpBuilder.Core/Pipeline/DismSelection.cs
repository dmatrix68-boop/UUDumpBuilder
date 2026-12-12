using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace UUDumpBuilder.Core.Pipeline;

/// <summary>
/// Steuert, welche DISM convert-UUP.cmd verwendet. Das Skript nimmt in „:checkadk“ die DISM eines installierten
/// Windows ADK. UUDumpBuilder ergänzt dort eine Abfrage der Umgebungsvariable <see cref="SwitchVariable"/>:
/// ist sie gesetzt, bleibt es bei der System-DISM. Ohne die Variable verhält sich das Skript wie im Original.
/// </summary>
public static class DismSelection
{
    public const string SwitchVariable = "UUDB_SYSTEM_DISM";

    private const string AdkCheck = "if exist \"%DandIRoot%\\%xOS%\\DISM\\dism.exe\" (";
    private const string PatchedAdkCheck = "if not defined " + SwitchVariable + " " + AdkCheck;

    // Batch-Dateien byteweise erhalten (ANSI/OEM, CRLF): Latin-1 bildet jedes Byte 1:1 ab.
    private static readonly Encoding ScriptEncoding = Encoding.Latin1;

    /// <summary>Ergänzt die Abfrage im Skript (einmalig). Gibt false zurück, wenn die Stelle nicht gefunden wurde.</summary>
    public static bool PatchScript(string scriptPath)
    {
        var text = File.ReadAllText(scriptPath, ScriptEncoding);
        var patched = Patch(text);
        if (patched is null)
        {
            return false;
        }

        if (!ReferenceEquals(patched, text))
        {
            File.WriteAllText(scriptPath, patched, ScriptEncoding);
        }

        return true;
    }

    /// <summary>Gepatchter Text, unveränderter Text (schon gepatcht) oder null (Stelle nicht gefunden).</summary>
    internal static string? Patch(string text)
    {
        if (text.Contains(PatchedAdkCheck, StringComparison.Ordinal))
        {
            return text;
        }

        var index = text.IndexOf(AdkCheck, StringComparison.Ordinal);
        if (index < 0 || text.IndexOf(AdkCheck, index + AdkCheck.Length, StringComparison.Ordinal) >= 0)
        {
            return null; // nicht vorhanden oder nicht eindeutig – lieber nichts ändern
        }

        return string.Concat(text.AsSpan(0, index), PatchedAdkCheck, text.AsSpan(index + AdkCheck.Length));
    }

    /// <summary>Version der System-DISM (System32).</summary>
    public static string? SystemDismVersion() =>
        FileVersion(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "dism.exe"));

    /// <summary>Version der DISM eines installierten Windows ADK, sonst null.</summary>
    public static string? AdkDismVersion()
    {
        var root = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows Kits\Installed Roots", "KitsRoot10", null) as string
                   ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Kits\Installed Roots", "KitsRoot10", null) as string;
        if (root is null)
        {
            return null;
        }

        var os = RuntimeInformation.OSArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            _ => "amd64",
        };
        return FileVersion(Path.Combine(root, "Assessment and Deployment Kit", "Deployment Tools", os, "DISM", "dism.exe"));
    }

    /// <summary>
    /// Produktversion statt Dateiversion: In der Windows-Sandbox meldet dism.exe als Dateiversion „6.2.…“,
    /// DISM selbst (und die Produktversion) aber „10.0.…“.
    /// </summary>
    private static string? FileVersion(string path) =>
        File.Exists(path) && FileVersionInfo.GetVersionInfo(path) is { } v
            ? v.ProductMajorPart > 0
                ? $"{v.ProductMajorPart}.{v.ProductMinorPart}.{v.ProductBuildPart}.{v.ProductPrivatePart}"
                : $"{v.FileMajorPart}.{v.FileMinorPart}.{v.FileBuildPart}.{v.FilePrivatePart}"
            : null;
}
