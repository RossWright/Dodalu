using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class WallpaperHistoryServiceTests
{
    [Fact]
    public async Task RememberAsync_dedupes_by_content_and_updates_mode()
    {
        var root = CreateTempRoot();
        try
        {
            var service = new WallpaperHistoryService(root);
            var image = WriteTempPng();

            var first = await service.RememberAsync(image, WallpaperModes.Zoom);
            var second = await service.RememberAsync(image, WallpaperModes.Tile);

            Assert.Equal(first.Id, second.Id);
            Assert.Equal(WallpaperModes.Tile, second.Mode);
            Assert.Single(service.GetRecent());
            Assert.Equal(WallpaperModes.Tile, service.GetMode(first.Id));
        }
        finally
        {
            DeleteTemp(root);
        }
    }

    [Fact]
    public async Task RememberAsync_keeps_only_five_recent()
    {
        var root = CreateTempRoot();
        try
        {
            var service = new WallpaperHistoryService(root);

            for (var i = 0; i < 7; i++)
            {
                var image = WriteTempPng(distinctByte: (byte)(10 + i));
                await service.RememberAsync(image, WallpaperModes.Fit);
            }

            Assert.Equal(5, service.GetRecent().Count);
        }
        finally
        {
            DeleteTemp(root);
        }
    }

    [Fact]
    public void Default_mode_persists_without_creating_recent_entry()
    {
        var root = CreateTempRoot();
        try
        {
            var service = new WallpaperHistoryService(root);

            service.SetDefaultMode(WallpaperModes.Center);

            Assert.Equal(WallpaperModes.Center, service.GetDefaultMode());
            Assert.Empty(service.GetRecent());
        }
        finally
        {
            DeleteTemp(root);
        }
    }

    [Fact]
    public async Task TouchMode_updates_existing_entry_without_duplicating()
    {
        var root = CreateTempRoot();
        try
        {
            var service = new WallpaperHistoryService(root);
            var image = WriteTempPng();
            var entry = await service.RememberAsync(image, WallpaperModes.Fit);

            service.TouchMode(entry.Id, WallpaperModes.Stretch);

            Assert.Single(service.GetRecent());
            Assert.Equal(WallpaperModes.Stretch, service.GetMode(entry.Id));
        }
        finally
        {
            DeleteTemp(root);
        }
    }

    private static string CreateTempRoot()
    {
        var path = Path.Combine(Path.GetTempPath(), "dodalu-wallpaper-history-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string WriteTempPng(byte distinctByte = 40)
    {
        var path = Path.Combine(Path.GetTempPath(), $"wall-{Guid.NewGuid():N}.png");
        var bytes = new byte[64];
        bytes[0] = 0x89;
        bytes[1] = (byte)'P';
        bytes[2] = (byte)'N';
        bytes[3] = (byte)'G';
        bytes[10] = distinctByte;
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static void DeleteTemp(string path)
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
            // Best-effort.
        }
    }
}
