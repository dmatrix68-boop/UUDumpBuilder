using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using UUDumpBuilder.Core.Config;
using UUDumpBuilder.Core.Editions;
using UUDumpBuilder.Core.Pipeline;
using UUDumpBuilder.Core.Text;

// Die Tests vergleichen Texte; einige schalten die Sprache um. Darum nacheinander statt parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace UUDumpBuilder.Core.Tests;

/// <summary>Die übrigen Tests prüfen deutsche Texte – unabhängig von der Systemsprache des Testrechners.</summary>
internal static class TestLanguage
{
    [ModuleInitializer]
    internal static void UseGerman() => Localizer.SetLanguage(Localizer.German);
}

public partial class LocalizationTests
{
    [Fact]
    public void Beide_Sprachen_haben_dieselben_Schluessel()
    {
        var de = Localizer.GermanTexts.Keys.ToHashSet();
        var en = Localizer.EnglishTexts.Keys.ToHashSet();
        Assert.Empty(de.Except(en));
        Assert.Empty(en.Except(de));
    }

    [Fact]
    public void Platzhalter_stimmen_in_beiden_Sprachen_ueberein()
    {
        foreach (var (key, de) in Localizer.GermanTexts)
        {
            var en = Localizer.EnglishTexts[key];
            Assert.True(Placeholders(de).SetEquals(Placeholders(en)), $"{key}: „{de}“ ↔ „{en}“");
        }
    }

    [Fact]
    public void Alle_im_Code_und_in_XAML_verwendeten_Schluessel_existieren()
    {
        var src = Path.Combine(RepoRoot(), "src");
        var used = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
                     .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal))
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in UsedKeyRegex().Matches(text))
            {
                used.Add(m.Groups["k"].Value);
            }
        }

        Assert.NotEmpty(used);
        Assert.Empty(used.Where(k => !Localizer.GermanTexts.ContainsKey(k)).Order());
    }

    [Fact]
    public void Jede_Zusatz_Edition_hat_einen_Namen()
    {
        foreach (var v in VirtualEditions.All)
        {
            Assert.True(Localizer.GermanTexts.ContainsKey("edition-" + v.Code), v.Code);
        }
    }

    [Fact]
    public void Sprache_wird_normalisiert()
    {
        Assert.Equal("de", Localizer.Normalize("de-AT"));
        Assert.Equal("en", Localizer.Normalize("en-US"));
        Assert.Null(Localizer.Normalize("fr-FR"));
        Assert.Null(Localizer.Normalize(""));
        Assert.Equal("Abbrechen", Localizer.Get("de", "ui-cancel"));
        Assert.Equal("Cancel", Localizer.Get("en-GB", "ui-cancel"));
        Assert.Equal("unbekannter-schluessel", Localizer.Get("de", "unbekannter-schluessel"));
    }

    [Fact]
    public void Englische_Phasen_und_Schritte()
    {
        Localizer.SetLanguage(Localizer.English);
        try
        {
            Assert.Equal("Add WinRE to install.wim", ConverterPhaseTracker.PhaseTitle("=== Adding winre.wim to install.wim . . ."));
            Assert.Equal("Unmount image", ConverterPhaseTracker.PhaseTitle("Unmounting image"));
            Assert.Equal("install.wim → install.esd (ESD compression)",
                ConverterPhaseTracker.PhaseTitle("=== Converting install.wim to install.esd . . ."));

            var plan = ConverterPhaseTracker.Plan(new ConvertOptions { VirtualEditions = ["Enterprise", "Education"], CreateVirtualEditions = true });
            Assert.Equal("Check UUP info", plan[0].Title);
            Assert.Contains(plan, p => p.Title == "Create additional editions (2)");
            Assert.True(plan.Single(p => p.Title.StartsWith("Create additional")).Matches("Create edition: Enterprise"));

            Assert.Equal("Convert UUP → ISO", new ConverterStep().Title);
            Assert.Equal("Windows Pro for Workstations", VirtualEditions.All.Single(v => v.Code == "ProfessionalWorkstation").DisplayName);
            Assert.Equal("The working folder must not contain spaces (converter limitation).", BuildPlan.ValidateWorkDirectory(@"C:\A B"));
        }
        finally
        {
            Localizer.SetLanguage(Localizer.German);
        }
    }

    [Fact]
    public void Sandbox_startet_in_der_gewaehlten_Sprache()
    {
        var xml = Sandbox.WindowsSandbox.CreateConfiguration(new Sandbox.SandboxSettings
        {
            AppDirectory = @"C:\App", OutputDirectory = @"C:\Out", UiLanguage = "en",
        }, "UUDumpBuilder.exe");
        Assert.EndsWith("sandbox-state.json\" --lang en", System.Xml.Linq.XDocument.Parse(xml).Root!
            .Element("LogonCommand")!.Element("Command")!.Value);
    }

    private static HashSet<string> Placeholders(string text) =>
        PlaceholderRegex().Matches(text).Select(m => m.Value).ToHashSet();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "UUDumpBuilder.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("UUDumpBuilder.slnx nicht gefunden.");
    }

    // {0}, {1:N2} … sowie $1, $2 (Ersetzungen aus den Converter-Meldungen)
    [GeneratedRegex(@"\{\d+(?::[^}]*)?\}|\$\d")]
    private static partial Regex PlaceholderRegex();

    // Localizer.T("key" …), Localizer.Get(lang, "key" …), Localizer.T(x ? "a" : "b"), {l:Loc Key=key}
    [GeneratedRegex(@"(?:Localizer\.(?:T|Get)\([^)]*?""|Loc Key=|\? ""|: "")(?<k>(?:ui|api|step|workdir|files|download|aria2|tool|converter|convert|dism|wimlib|copyiso|demo|phase|pipeline)-[a-z0-9-]+)")]
    private static partial Regex UsedKeyRegex();
}
