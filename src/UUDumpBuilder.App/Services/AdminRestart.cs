using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using UUDumpBuilder.Core.Config;
using UUDumpBuilder.Core.Models;
using UUDumpBuilder.Core.Pipeline;

namespace UUDumpBuilder.App.Services;

/// <summary>Die Auswahl des Assistenten, damit sie einen Neustart übersteht.</summary>
public sealed record SelectionState
{
    public required BuildInfo Build { get; init; }
    public string? Language { get; init; }
    public List<string> Editions { get; init; } = [];
    public List<string> VirtualEditions { get; init; } = [];
    public ConvertOptions Options { get; init; } = new();
    public string WorkDirectory { get; init; } = @"C:\UUDumpBuilder";
    public bool DownloadOnly { get; init; }
    public bool IsArm64 { get; init; }

    /// <summary>Nach dem Neustart den Build sofort starten.</summary>
    public bool AutoStartBuild { get; init; }

    /// <summary>Wohin das fertige ISO kopiert wird (Build in der Windows-Sandbox), sonst null.</summary>
    public string? OutputDirectory { get; init; }

    /// <summary>Wie der Ausgabeordner auf dem Host heißt (nur zur Anzeige im Livelog).</summary>
    public string? OutputDisplayPath { get; init; }
}

/// <summary>
/// Startet UUDumpBuilder mit Administratorrechten neu (UAC-Abfrage) und übergibt die aktuelle Auswahl
/// über %LOCALAPPDATA%\UUDumpBuilder\restart-state.json. Die Datei wird beim nächsten Start gelesen und gelöscht.
/// </summary>
public static class AdminRestart
{
    private const string RestoreArgument = "--restore-selection";
    private const int ErrorCancelled = 1223; // Benutzer hat die UAC-Abfrage abgelehnt

    private static readonly string StateFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UUDumpBuilder", "restart-state.json");

    public static bool IsAdministrator { get; } = BuildPlan.IsAdministrator();

    /// <summary>
    /// Fragt per UAC nach Administratorrechten und startet die App neu. Gibt false zurück, wenn der Start
    /// abgelehnt wurde oder fehlschlug – dann läuft die aktuelle Instanz einfach weiter.
    /// </summary>
    public static bool TryRestartElevated(SelectionState? state, out string? error)
    {
        error = null;
        try
        {
            if (state is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
                File.WriteAllText(StateFile, JsonSerializer.Serialize(state));
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = Environment.ProcessPath!,
                Arguments = state is null ? "" : RestoreArgument,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory,
            });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            DeleteState();
            error = "Die Administratorabfrage wurde abgebrochen.";
            return false;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException)
        {
            DeleteState();
            error = $"Neustart nicht möglich: {ex.Message}";
            return false;
        }

        // Fensterposition wird beim Schließen gespeichert (WindowPlacement), dann beenden.
        Application.Current.MainWindow?.Close();
        Application.Current.Shutdown();
        return true;
    }

    /// <summary>Liest die beim Neustart übergebene Auswahl (nur mit dem Startargument) und löscht die Datei.</summary>
    public static SelectionState? TakePendingState()
    {
        if (!Environment.GetCommandLineArgs().Contains(RestoreArgument) || !File.Exists(StateFile))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<SelectionState>(File.ReadAllText(StateFile));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            DeleteState();
        }
    }

    private static void DeleteState()
    {
        try
        {
            File.Delete(StateFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // egal
        }
    }
}
