using System.IO;
using System.Text.Json;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.App.Services;

/// <summary>
/// Einstellungen der Oberfläche in %LOCALAPPDATA%\UUDumpBuilder\settings.json (derzeit nur die Sprache).
/// </summary>
public sealed record UiSettings
{
    /// <summary>Startargument, mit dem Neustarts und die Windows-Sandbox die Sprache weitergeben (z. B. „--lang en“).</summary>
    public const string LanguageArgument = Core.Sandbox.WindowsSandbox.LanguageArgument;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UUDumpBuilder", "settings.json");

    /// <summary>„de“ oder „en“; null = Sprache des Systems.</summary>
    public string? Language { get; init; }

    public static UiSettings Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(FilePath)) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht kritisch: dann gilt beim nächsten Start wieder die Sprache des Systems.
        }
    }

    /// <summary>Sprache beim Start: Startargument „--lang“, sonst gespeicherte Einstellung, sonst Sprache des Systems.</summary>
    public static void ApplyLanguage(string[] args)
    {
        var i = Array.IndexOf(args, LanguageArgument);
        var fromArgs = i >= 0 && i + 1 < args.Length ? Localizer.Normalize(args[i + 1]) : null;
        Localizer.SetLanguage(fromArgs ?? Load().Language);
    }
}
