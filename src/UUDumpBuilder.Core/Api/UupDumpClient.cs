using System.Globalization;
using System.Net;
using System.Text.Json;
using UUDumpBuilder.Core.Models;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.Core.Api;

public sealed class UupDumpApiException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
}

/// <summary>
/// Client für die öffentliche JSON-API von UUP dump (https://api.uupdump.net, Repo uup-dump/json-api).
/// Alle Antworten liegen unter dem Schlüssel "response".
/// </summary>
public sealed class UupDumpClient
{
    public static readonly Uri DefaultBaseAddress = new("https://api.uupdump.net/");

    private readonly HttpClient _http;

    public UupDumpClient(HttpClient? http = null)
    {
        _http = http ?? new HttpClient();
        _http.BaseAddress ??= DefaultBaseAddress;
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("UUDumpBuilder/0.1");
        }
    }

    /// <summary>Bekannte Builds aus der Datenbank (listid.php).</summary>
    public async Task<IReadOnlyList<BuildInfo>> ListBuildsAsync(string? search = null, CancellationToken ct = default)
    {
        var query = new Dictionary<string, string?> { ["search"] = search, ["sortByDate"] = "1" };
        using var doc = await GetAsync("listid.php", query, ct);
        var builds = doc.RootElement.GetProperty("response").GetProperty("builds");
        return ParseBuilds(builds);
    }

    /// <summary>
    /// Aktuelle Builds eines Kanals. Die JSON-API (0.2.3) bildet die Kanäle der Website nicht 1:1 ab
    /// (geprüft am 12.12.2026), deshalb je Kanal ein eigener Weg:
    /// <list type="bullet">
    /// <item>Public Release, Release Preview, Beta: fetchupd.php mit Basis-Build 25H2 (sonst kommen Insider-Builds).</item>
    /// <item>Experimental: fetchupd.php liefert hier Future-Platforms-Builds (29xxx). Stattdessen der höchste
    /// Insider-Build unter 29000 aus der Datenbank – so wie uupdump.net ihn anzeigt (z. B. 26340).</item>
    /// <item>Future Platforms: fetchupd.php ring=Dev ohne Basis-Build.</item>
    /// </list>
    /// Nebenpakete (OOBE, KB, .NET) werden aussortiert.
    /// </summary>
    public async Task<IReadOnlyList<BuildInfo>> FetchLatestAsync(ReleaseChannel channel, Architecture arch, CancellationToken ct = default)
    {
        if (channel == ReleaseChannel.Dev)
        {
            var insider = (await ListBuildsAsync("Insider Preview", ct))
                .Where(b => b.Arch.Equals(arch.ToApiArch(), StringComparison.OrdinalIgnoreCase)
                            && !IsSupplementalPackage(b.Title)
                            && Major(b.Build) is >= 26000 and < 28000) // 28xxx = 26H1-Linie, 29xxx = Future Platforms
                .ToList();
            return PickExperimental(insider).ToList();
        }

        return await FetchFromWindowsUpdateAsync(channel, arch, ct);
    }

    /// <summary>
    /// Experimental = unter den aktuellen Insider-Builds (höchstens 21 Tage älter als der neueste) die höchste
    /// Build-Nummer. Nur nach Datum wäre es oft der Beta-Build (gleicher Tag, z. B. 26320), nur nach Nummer
    /// ein alter Zweig (z. B. 28120).
    /// </summary>
    internal static IEnumerable<BuildInfo> PickExperimental(IReadOnlyList<BuildInfo> insider)
    {
        if (insider.Count == 0)
        {
            return [];
        }

        var newest = insider.Max(b => b.Created ?? DateTimeOffset.MinValue);
        return SortByBuild(insider.Where(b => (b.Created ?? DateTimeOffset.MinValue) >= newest.AddDays(-21))).Take(10);
    }

    private async Task<IReadOnlyList<BuildInfo>> FetchFromWindowsUpdateAsync(ReleaseChannel channel, Architecture arch, CancellationToken ct)
    {
        var query = new Dictionary<string, string?>
        {
            ["arch"] = arch.ToApiArch(),
            ["ring"] = channel == ReleaseChannel.Canary ? "Dev" : channel.ToApiRing(),
            ["build"] = channel == ReleaseChannel.Canary ? null : "26200.1",
        };
        using var doc = await GetAsync("fetchupd.php", query, ct);
        var r = doc.RootElement.GetProperty("response");
        var updates = r.GetProperty("updateArray").EnumerateArray()
            .Select(u => new BuildInfo(
                Str(u, "updateId") ?? "",
                Str(u, "updateTitle") ?? "",
                Str(u, "foundBuild") ?? "",
                Str(u, "arch") ?? arch.ToApiArch(),
                null))
            .Where(b => !IsSupplementalPackage(b.Title));
        return SortByBuild(updates).ToList();
    }

    /// <summary>Sucht alle Builds einer Version (Build-Präfix, Client/Server, Architektur), neueste zuerst.</summary>
    public async Task<IReadOnlyList<BuildInfo>> ListVersionAsync(VersionPreset preset, Architecture arch, CancellationToken ct = default)
    {
        var builds = await ListBuildsAsync(preset.BuildPrefix, ct);
        return SortByBuild(builds.Where(b => preset.Matches(b)
                                             && b.Arch.Equals(arch.ToApiArch(), StringComparison.OrdinalIgnoreCase)
                                             && !IsSupplementalPackage(b.Title)))
            .ToList();
    }

    private static IEnumerable<BuildInfo> SortByBuild(IEnumerable<BuildInfo> builds) =>
        builds.OrderByDescending(b => Version.TryParse(b.Build, out var v) ? v : new Version(0, 0));

    private static int Major(string build) => int.TryParse(build.Split('.')[0], out var m) ? m : 0;

    /// <summary>Einzelpakete (OOBE, KB-Updates, .NET, Experience Pack) sind keine vollständigen Builds für ein ISO.</summary>
    internal static bool IsSupplementalPackage(string title) =>
        title.Contains("OOBE", StringComparison.OrdinalIgnoreCase)
        || title.Contains(".NET", StringComparison.OrdinalIgnoreCase)
        || title.Contains("Experience Pack", StringComparison.OrdinalIgnoreCase)
        || System.Text.RegularExpressions.Regex.IsMatch(title, @"\bKB\d{6,}\b");

    /// <summary>Verfügbare Sprachen eines Builds (listlangs.php).</summary>
    public async Task<IReadOnlyList<LanguageInfo>> ListLanguagesAsync(string buildId, CancellationToken ct = default)
    {
        using var doc = await GetAsync("listlangs.php", new() { ["id"] = buildId }, ct);
        var r = doc.RootElement.GetProperty("response");
        return ParseCodeList(r, "langList", "langFancyNames").Select(t => new LanguageInfo(t.Code, t.Name)).ToList();
    }

    /// <summary>Verfügbare Basis-Editionen eines Builds in einer Sprache (listeditions.php).</summary>
    public async Task<IReadOnlyList<EditionInfo>> ListEditionsAsync(string buildId, string lang, CancellationToken ct = default)
    {
        using var doc = await GetAsync("listeditions.php", new() { ["id"] = buildId, ["lang"] = lang }, ct);
        var r = doc.RootElement.GetProperty("response");
        return ParseCodeList(r, "editionList", "editionFancyNames").Select(t => new EditionInfo(t.Code, t.Name)).ToList();
    }

    /// <summary>Dateiliste eines UUP-Sets (get.php). Editionen werden mit ";" verbunden.</summary>
    public async Task<UupFileSet> GetFilesAsync(string buildId, string lang, IEnumerable<string> editions, CancellationToken ct = default)
    {
        var query = new Dictionary<string, string?>
        {
            ["id"] = buildId,
            ["lang"] = lang,
            ["edition"] = string.Join(';', editions),
        };
        using var doc = await GetAsync("get.php", query, ct);
        var r = doc.RootElement.GetProperty("response");
        var files = new List<UupFile>();
        if (r.TryGetProperty("files", out var filesEl) && filesEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var f in filesEl.EnumerateObject())
            {
                var v = f.Value;
                files.Add(new UupFile(
                    f.Name,
                    Str(v, "sha1") ?? "",
                    Long(v, "size"),
                    Str(v, "url") ?? "",
                    Long(v, "expire") is var exp and > 0 ? DateTimeOffset.FromUnixTimeSeconds(exp) : null));
            }
        }

        return new UupFileSet(Str(r, "updateName") ?? "", Str(r, "arch") ?? "", Str(r, "build") ?? "", files);
    }

    /// <summary>Mindestabstand zwischen zwei Anfragen (die API sperrt schnelle Folgeaufrufe mit USER_RATE_LIMITED).</summary>
    public TimeSpan MinInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Wartezeiten für Wiederholungen nach einem Rate-Limit.</summary>
    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30)];

    /// <summary>Meldet Wartezeiten wegen Rate-Limit (für Log/Status).</summary>
    public event Action<string>? Waiting;

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTimeOffset _lastRequest = DateTimeOffset.MinValue;

    private async Task<JsonDocument> GetAsync(string endpoint, Dictionary<string, string?> query, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await GetOnceAsync(endpoint, query, ct);
            }
            catch (UupDumpApiException ex) when (IsRateLimit(ex) && attempt < RetryDelays.Count)
            {
                var delay = RetryDelays[attempt];
                Waiting?.Invoke(Localizer.T("api-rate-limit-retry", endpoint, delay.TotalSeconds, attempt + 1, RetryDelays.Count));
                await Task.Delay(delay, ct);
            }
        }
    }

    internal static bool IsRateLimit(UupDumpApiException ex) =>
        ex.Status == HttpStatusCode.TooManyRequests || ex.Message.Contains("RATE_LIMIT", StringComparison.OrdinalIgnoreCase);

    private async Task<JsonDocument> GetOnceAsync(string endpoint, Dictionary<string, string?> query, CancellationToken ct)
    {
        var qs = string.Join('&', query
            .Where(kv => !string.IsNullOrEmpty(kv.Value))
            .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}"));
        var url = qs.Length > 0 ? $"{endpoint}?{qs}" : endpoint;

        HttpResponseMessage resp;
        await Gate.WaitAsync(ct);
        try
        {
            var wait = _lastRequest + MinInterval - DateTimeOffset.Now;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, ct);
            }

            resp = await _http.GetAsync(url, ct);
            _lastRequest = DateTimeOffset.Now;
        }
        finally
        {
            Gate.Release();
        }

        using var responseScope = resp;
        var body = await resp.Content.ReadAsStringAsync(ct);
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw new UupDumpApiException(Localizer.T("api-invalid-response", endpoint, (int)resp.StatusCode), resp.StatusCode);
        }

        if (!resp.IsSuccessStatusCode || (doc.RootElement.TryGetProperty("response", out var r) && r.TryGetProperty("error", out _)))
        {
            var err = doc.RootElement.TryGetProperty("response", out var rr) ? Str(rr, "error") : null;
            doc.Dispose();
            var hint = resp.StatusCode == HttpStatusCode.TooManyRequests ? Localizer.T("api-rate-limit-hint") : "";
            throw new UupDumpApiException($"{endpoint}: {err ?? resp.ReasonPhrase}{hint}", resp.StatusCode);
        }

        return doc;
    }

    internal static IReadOnlyList<BuildInfo> ParseBuilds(JsonElement builds)
    {
        IEnumerable<JsonElement> items = builds.ValueKind switch
        {
            JsonValueKind.Array => builds.EnumerateArray(),
            JsonValueKind.Object => builds.EnumerateObject().Select(p => p.Value),
            _ => [],
        };

        return items.Select(b => new BuildInfo(
                Str(b, "uuid") ?? "",
                Str(b, "title") ?? "",
                Str(b, "build") ?? "",
                Str(b, "arch") ?? "",
                Long(b, "created") is var c and > 0 ? DateTimeOffset.FromUnixTimeSeconds(c) : null))
            .ToList();
    }

    private static IEnumerable<(string Code, string Name)> ParseCodeList(JsonElement r, string listKey, string namesKey)
    {
        r.TryGetProperty(namesKey, out var names);
        if (!r.TryGetProperty(listKey, out var list))
        {
            yield break;
        }

        foreach (var item in list.EnumerateArray())
        {
            var code = item.GetString() ?? "";
            var name = names.ValueKind == JsonValueKind.Object && names.TryGetProperty(code, out var n) ? n.GetString() ?? code : code;
            yield return (code, name);
        }
    }

    private static string? Str(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;

    private static long Long(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v))
        {
            return 0;
        }

        return v.ValueKind switch
        {
            JsonValueKind.Number => v.TryGetInt64(out var l) ? l : 0,
            JsonValueKind.String => long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : 0,
            _ => 0,
        };
    }
}
