using System.IO;
using System.Windows;
using System.Windows.Threading;
using UUDumpBuilder.App.Services;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.App;

public partial class App : Application
{
    public static readonly string CrashLog = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UUDumpBuilder", "crash.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        // Sprache vor dem ersten Fenster setzen: die Texte in XAML ({l:Loc …}) werden beim Laden gelesen.
        UiSettings.ApplyLanguage(e.Args);

        // Farbschema vor dem ersten Fenster anwenden, damit es nicht erst dunkel erscheint und dann umschaltet.
        AppTheme.Apply(UiSettings.Load().Theme);

        // Unbehandelte Fehler protokollieren statt die App still zu beenden.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => WriteCrash("AppDomain", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteCrash("Task", args.Exception);
            args.SetObserved();
        };
        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrash("UI", e.Exception);
        MessageBox.Show(
            Localizer.T("ui-crash", e.Exception.Message, CrashLog),
            "UUDumpBuilder", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void WriteCrash(string source, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLog)!);
            File.AppendAllText(CrashLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{source}] {ex}\r\n\r\n");
        }
        catch (IOException)
        {
            // Protokoll ist nicht kritisch.
        }
    }
}
