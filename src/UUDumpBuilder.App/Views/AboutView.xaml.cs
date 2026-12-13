using System.Reflection;
using System.Windows.Controls;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.App.Views;

/// <summary>Über UUDumpBuilder: Autor, Version, Links, Lizenzen, Mitwirkende (Aufbau wie in Win-ProfileKit).</summary>
public partial class AboutView : UserControl
{
    public sealed record Component(string Name, string License, string LinkText, string Url);

    public AboutView()
    {
        InitializeComponent();
        VersionText.Text = Localizer.T("ui-about-version", AppVersion);
        ThirdParty.ItemsSource = new Component[]
        {
            new(".NET / WPF", "MIT", "github.com/dotnet/wpf", "https://github.com/dotnet/wpf/blob/main/LICENSE.TXT"),
            new("WPF-UI", "MIT", "github.com/lepoco/wpfui", "https://github.com/lepoco/wpfui/blob/main/LICENSE"),
            new("CommunityToolkit.Mvvm", "MIT", "github.com/CommunityToolkit/dotnet", "https://github.com/CommunityToolkit/dotnet/blob/main/License.md"),
            new("wimlib", "LGPL-3.0+", "wimlib.net", "https://wimlib.net/"),
            new("ManagedWimLib", "LGPL-3.0", "github.com/ied206/ManagedWimLib", "https://github.com/ied206/ManagedWimLib"),
            new("ManagedDism (Microsoft.Dism)", "MIT", "github.com/jeffkl/ManagedDism", "https://github.com/jeffkl/ManagedDism/blob/main/LICENSE"),
            new("UUP dump (API, Converter)", "MIT", "git.uupdump.net/uup-dump", "https://git.uupdump.net/uup-dump"),
            new("aria2", "GPL-2.0", "github.com/aria2/aria2", "https://github.com/aria2/aria2/blob/master/COPYING"),
        };
    }

    /// <summary>Version der Oberfläche (beim Release aus dem Tag gesetzt), ohne Commit-Anhang.</summary>
    public static string AppVersion
    {
        get
        {
            var asm = typeof(AboutView).Assembly;
            var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                       ?? asm.GetName().Version?.ToString() ?? "?";
            var plus = info.IndexOf('+');
            return plus > 0 ? info[..plus] : info;
        }
    }
}
