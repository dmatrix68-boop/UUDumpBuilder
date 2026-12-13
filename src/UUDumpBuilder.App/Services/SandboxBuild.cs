using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using UUDumpBuilder.Core.Sandbox;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.App.Services;

/// <summary>
/// Startet einen Build in der Windows-Sandbox: schreibt Zustand und .wsb-Datei in den Ausgabeordner auf dem Host
/// und öffnet die Sandbox. Dort startet UUDumpBuilder automatisch, baut auf der lokalen Sandbox-Platte und kopiert
/// das fertige ISO zurück in den Ausgabeordner.
/// </summary>
public static class SandboxBuild
{
    public const string ConfigFileName = "UUDumpBuilder-Sandbox.wsb";

    /// <param name="state">Aktuelle Auswahl auf dem Host.</param>
    /// <param name="hostOutputDirectory">Ordner auf dem Host für das ISO (der Arbeitsordner der Auswahl).</param>
    public static bool TryLaunch(SelectionState state, string hostOutputDirectory, int memoryMb, out string? error)
    {
        error = null;
        if (!WindowsSandbox.IsAvailable)
        {
            error = Localizer.T("ui-sandbox-missing");
            return false;
        }

        try
        {
            Directory.CreateDirectory(hostOutputDirectory);
            var name = WorkFolderName(state);
            var sandboxState = state with
            {
                WorkDirectory = WindowsSandbox.SandboxWorkDirectory(name),
                DownloadOnly = false,
                AutoStartBuild = true,
                OutputDirectory = WindowsSandbox.SandboxOutputDirectory,
                OutputDisplayPath = hostOutputDirectory,
            };
            File.WriteAllText(Path.Combine(hostOutputDirectory, WindowsSandbox.StateFileName), JsonSerializer.Serialize(sandboxState));

            var appDir = AppContext.BaseDirectory;
            var settings = new SandboxSettings
            {
                AppDirectory = appDir,
                OutputDirectory = hostOutputDirectory,
                DotnetRoot = WindowsSandbox.FindDotnetRoot(appDir),
                MemoryMb = memoryMb,
                UiLanguage = Localizer.Language,
            };
            var wsb = Path.Combine(hostOutputDirectory, ConfigFileName);
            File.WriteAllText(wsb, WindowsSandbox.CreateConfiguration(settings, Path.GetFileName(Environment.ProcessPath!)));

            Process.Start(new ProcessStartInfo { FileName = wsb, UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            error = Localizer.T("ui-sandbox-failed", ex.Message);
            return false;
        }
    }

    /// <summary>Ordnername in der Sandbox nach dem Build, z. B. „26320.10137_amd64_de-de“ (wie der Standard-Arbeitsordner).</summary>
    internal static string WorkFolderName(SelectionState state)
    {
        var name = $"{state.Build.Build}_{state.Build.Arch}_{state.Language ?? "xx-xx"}";
        foreach (var c in Path.GetInvalidFileNameChars().Append(' '))
        {
            name = name.Replace(c, '_');
        }

        return name;
    }

    /// <summary>In der Sandbox: liest die übergebene Auswahl (Startargument --sandbox-state &lt;Datei&gt;) und löscht die Datei.</summary>
    public static SelectionState? TakeState()
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, WindowsSandbox.StateArgument);
        if (i < 0 || i + 1 >= args.Length || !File.Exists(args[i + 1]))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<SelectionState>(File.ReadAllText(args[i + 1]));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            try
            {
                File.Delete(args[i + 1]);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // egal
            }
        }
    }
}
