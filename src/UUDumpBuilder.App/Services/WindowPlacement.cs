using System.IO;
using System.Text.Json;
using System.Windows;

namespace UUDumpBuilder.App.Services;

/// <summary>
/// Merkt sich Position, Größe und Maximiert-Zustand eines Fensters in
/// %LOCALAPPDATA%\UUDumpBuilder\window.json und stellt sie beim nächsten Start wieder her.
/// </summary>
public static class WindowPlacement
{
    private sealed record State(double Left, double Top, double Width, double Height, bool Maximized);

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UUDumpBuilder", "window.json");

    /// <summary>Im Konstruktor nach InitializeComponent aufrufen.</summary>
    public static void Attach(Window window)
    {
        Restore(window);
        window.Closing += (_, _) => Save(window);
    }

    private static void Restore(Window window)
    {
        try
        {
            if (!File.Exists(FilePath) || JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath)) is not { } s)
            {
                return;
            }

            if (s.Width < window.MinWidth || s.Height < window.MinHeight || !IsVisibleOnAnyScreen(s))
            {
                return; // z. B. Monitor abgezogen: Standardposition behalten
            }

            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = s.Left;
            window.Top = s.Top;
            window.Width = s.Width;
            window.Height = s.Height;
            if (s.Maximized)
            {
                // Erst nach dem Laden maximieren, damit das Fenster auf dem richtigen Monitor landet.
                window.SourceInitialized += (_, _) => window.WindowState = WindowState.Maximized;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Defekte oder gesperrte Datei: mit Standardwerten starten.
        }
    }

    private static void Save(Window window)
    {
        try
        {
            // RestoreBounds liefert auch im maximierten/minimierten Zustand die normale Größe.
            var b = window.WindowState == WindowState.Normal
                ? new Rect(window.Left, window.Top, window.Width, window.Height)
                : window.RestoreBounds;
            if (b.IsEmpty || b.Width <= 0 || b.Height <= 0)
            {
                return;
            }

            var state = new State(b.Left, b.Top, b.Width, b.Height, window.WindowState == WindowState.Maximized);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(state));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht kritisch.
        }
    }

    /// <summary>Mindestens 100×50 px der Titelleiste müssen auf dem virtuellen Bildschirm liegen.</summary>
    private static bool IsVisibleOnAnyScreen(State s)
    {
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var titleBar = new Rect(s.Left, s.Top, s.Width, 50);
        titleBar.Intersect(screen);
        return !titleBar.IsEmpty && titleBar.Width >= 100;
    }
}
