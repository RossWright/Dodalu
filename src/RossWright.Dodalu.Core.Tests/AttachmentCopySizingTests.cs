using RossWright.Dodalu.Core;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class AttachmentCopySizingTests
{
    [Fact]
    public void PathsNeedingCopy_skips_files_already_under_project()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-attach-" + Guid.NewGuid().ToString("N"));
        var inside = Path.Combine(root, "docs", "file.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(inside)!);
        File.WriteAllText(inside, "in");
        var outside = Path.Combine(Path.GetTempPath(), "dodalu-out-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(outside, "out");
        try
        {
            var needs = AttachmentCopySizing.PathsNeedingCopy(root, [inside, outside]);
            Assert.Single(needs);
            Assert.Equal(Path.GetFullPath(outside), needs[0]);
        }
        finally
        {
            TryDelete(outside);
            TryDeleteDir(root);
        }
    }

    [Fact]
    public void Measure_and_format_megabytes()
    {
        var path = Path.Combine(Path.GetTempPath(), "dodalu-size-" + Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, new byte[1024 * 1024 + 200_000]);
        try
        {
            var entries = AttachmentCopySizing.Measure([path]);
            Assert.Single(entries);
            Assert.Equal(Path.GetFileName(path), entries[0].DisplayName);
            Assert.True(entries[0].Bytes > 1024 * 1024);
            Assert.Equal("1.2 MB", AttachmentCopySizing.FormatMegabytes(entries[0].Bytes));
            Assert.Equal("< 0.1 MB", AttachmentCopySizing.FormatMegabytes(1000));
            Assert.Equal("12 MB", AttachmentCopySizing.FormatMegabytes(12 * 1024 * 1024));
        }
        finally
        {
            TryDelete(path);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    private static void TryDeleteDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
