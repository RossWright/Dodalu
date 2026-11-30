using RossWright.MetalOculus.Avalonia;
using Xunit;

namespace RossWright.MetalOculus.Avalonia.Tests;

public sealed class MarkdownLocalResourceResolverTests
{
    [Fact]
    public void LinkifyLocalImages_resolves_project_relative_path()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "md-resolver-" + Guid.NewGuid().ToString("N")));
        var specDir = Path.Combine(root, "docs", "cards");
        Directory.CreateDirectory(specDir);
        var imagePath = Path.Combine(specDir, "shot.png");
        File.WriteAllText(imagePath, "png");
        var specPath = Path.Combine(specDir, "00042.md");
        File.WriteAllText(specPath, "# Spec");

        var markdown = "![shot](docs/cards/shot.png)";
        var linked = MarkdownLocalResourceResolver.LinkifyLocalImages(markdown, root, specPath);

        Assert.Contains("file://", linked, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("shot.png", linked, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LinkifyLocalImages_resolves_spec_relative_path()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "md-resolver-" + Guid.NewGuid().ToString("N")));
        var specDir = Path.Combine(root, "docs", "cards", "00042");
        Directory.CreateDirectory(specDir);
        var imagePath = Path.Combine(specDir, "diagram.png");
        File.WriteAllText(imagePath, "png");
        var specPath = Path.Combine(specDir, "00042.md");
        File.WriteAllText(specPath, "# Spec");

        var markdown = "![diagram](./diagram.png)";
        var linked = MarkdownLocalResourceResolver.LinkifyLocalImages(markdown, root, specPath);

        Assert.Contains("file://", linked, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("diagram.png", linked, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LinkifyLocalImages_leaves_remote_urls_unchanged()
    {
        var markdown = "![remote](https://example.com/a.png)";
        var linked = MarkdownLocalResourceResolver.LinkifyLocalImages(
            markdown,
            "/tmp/project",
            "/tmp/project/docs/spec.md");

        Assert.Equal(markdown, linked);
    }

    [Fact]
    public void LocalFileImageLoader_can_load_existing_file_uri()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "img-loader-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        var imagePath = Path.Combine(root, "shot.png");
        File.WriteAllText(imagePath, "png");
        var loader = new LocalFileImageLoader();
        var uri = new Uri(imagePath).AbsoluteUri;
        Assert.True(loader.CanLoad(uri));
        Assert.False(loader.CanLoad("https://example.com/a.png"));
    }
}
