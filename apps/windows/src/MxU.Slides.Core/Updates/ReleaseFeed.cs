using System.Text.Json;

namespace MxU.Slides.Core.Updates;

/// <summary>One file attached to a release on GitHub.</summary>
public sealed record ReleaseAsset(string Name, Uri Url, long Size);

/// <summary>A Windows release: its tag (win-v2026.12.22.1), version, web page and files.</summary>
public sealed record WindowsRelease(string Tag, AppVersion Version, Uri? Page, IReadOnlyList<ReleaseAsset> Assets)
{
    public ReleaseAsset? Asset(string name) => Assets.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// A release's update.json: which zip to fetch, how big it is and its SHA-256 fingerprint (so a
/// broken or swapped download is caught before anything is touched), and what's new, in words.
/// </summary>
public sealed record UpdateManifest(AppVersion Version, string Zip, long Size, string Sha256, string Notes, string? MinWindows);

/// <summary>A newer version that can be installed: the release, its update.json and its zip.</summary>
public sealed record UpdateOffer(WindowsRelease Release, UpdateManifest Manifest, ReleaseAsset Zip)
{
    public AppVersion Version => Manifest.Version;
}

/// <summary>Something about checking for, or fetching, an update went wrong: the message is for the operator.</summary>
public sealed class UpdateException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Reading GitHub's list of releases. The fork publishes the Mac app and the Windows app from one
/// repository, so only releases tagged <c>win-v…</c> count, and never a draft or a pre-release
/// (those are for trying out, not for a church's laptop).
/// </summary>
public static class ReleaseFeed
{
    public const string TagPrefix = "win-v";
    public const string ManifestAsset = "update.json";

    /// <summary>
    /// The newest Windows release in GitHub's JSON list (GET /repos/{owner}/{repo}/releases), by
    /// version rather than by the list's order; null when there is none. A release without an
    /// update.json is skipped: the app can't check its download.
    /// </summary>
    public static WindowsRelease? Newest(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new UpdateException("GitHub's answer wasn't a list of releases.");
        WindowsRelease? best = null;
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (Bool(release, "draft") || Bool(release, "prerelease")) continue;
            var tag = Text(release, "tag_name");
            if (tag is null || !tag.StartsWith(TagPrefix, StringComparison.Ordinal) || AppVersion.Parse(tag) is not { } version) continue;
            var assets = new List<ReleaseAsset>();
            if (release.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in list.EnumerateArray())
                {
                    if (Text(asset, "name") is { } name && Uri.TryCreate(Text(asset, "browser_download_url"), UriKind.Absolute, out var url))
                        assets.Add(new ReleaseAsset(name, url, asset.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0));
                }
            }
            var found = new WindowsRelease(tag, version, Uri.TryCreate(Text(release, "html_url"), UriKind.Absolute, out var page) ? page : null, assets);
            if (found.Asset(ManifestAsset) is null) continue;
            if (best is null || version > best.Version) best = found;
        }
        return best;
    }

    /// <summary>Reads update.json, refusing one that is missing a part the app needs to check the download.</summary>
    public static UpdateManifest ParseManifest(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var version = AppVersion.Parse(Text(root, "version")) ?? throw new UpdateException("The release's update.json has no version.");
            var zip = Text(root, "zip");
            // Just a file name: it's looked up among the release's files, never used as a path.
            if (string.IsNullOrWhiteSpace(zip) || zip.IndexOfAny(['/', '\\', ':']) >= 0 || zip.Contains("..", StringComparison.Ordinal))
                throw new UpdateException("The release's update.json doesn't name its zip properly.");
            var size = root.TryGetProperty("size", out var s) && s.TryGetInt64(out var bytes) ? bytes : 0;
            if (size <= 0) throw new UpdateException("The release's update.json doesn't say how big the download is.");
            var sha = Text(root, "sha256")?.Trim().ToLowerInvariant();
            if (sha is not { Length: 64 } || !sha.All(Uri.IsHexDigit)) throw new UpdateException("The release's update.json has no proper SHA-256 fingerprint.");
            return new UpdateManifest(version, zip, size, sha, Text(root, "notes")?.Trim() ?? "", Text(root, "minWindows"));
        }
        catch (JsonException ex)
        {
            throw new UpdateException("The release's update.json couldn't be read.", ex);
        }
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}

/// <summary>
/// Where updates come from, and which addresses the app will download from. Normally that's the
/// fork's releases on GitHub: the list from api.github.com, and the files from github.com, which
/// hands them over from *.githubusercontent.com. Only over HTTPS. A test points the app at a fake
/// feed on this PC instead (setting or <c>MXU_SLIDES_UPDATE_FEED</c>); then that one address is
/// allowed too, and plain http only when it is this PC (127.0.0.1 / localhost).
/// </summary>
public sealed class UpdateSource
{
    public const string DefaultFeed = "https://api.github.com/repos/alosiefak/mxu-slides/releases?per_page=10";
    public const string FeedVariable = "MXU_SLIDES_UPDATE_FEED";

    /// <summary>The release page people can open in a browser.</summary>
    public const string ReleasesPage = "https://github.com/alosiefak/mxu-slides/releases";

    public UpdateSource(Uri feed) => Feed = feed;

    public Uri Feed { get; }

    public bool IsDefault => Feed.AbsoluteUri == new Uri(DefaultFeed).AbsoluteUri;

    /// <summary>The feed to use: the environment variable (tests), else the setting, else GitHub.</summary>
    public static UpdateSource From(string? setting, string? environment)
    {
        foreach (var candidate in new[] { environment, setting })
            if (Uri.TryCreate(candidate, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback)))
                return new UpdateSource(url);
        return new UpdateSource(new Uri(DefaultFeed));
    }

    /// <summary>True when the app may fetch from this address.</summary>
    public bool Allows(Uri url)
    {
        if (!url.IsAbsoluteUri) return false;
        if (!IsDefault && string.Equals(url.GetLeftPart(UriPartial.Authority), Feed.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
            return url.Scheme == Uri.UriSchemeHttps || url.IsLoopback;
        if (url.Scheme != Uri.UriSchemeHttps) return false;
        var host = url.IdnHost.ToLowerInvariant();
        return host is "github.com" or "api.github.com" || host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
    }
}
