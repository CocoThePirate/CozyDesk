using System.Text.Json;

namespace CozyDesk.Core;

/// <summary>A published version of CozyDesk.</summary>
public sealed record Release(Version Version, string Page, string Installer);

/// <summary>Reads GitHub's answer about the latest release. No networking here, so all of it can be tested.</summary>
public static class UpdateCheck
{
    public const string Url = "https://api.github.com/repos/CocoThePirate/CozyDesk/releases/latest";
    const string Home = "https://github.com/CocoThePirate/CozyDesk/";

    /// <summary>Returns null when the answer makes no sense. Links are only accepted if they lead to this project.</summary>
    /// <param name="download">The ending of the download wanted: the Windows installer, or the Mac's disk image.</param>
    public static Release? Parse(string json, string download = ".msi")
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V'), out var version)) return null;
            string page = root.GetProperty("html_url").GetString() ?? "", installer = "";
            if (!page.StartsWith(Home, StringComparison.Ordinal)) return null;
            foreach (var asset in root.GetProperty("assets").EnumerateArray())
                if (asset.GetProperty("browser_download_url").GetString() is { } url && url.StartsWith(Home, StringComparison.Ordinal)
                    && url.EndsWith(download, StringComparison.OrdinalIgnoreCase)) installer = url;
            return new(Trim(version), page, installer);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    public static bool IsNewer(Release release, Version current) => release.Version > Trim(current);

    /// <summary>1.5, 1.5.0 and 1.5.0.0 are the same version, though .NET thinks otherwise.</summary>
    public static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
}
