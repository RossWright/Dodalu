using System.Text.Json;

namespace RossWright.Dodalu.App.Services.Updates;

/// <summary>
/// Picks a file off a GitHub Release. Velopack's <c>GithubSource</c> reads
/// <c>releases.{channel}.json</c> from the same release; MSI and Mac zip
/// installs download the installer asset the same way.
/// </summary>
internal static class GitHubReleaseAssets
{
    public const string DefaultRepositoryUrl = "https://github.com/RossWright/Dodalu";

    public static bool TryParseRepository(string location, out string owner, out string name)
    {
        owner = "";
        name = "";
        if (string.IsNullOrWhiteSpace(location)
            || !Uri.TryCreate(location.Trim(), UriKind.Absolute, out var uri)
            || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            return false;
        }

        owner = parts[0];
        name = parts[1];
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return owner.Length > 0 && name.Length > 0;
    }

    /// <summary>
    /// Alpha and beta channels are published as GitHub prereleases.
    /// Stable channels are not.
    /// </summary>
    public static bool ChannelIsPrerelease(string? channel)
    {
        if (string.IsNullOrWhiteSpace(channel))
        {
            return false;
        }

        return channel.EndsWith("-alpha", StringComparison.OrdinalIgnoreCase)
               || channel.EndsWith("-beta", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <paramref name="releasesApiJson"/> is a GitHub "list releases" payload,
    /// newest first. Returns <c>browser_download_url</c> for the first matching
    /// release that is not a draft.
    /// </summary>
    public static string? FindAssetUrl(string releasesApiJson, string assetName, bool prerelease)
    {
        if (string.IsNullOrWhiteSpace(releasesApiJson) || string.IsNullOrWhiteSpace(assetName))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(releasesApiJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
            {
                continue;
            }

            var isPre = release.TryGetProperty("prerelease", out var pre)
                        && pre.ValueKind == JsonValueKind.True;
            if (isPre != prerelease)
            {
                continue;
            }

            if (!release.TryGetProperty("assets", out var assets)
                || assets.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var asset in assets.EnumerateArray())
            {
                if (!asset.TryGetProperty("name", out var nameEl)
                    || !string.Equals(nameEl.GetString(), assetName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (asset.TryGetProperty("browser_download_url", out var urlEl))
                {
                    var url = urlEl.GetString();
                    if (!string.IsNullOrWhiteSpace(url))
                    {
                        return url;
                    }
                }
            }
        }

        return null;
    }
}
