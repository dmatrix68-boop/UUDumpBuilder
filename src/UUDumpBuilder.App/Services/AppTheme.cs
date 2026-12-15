using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace UUDumpBuilder.App.Services;

/// <summary>
/// Farbschema der Oberfläche: Systemstandard, Hell oder Dunkel. Gilt sofort, ohne Neustart.
/// Bei „Systemstandard“ folgt die App einem Wechsel in den Windows-Einstellungen.
/// </summary>
public static class AppTheme
{
    public const string SystemDefault = "system";
    public const string Light = "light";
    public const string Dark = "dark";

    private static Window? _watched;

    /// <summary>„light“ oder „dark“; alles andere (auch null) bedeutet Systemstandard.</summary>
    public static string Normalize(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        Light => Light,
        Dark => Dark,
        _ => SystemDefault,
    };

    /// <summary>
    /// Wendet das Farbschema an. Vor dem ersten Fenster ohne <paramref name="window"/> aufrufen;
    /// mit geladenem Hauptfenster wird bei „Systemstandard“ zusätzlich auf Wechsel in Windows gehört.
    /// </summary>
    public static void Apply(string? mode, Window? window = null)
    {
        if (Normalize(mode) == SystemDefault)
        {
            ApplicationThemeManager.ApplySystemTheme();
            if (window is { IsLoaded: true } && _watched is null)
            {
                SystemThemeWatcher.Watch(window, WindowBackdropType.Mica);
                _watched = window;
            }

            return;
        }

        if (_watched is not null)
        {
            SystemThemeWatcher.UnWatch(_watched);
            _watched = null;
        }

        ApplicationThemeManager.Apply(Normalize(mode) == Light ? ApplicationTheme.Light : ApplicationTheme.Dark, WindowBackdropType.Mica);
    }
}
