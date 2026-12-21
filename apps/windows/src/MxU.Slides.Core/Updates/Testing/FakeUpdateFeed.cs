using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace MxU.Slides.Core.Updates.Testing;

/// <summary>
/// A stand-in for GitHub's releases, on this PC (real HTTP on 127.0.0.1), for the unit tests and
/// the app's self-test. It answers the releases list the way GitHub does, hands out files with
/// "carry on from byte N" (Range) support, sends the zip through a redirect as GitHub does, and can
/// cut a download short once to show a broken connection is resumed. Nothing here talks to GitHub.
/// </summary>
public sealed class FakeUpdateFeed : IDisposable
{
    private readonly HttpListener listener = new();
    private readonly Lock gate = new();
    private readonly List<string> releases = [];
    private readonly Dictionary<string, byte[]> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Path, string? Range, string? UserAgent)> requests = [];

    public FakeUpdateFeed()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Root = new Uri($"http://127.0.0.1:{port}/");
        listener.Prefixes.Add(Root.ToString());
        listener.Start();
        _ = Task.Run(Serve);
    }

    public Uri Root { get; }

    /// <summary>The releases list's address: what the app's feed setting points at.</summary>
    public Uri Feed => new(Root, "repos/test/mxu-slides/releases?per_page=10");

    /// <summary>When set, the next zip download stops after this many bytes (a lost connection).</summary>
    public long? CutNextDownloadAt { get; set; }

    /// <summary>Every request: path, its Range header, and its User-Agent.</summary>
    public IReadOnlyList<(string Path, string? Range, string? UserAgent)> Requests
    {
        get { lock (gate) return [.. requests]; }
    }

    /// <summary>
    /// Publishes a Windows release with this zip: its update.json is made to match (size and
    /// SHA-256), unless <paramref name="lieAboutHash"/> asks for a wrong fingerprint.
    /// </summary>
    public UpdateManifest AddRelease(string version, byte[] zip, string notes = "Made-up notes.", bool draft = false, bool prerelease = false,
        string tagPrefix = ReleaseFeed.TagPrefix, bool lieAboutHash = false, string zipName = "MxU-Slides-Windows-win-x64.zip")
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(zip));
        if (lieAboutHash) sha = new string('0', 64);
        var manifest = JsonSerializer.Serialize(new { version, zip = zipName, size = zip.LongLength, sha256 = sha, notes, minWindows = "10.0.19041" });
        var tag = tagPrefix + version;
        lock (gate)
        {
            files[$"{tag}/{zipName}"] = zip;
            files[$"{tag}/update.json"] = System.Text.Encoding.UTF8.GetBytes(manifest);
            releases.Add(JsonSerializer.Serialize(new
            {
                tag_name = tag, draft, prerelease, html_url = new Uri(Root, $"releases/{tag}").ToString(),
                assets = new object[]
                {
                    // The zip goes through a redirect, as GitHub's downloads do (github.com → objects.githubusercontent.com).
                    new { name = zipName, size = zip.LongLength, browser_download_url = new Uri(Root, $"download/{tag}/{zipName}").ToString() },
                    new { name = "update.json", size = manifest.Length, browser_download_url = new Uri(Root, $"assets/{tag}/update.json").ToString() },
                },
            }));
        }
        return ReleaseFeed.ParseManifest(manifest);
    }

    private async Task Serve()
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
            _ = Task.Run(() => Answer(context));
        }
    }

    private void Answer(HttpListenerContext context)
    {
        var path = context.Request.Url!.AbsolutePath.TrimStart('/');
        var response = context.Response;
        lock (gate) requests.Add((path, context.Request.Headers["Range"], context.Request.UserAgent));
        try
        {
            if (path.EndsWith("/releases", StringComparison.Ordinal))
            {
                string list;
                lock (gate) list = "[" + string.Join(",", releases) + "]";
                Write(response, 200, System.Text.Encoding.UTF8.GetBytes(list), "application/json");
                return;
            }
            if (path.StartsWith("download/", StringComparison.Ordinal))
            {
                response.StatusCode = 302;
                response.RedirectLocation = new Uri(Root, "assets/" + path["download/".Length..]).ToString();
                response.Close();
                return;
            }
            byte[]? body = null;
            if (path.StartsWith("assets/", StringComparison.Ordinal)) lock (gate) files.TryGetValue(path["assets/".Length..], out body);
            if (body is null)
            {
                Write(response, 404, [], "text/plain");
                return;
            }
            var from = 0L;
            if (context.Request.Headers["Range"] is { } range && range.StartsWith("bytes=", StringComparison.Ordinal)
                && long.TryParse(range["bytes=".Length..].TrimEnd('-'), out var start) && start < body.Length)
            {
                from = start;
                response.StatusCode = 206;
                response.AddHeader("Content-Range", $"bytes {start}-{body.Length - 1}/{body.Length}");
            }
            else response.StatusCode = 200;
            var cut = path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? TakeCut() : null;
            response.ContentType = "application/octet-stream";
            response.ContentLength64 = body.Length - from;
            if (cut is { } at)
            {
                response.OutputStream.Write(body, (int)from, (int)Math.Min(at, body.Length - from));
                response.OutputStream.Flush();
                response.Abort(); // the connection drops mid-file
                return;
            }
            response.OutputStream.Write(body, (int)from, (int)(body.Length - from));
            response.Close();
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException or InvalidOperationException)
        {
        }
    }

    private long? TakeCut()
    {
        lock (gate)
        {
            var cut = CutNextDownloadAt;
            CutNextDownloadAt = null;
            return cut;
        }
    }

    private static void Write(HttpListenerResponse response, int status, byte[] body, string type)
    {
        response.StatusCode = status;
        response.ContentType = type;
        response.ContentLength64 = body.Length;
        response.OutputStream.Write(body);
        response.Close();
    }

    /// <summary>A tiny stand-in release zip: an "MxUSlides.exe" (just text) and a Fonts folder, as the real zip has.</summary>
    public static byte[] MakeZip(string version, bool withExe = true)
    {
        using var memory = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(memory, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string text)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
            if (withExe) Add(UpdateApplier.ExeName, $"stand-in app {version}");
            Add("Fonts/OFL.txt", "font licence");
            Add("LICENSE.md", "licence " + version);
        }
        return memory.ToArray();
    }

    public void Dispose()
    {
        try { listener.Stop(); listener.Close(); }
        catch (ObjectDisposedException) { }
    }
}
