using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Models;
using UUDumpBuilder.Core.Pipeline;

namespace UUDumpBuilder.Core.Downloads;

/// <summary>Einstellungen für aria2 (Standardwerte wie im Originalskript von uupdump.net).</summary>
public sealed record Aria2Options(int MaxConcurrentDownloads = 5, int Split = 16, int MaxConnectionsPerServer = 16, int MaxTries = 5);

/// <summary>
/// Lädt eine Dateiliste mit aria2c. aria2 läuft als lokaler JSON-RPC-Server (nur 127.0.0.1, zufälliger Port
/// und Token); der Fortschritt wird zweimal pro Sekunde abgefragt. Vorhandene, vollständige Dateien werden per
/// SHA-1 geprüft und übersprungen – dadurch wirkt der Arbeitsordner als Cache.
/// </summary>
public sealed class Aria2Downloader(string aria2Path, Aria2Options? options = null)
{
    private readonly Aria2Options _options = options ?? new Aria2Options();

    /// <summary>Sprach- oder Skalierungspaket einer Store-App, z. B. „Paint_11.2601.440.0_language-de.msix“ oder „…_scale-150.appx“?</summary>
    public static bool IsResourcePackage(string fileName) =>
        fileName.Contains("_language-", StringComparison.OrdinalIgnoreCase)
        || fileName.Contains("_scale-", StringComparison.OrdinalIgnoreCase);

    public async Task DownloadAsync(
        IReadOnlyList<UupFile> files,
        string destination,
        ILogSink log,
        string? stepId,
        IProgress<StepProgress> progress,
        CancellationToken ct)
    {
        Directory.CreateDirectory(destination);
        var totalBytes = files.Sum(f => f.Size);
        var port = FreePort();
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

        var args = string.Join(' ',
            "--no-conf", "--enable-rpc", "--rpc-listen-all=false", $"--rpc-listen-port={port}", $"--rpc-secret={secret}",
            $"--stop-with-process={Environment.ProcessId}", "--async-dns=false",
            $"--dir=\"{destination}\"", $"--max-concurrent-downloads={_options.MaxConcurrentDownloads}",
            $"--split={_options.Split}", $"--max-connection-per-server={_options.MaxConnectionsPerServer}",
            $"--max-tries={_options.MaxTries}", "--retry-wait=3", "--continue=true", "--check-integrity=true",
            "--auto-file-renaming=false", "--allow-overwrite=true", "--remote-time=true",
            "--console-log-level=warn", "--summary-interval=0");

        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo(aria2Path, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        proc.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log.Log(LogLevel.Debug, "aria2", stepId, e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log.Log(LogLevel.Warning, "aria2", stepId, e.Data); };
        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = TimeSpan.FromSeconds(10) };
        var rpc = new Rpc(http, secret);
        try
        {
            await rpc.WaitUntilReadyAsync(proc, ct);
            log.Log(LogLevel.Info, "aria2", stepId,
                $"{files.Count} Dateien, {totalBytes / 1073741824.0:N2} GiB → {destination} (je {_options.MaxConcurrentDownloads} parallel, {_options.Split} Verbindungen)");

            var names = new Dictionary<string, string>();
            foreach (var f in files)
            {
                var opts = new JsonObject { ["out"] = f.Name };
                if (!string.IsNullOrEmpty(f.Sha1))
                {
                    opts["checksum"] = $"sha-1={f.Sha1}";
                }

                var gid = (await rpc.CallAsync("aria2.addUri", ct, new JsonArray(f.Url), opts))!.GetValue<string>();
                names[gid] = f.Name;
            }

            var reported = new HashSet<string>();
            var errors = new List<string>();
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (proc.HasExited)
                {
                    throw new InvalidOperationException($"aria2 wurde unerwartet beendet (Code {proc.ExitCode}).");
                }

                var keys = new JsonArray("gid", "status", "completedLength", "totalLength", "downloadSpeed", "errorMessage");
                var active = await rpc.CallAsync("aria2.tellActive", ct, keys.DeepClone());
                var waiting = await rpc.CallAsync("aria2.tellWaiting", ct, 0, 10000, keys.DeepClone());
                var stopped = await rpc.CallAsync("aria2.tellStopped", ct, 0, 10000, keys.DeepClone());

                long done = 0, speed = 0;
                foreach (var item in Items(active).Concat(Items(waiting)).Concat(Items(stopped)))
                {
                    done += Num(item, "completedLength");
                    speed += Num(item, "downloadSpeed");
                }

                foreach (var item in Items(stopped))
                {
                    var gid = item["gid"]!.GetValue<string>();
                    if (!reported.Add(gid))
                    {
                        continue;
                    }

                    var name = names.GetValueOrDefault(gid, gid);
                    if (item["status"]?.GetValue<string>() == "complete")
                    {
                        // Sprach- und Skalierungspakete der Store-Apps (Tausende winzige Dateien) nur im Debug-Log.
                        log.Log(IsResourcePackage(name) ? LogLevel.Debug : LogLevel.Info, "aria2", stepId,
                            $"✓ {name} ({Num(item, "totalLength") / 1048576.0:N1} MiB)");
                    }
                    else
                    {
                        var msg = item["errorMessage"]?.GetValue<string>() ?? "unbekannter Fehler";
                        errors.Add($"{name}: {msg}");
                        log.Log(LogLevel.Error, "aria2", stepId, $"✖ {name}: {msg}");
                    }
                }

                var fraction = totalBytes > 0 ? Math.Min(1, (double)done / totalBytes) : 0;
                progress.Report(new StepProgress(fraction,
                    $"{reported.Count}/{files.Count} Dateien · {done / 1073741824.0:N2} / {totalBytes / 1073741824.0:N2} GiB",
                    speed));

                if (reported.Count >= files.Count)
                {
                    if (errors.Count > 0)
                    {
                        throw new InvalidOperationException($"{errors.Count} Datei(en) konnten nicht geladen werden, z. B. {errors[0]}");
                    }

                    break;
                }

                await Task.Delay(500, ct);
            }
        }
        finally
        {
            try
            {
                await rpc.CallAsync("aria2.forceShutdown", CancellationToken.None);
                await proc.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token);
            }
            catch (Exception)
            {
                // aria2 läuft evtl. schon nicht mehr – sicherheitshalber beenden.
            }

            if (!proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
            }
        }
    }

    private static IEnumerable<JsonNode> Items(JsonNode? array) => array is JsonArray a ? a.OfType<JsonNode>() : [];

    private static long Num(JsonNode item, string key) =>
        long.TryParse(item[key]?.GetValue<string>(), out var v) ? v : 0;

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    /// <summary>Minimaler JSON-RPC-2.0-Client für aria2.</summary>
    private sealed class Rpc(HttpClient http, string secret)
    {
        private int _id;

        public async Task<JsonNode?> CallAsync(string method, CancellationToken ct, params JsonNode?[] parameters)
        {
            var p = new JsonArray($"token:{secret}");
            foreach (var x in parameters)
            {
                p.Add(x);
            }

            var body = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = Interlocked.Increment(ref _id).ToString(),
                ["method"] = method,
                ["params"] = p,
            };
            // Als fertiger String mit Content-Length senden: aria2 versteht keinen chunked Request-Body.
            using var content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            using var resp = await http.PostAsync("jsonrpc", content, ct);
            var json = await resp.Content.ReadFromJsonAsync<JsonObject>(ct)
                       ?? throw new InvalidOperationException($"aria2 {method}: leere Antwort");
            if (json["error"] is { } err)
            {
                throw new InvalidOperationException($"aria2 {method}: {err["message"]}");
            }

            return json["result"];
        }

        public async Task WaitUntilReadyAsync(Process proc, CancellationToken ct)
        {
            for (var i = 0; i < 50; i++)
            {
                if (proc.HasExited)
                {
                    throw new InvalidOperationException($"aria2 konnte nicht gestartet werden (Code {proc.ExitCode}).");
                }

                try
                {
                    await CallAsync("aria2.getVersion", ct);
                    return;
                }
                catch (HttpRequestException)
                {
                    await Task.Delay(100, ct);
                }
            }

            throw new TimeoutException("aria2 hat den RPC-Server nicht gestartet.");
        }
    }
}
