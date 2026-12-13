using System.Windows.Markup;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.App;

/// <summary>
/// Zweisprachige Texte in XAML über den gemeinsamen <see cref="Localizer"/>: <c>Text="{l:Loc Key=ui-nav-about}"</c>.
/// Die Sprache wird beim Start gesetzt (App.OnStartup); ein Wechsel gilt nach einem Neustart.
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class Loc : MarkupExtension
{
    public Loc()
    {
    }

    public Loc(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) => Localizer.T(Key);
}
