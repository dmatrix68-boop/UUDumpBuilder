using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using UUDumpBuilder.Core.Config;
using UUDumpBuilder.Core.Models;
using UUDumpBuilder.Core.Pipeline;
using UUDumpBuilder.Core.Text;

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
/// Startet UUDumpBuilder neu – mit Administratorrechten (UAC-Abfrage) oder für einen Sprachwechsel – und übergibt
/// die aktuelle Auswahl über %LOCALAPPDATA%\UUDumpBuilder\restart-state.json. Die Datei wird beim nächsten Start
/// gelesen und gelöscht. Die Sprache geht als Startargument „--lang“ mit.
/// </summary>
public static class AdminRestart
{
    private const string RestoreArgument = "--restore-selection";
    private const int ErrorCancelled = 1223; // Benutzer hat die UAC-Abfrage abgelehnt

    private static readonly string StateFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UUDumpBuilder", "restart-state.json");

    public static bool IsAdministrator { get; } = BuildPlan.IsAdministrator();

    /// <summary>
    /// Startet die App neu, mit <paramref name="elevate"/> per UAC mit Administratorrechten (ohne behält der neue
    /// Prozess die Rechte des aktuellen). Gibt false zurück, wenn der Start abgelehnt wurde oder fehlschlug –
    /// dann läuft die aktuelle Instanz einfach weiter.
    /// </summary>
    /// <param name="language">Sprache der neuen Instanz („de“/„en“).</param>
    public static bool TryRestart(SelectionState? state, bool elevate, string language, out string? error)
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
                Arguments = (state is null ? "" : RestoreArgument + " ") + $"{UiSettings.LanguageArgument} {language}",
                UseShellExecute = true,
                Verb = elevate ? "runas" : "",
                WorkingDirectory = AppContext.BaseDirectory,
            });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            DeleteState();
            error = Localizer.T("ui-admin-cancelled");
            return false;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException)
        {
            DeleteState();
            error = Localizer.T("ui-restart-failed", ex.Message);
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
