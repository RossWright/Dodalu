using Avalonia.Media;
using Avalonia.Media.Imaging;
using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;

namespace RossWright.MetalOculus.Avalonia;

/// <summary>
/// Loads raster images from local <c>file://</c> URIs. MarkView's default loader only
/// fetches remote HTTP(S) URLs.
/// </summary>
public sealed class LocalFileImageLoader : IImageLoader
{
    public bool CanLoad(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsFile)
        {
            return false;
        }

        var path = Uri.UnescapeDataString(uri.LocalPath);
        return File.Exists(path);
    }

    public async Task<IImage?> LoadAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsFile)
        {
            throw new InvalidOperationException($"Not a local file image URL: {url}");
        }

        var path = Uri.UnescapeDataString(uri.LocalPath);
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 4096,
            useAsync: true);
        return new Bitmap(stream);
    }
}

public sealed class LocalFileImageExtension : IMarkViewExtension
{
    public void Register(AvaloniaRenderer renderer)
    {
        renderer.ImageLoaders.Insert(0, new LocalFileImageLoader());
    }
}
