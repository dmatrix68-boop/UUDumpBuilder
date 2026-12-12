namespace UUDumpBuilder.Core.Models;

public enum Architecture
{
    Amd64,
    Arm64,
}

/// <summary>Release-Kanal wie auf uupdump.net. Der API-Wert steht in <see cref="ReleaseChannelExtensions.ToApiRing"/>.</summary>
public enum ReleaseChannel
{
    Retail,
    ReleasePreview,
    Beta,
    Dev,
    Canary,
}

public static class ReleaseChannelExtensions
{
    public static string ToApiRing(this ReleaseChannel channel) => channel switch
    {
        ReleaseChannel.Retail => "Retail",
        ReleaseChannel.ReleasePreview => "ReleasePreview",
        ReleaseChannel.Beta => "Beta",
        ReleaseChannel.Dev => "Dev",
        ReleaseChannel.Canary => "Canary",
        _ => "Retail",
    };

    public static string DisplayName(this ReleaseChannel channel) => channel switch
    {
        ReleaseChannel.Retail => "Public Release",
        ReleaseChannel.ReleasePreview => "Release Preview",
        ReleaseChannel.Beta => "Beta Channel",
        ReleaseChannel.Dev => "Experimental Channel",
        ReleaseChannel.Canary => "Future Platforms",
        _ => channel.ToString(),
    };

    public static string ToApiArch(this Architecture arch) => arch == Architecture.Arm64 ? "arm64" : "amd64";
}

/// <summary>Ein Build aus der UUP-dump-Datenbank.</summary>
public sealed record BuildInfo(string Uuid, string Title, string Build, string Arch, DateTimeOffset? Created);

public sealed record LanguageInfo(string Code, string DisplayName);

public sealed record EditionInfo(string Code, string DisplayName);

/// <summary>Eine Datei des UUP-Sets laut get.php.</summary>
public sealed record UupFile(string Name, string Sha1, long Size, string Url, DateTimeOffset? Expires);

public sealed record UupFileSet(string UpdateName, string Arch, string Build, IReadOnlyList<UupFile> Files)
{
    public long TotalSize => Files.Sum(f => f.Size);
}
