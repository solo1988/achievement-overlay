namespace AchievementOverlay;

/// <summary>Rewrites Steam CDN hosts onto Fastly. The Akamai store CDN is never requested.</summary>
public static class SteamCdn
{
    public static string PreferFastly(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return url ?? "";

        var host = uri.Host;
        string? replacement = null;
        if (host.Equals("shared.akamai.steamstatic.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("cdn.akamai.steamstatic.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("steamcdn-a.akamaihd.net", StringComparison.OrdinalIgnoreCase))
            replacement = "shared.fastly.steamstatic.com";
        else if (host.Equals("video.akamai.steamstatic.com", StringComparison.OrdinalIgnoreCase))
            replacement = "video.fastly.steamstatic.com";

        if (replacement == null)
            return url;

        return new UriBuilder(uri) { Host = replacement }.Uri.AbsoluteUri;
    }

    public static IReadOnlyList<string> Candidates(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return [];
        var fastly = PreferFastly(url);
        if (string.Equals(fastly, url, StringComparison.OrdinalIgnoreCase))
            return [url];
        if (url.Contains("cdn.akamai.steamstatic.com", StringComparison.OrdinalIgnoreCase))
            return [fastly];
        return [fastly, url];
    }
}
