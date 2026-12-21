using System.Globalization;
using System.Reflection;

namespace MxU.Slides.Core.Updates;

/// <summary>
/// A version of the Windows app: dotted numbers, compared number by number. Releases are stamped
/// with the day they were made, <c>2026.12.22.1</c> (year, month, day, then a count or the time),
/// so a later release is always a bigger number; a build that was never stamped is <c>0.1.0</c>
/// (Directory.Build.props), which every release beats. Missing parts count as 0, so 0.1 equals 0.1.0.
/// </summary>
public sealed class AppVersion : IComparable<AppVersion>, IEquatable<AppVersion>
{
    private readonly int[] parts;

    private AppVersion(int[] parts) => this.parts = parts;

    /// <summary>The version as written, without trailing build details: "2026.12.22.1".</summary>
    public override string ToString() => string.Join('.', parts.Select(p => p.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// Reads "2026.12.22.1", "0.1.0", "v1.2" or "win-v2026.12.22.1" (a release's tag). What comes
    /// after a '+' is build detail the SDK adds (the commit it was built from) and is ignored. Null
    /// for anything else: no letters, at most four parts, no negative numbers.
    /// </summary>
    public static AppVersion? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim();
        if (s.IndexOf('+') is >= 0 and var plus) s = s[..plus];
        if (s.StartsWith(ReleaseFeed.TagPrefix, StringComparison.OrdinalIgnoreCase)) s = s[ReleaseFeed.TagPrefix.Length..];
        else if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        var pieces = s.Split('.');
        if (pieces.Length is < 1 or > 4) return null;
        var numbers = new int[pieces.Length];
        for (var i = 0; i < pieces.Length; i++)
        {
            if (pieces[i].Length == 0 || !pieces[i].All(char.IsAsciiDigit)
                || !int.TryParse(pieces[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])) return null;
        }
        return new AppVersion(numbers);
    }

    /// <summary>The version an assembly was built as (its informational version, which publish.ps1 -Version stamps).</summary>
    public static AppVersion OfAssembly(Assembly assembly) =>
        Parse(assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion)
        ?? Parse(assembly.GetName().Version?.ToString()) ?? Parse("0.0.0")!;

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        for (var i = 0; i < Math.Max(parts.Length, other.parts.Length); i++)
        {
            var a = i < parts.Length ? parts[i] : 0;
            var b = i < other.parts.Length ? other.parts[i] : 0;
            if (a != b) return a.CompareTo(b);
        }
        return 0;
    }

    public bool Equals(AppVersion? other) => CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is AppVersion other && Equals(other);

    // Equal versions must hash alike, so trailing zeros are left out: 0.1 and 0.1.0 are one version.
    public override int GetHashCode()
    {
        var hash = new HashCode();
        var length = parts.Length;
        while (length > 0 && parts[length - 1] == 0) length--;
        for (var i = 0; i < length; i++) hash.Add(parts[i]);
        return hash.ToHashCode();
    }

    public static bool operator >(AppVersion a, AppVersion b) => a.CompareTo(b) > 0;
    public static bool operator <(AppVersion a, AppVersion b) => a.CompareTo(b) < 0;
    public static bool operator >=(AppVersion a, AppVersion b) => a.CompareTo(b) >= 0;
    public static bool operator <=(AppVersion a, AppVersion b) => a.CompareTo(b) <= 0;
    public static bool operator ==(AppVersion? a, AppVersion? b) => a is null ? b is null : a.Equals(b);
    public static bool operator !=(AppVersion? a, AppVersion? b) => !(a == b);
}
