using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace MxU.Slides.Core.Updates;

/// <summary>How far a download has got.</summary>
public readonly record struct DownloadProgress(long Done, long Total)
{
    public double Fraction => Total > 0 ? Math.Clamp((double)Done / Total, 0, 1) : 0;
}

/// <summary>
/// Talks to the release feed: is there a newer version, and fetching its zip. Nothing personal is
/// sent: no sign-in, no key, just a plain name for the app as GitHub asks every caller to give.
/// Every hop of a redirect is checked against <see cref="UpdateSource.Allows"/>, so a download
/// can't be steered to some other site. The zip's size and SHA-256 are checked before it's used.
/// </summary>
public sealed class UpdateClient : IDisposable
{
    public const string UserAgent = "MxU-Slides-Windows-Updater";
    private const int MaxRedirects = 5;

    private readonly HttpClient http;

    public UpdateClient(UpdateSource source, HttpMessageHandler? handler = null)
    {
        Source = source;
        // Redirects are followed by hand (see Send), so each address is checked first.
        http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All }, disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan, // a 200 MB download takes a while; each step has its own limit
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
    }

    public UpdateSource Source { get; }

    /// <summary>How long the check may take before it gives up (it runs in the background anyway).</summary>
    public TimeSpan CheckTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The newest Windows release, if it's newer than <paramref name="current"/>; else null.
    /// Throws <see cref="UpdateException"/> (or an HTTP error) when the feed can't be read.
    /// </summary>
    public async Task<UpdateOffer?> CheckAsync(AppVersion current, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(CheckTimeout);
        var list = await GetTextAsync(Source.Feed, limit.Token, json: true).ConfigureAwait(false);
        if (ReleaseFeed.Newest(list) is not { } release || release.Version <= current) return null;
        var manifestJson = await GetTextAsync(release.Asset(ReleaseFeed.ManifestAsset)!.Url, limit.Token, json: false).ConfigureAwait(false);
        var manifest = ReleaseFeed.ParseManifest(manifestJson);
        if (manifest.Version != release.Version)
            throw new UpdateException($"The release {release.Tag} says it holds version {manifest.Version}: it's been left alone.");
        var zip = release.Asset(manifest.Zip) ?? throw new UpdateException($"The release {release.Tag} has no {manifest.Zip} to download.");
        return new UpdateOffer(release, manifest, zip);
    }

    private async Task<string> GetTextAsync(Uri url, CancellationToken cancel, bool json)
    {
        using var response = await SendAsync(url, null, cancel, json).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new UpdateException($"The update site answered {(int)response.StatusCode} {response.ReasonPhrase}.");
        return await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Downloads the offer's zip into <paramref name="folder"/>, showing progress, and checks it.
    /// A download cut short (Cancel, a lost connection) is kept as <c>.part</c> and carried on
    /// from where it stopped next time; when the server won't carry on, it starts again cleanly.
    /// A zip whose size or fingerprint is wrong is deleted, and an <see cref="UpdateException"/> says so.
    /// </summary>
    public async Task<string> DownloadAsync(UpdateOffer offer, string folder, IProgress<DownloadProgress>? progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(folder);
        var manifest = offer.Manifest;
        var file = Path.Combine(folder, manifest.Zip);
        var part = file + ".part";
        // Already fetched (an earlier Update now that was refused later, say): use it if it checks out.
        if (File.Exists(file))
        {
            if (await OwnThread(() => VerifyProblem(file, manifest.Size, manifest.Sha256)).ConfigureAwait(false) is null) return file;
            File.Delete(file);
        }
        var have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (have > manifest.Size)
        {
            File.Delete(part);
            have = 0;
        }
        if (have < manifest.Size)
        {
            using var response = await SendAsync(offer.Zip.Url, have > 0 ? have : null, cancel, json: false).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new UpdateException($"The download didn't start: the site answered {(int)response.StatusCode} {response.ReasonPhrase}.");
            // 206 carries on from where the last try stopped; 200 is the whole file again.
            var append = have > 0 && response.StatusCode == HttpStatusCode.PartialContent;
            if (!append) have = 0;
            await using var body = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            await using (var output = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 16];
                var lastReport = 0L;
                progress?.Report(new DownloadProgress(have, manifest.Size));
                int read;
                while ((read = await body.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    have += read;
                    if (have > manifest.Size) break; // more than promised: caught by the check below
                    if (have - lastReport >= 1 << 20 || have == manifest.Size)
                    {
                        lastReport = have;
                        progress?.Report(new DownloadProgress(have, manifest.Size));
                    }
                }
            }
        }
        File.Move(part, file, overwrite: true);
        if (await OwnThread(() => VerifyProblem(file, manifest.Size, manifest.Sha256)).ConfigureAwait(false) is { } problem)
        {
            File.Delete(file);
            throw new UpdateException($"The download didn't match the release ({problem}), so it was deleted and nothing was changed. Try again later.");
        }
        return file;
    }

    /// <summary>Why a downloaded file isn't the one the release describes ("wrong size", "wrong fingerprint"), or null when it is.</summary>
    public static string? VerifyProblem(string path, long size, string sha256)
    {
        var info = new FileInfo(path);
        if (!info.Exists) return "the file is missing";
        if (info.Length != size) return $"wrong size: {info.Length:N0} bytes, not {size:N0}";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        var hash = Convert.ToHexStringLower(SHA256.HashData(stream));
        return string.Equals(hash, sha256.Trim(), StringComparison.OrdinalIgnoreCase) ? null : "wrong SHA-256 fingerprint";
    }

    // Hashing 200 MB takes a few seconds: on a thread of its own, leaving the shared pool (which show timing keeps clear of) alone.
    private static Task<string?> OwnThread(Func<string?> work) =>
        Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>A GET that follows redirects itself, refusing any hop the source doesn't allow.</summary>
    private async Task<HttpResponseMessage> SendAsync(Uri url, long? from, CancellationToken cancel, bool json)
    {
        for (var hop = 0; ; hop++)
        {
            if (!Source.Allows(url)) throw new UpdateException($"The update would come from {url.Host}, which isn't GitHub, so it was refused.");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (json) request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            else request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
            if (from is { } start) request.Headers.Range = new RangeHeaderValue(start, null);
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } next)
            {
                response.Dispose();
                if (hop >= MaxRedirects) throw new UpdateException("The update site sent the app round in circles.");
                url = next.IsAbsoluteUri ? next : new Uri(url, next);
                continue;
            }
            return response;
        }
    }

    public void Dispose() => http.Dispose();
}
