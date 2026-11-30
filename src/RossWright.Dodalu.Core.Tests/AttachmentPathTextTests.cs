using RossWright.Dodalu.Core;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class AttachmentPathTextTests
{
    [Fact]
    public void TryParseExistingPaths_single_absolute_file()
    {
        var file = Path.GetTempFileName();
        try
        {
            var paths = AttachmentPathText.TryParseExistingPaths(file);
            Assert.Single(paths);
            Assert.Equal(Path.GetFullPath(file), paths[0]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void TryParseExistingPaths_file_uri()
    {
        var file = Path.GetTempFileName();
        try
        {
            var uri = new Uri(file).AbsoluteUri;
            var paths = AttachmentPathText.TryParseExistingPaths(uri);
            Assert.Single(paths);
            Assert.Equal(Path.GetFullPath(file), paths[0]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void TryParseExistingPaths_gnome_copied_files_header()
    {
        var file = Path.GetTempFileName();
        try
        {
            var text = $"copy\n{new Uri(file).AbsoluteUri}\n";
            var paths = AttachmentPathText.TryParseExistingPaths(text);
            Assert.Single(paths);
            Assert.Equal(Path.GetFullPath(file), paths[0]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void TryParseExistingPaths_rejects_mixed_text()
    {
        var file = Path.GetTempFileName();
        try
        {
            var text = $"{file}\nnot a path";
            Assert.Empty(AttachmentPathText.TryParseExistingPaths(text));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void TryParseExistingPaths_rejects_missing_path()
    {
        Assert.Empty(AttachmentPathText.TryParseExistingPaths(
            Path.Combine(Path.GetTempPath(), "dodalu-missing-" + Guid.NewGuid().ToString("N") + ".pdf")));
    }
}
