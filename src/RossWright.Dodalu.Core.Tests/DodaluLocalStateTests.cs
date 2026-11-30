using RossWright.Dodalu.Core;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class DodaluLocalStateTests
{
    [Fact]
    public void LooksLikeVelopackInstall_DetectsCurrentFolder()
    {
        var root = CreateTempDir();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "current"));
            Assert.True(DodaluLocalState.LooksLikeVelopackInstall(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SetRootOverride_redirects_boards_directory()
    {
        var previous = DodaluLocalState.Root;
        var overrideRoot = Path.Combine(Path.GetTempPath(), "dodalu-root-override-" + Guid.NewGuid().ToString("N"));
        try
        {
            DodaluLocalState.SetRootOverride(overrideRoot);
            Assert.Equal(Path.GetFullPath(overrideRoot), DodaluLocalState.Root);
            Assert.Equal(
                Path.Combine(Path.GetFullPath(overrideRoot), "boards"),
                DodaluLocalState.BoardsDirectory);
        }
        finally
        {
            DodaluLocalState.SetRootOverride(previous);
        }
    }

    [Fact]
    public void LooksLikeVelopackInstall_FalseForDataOnlyFolder()
    {
        var root = CreateTempDir();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "logs"));
            File.WriteAllText(Path.Combine(root, "project-catalog.json"), "{}");
            Assert.False(DodaluLocalState.LooksLikeVelopackInstall(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void EnsureRootBirthUtc_creates_root_and_returns_plausible_time()
    {
        var previous = DodaluLocalState.Root;
        var overrideRoot = Path.Combine(Path.GetTempPath(), "dodalu-birth-" + Guid.NewGuid().ToString("N"));
        try
        {
            DodaluLocalState.SetRootOverride(overrideRoot);
            var before = DateTimeOffset.UtcNow.AddMinutes(-1);
            var birth = DodaluLocalState.EnsureRootBirthUtc();
            var after = DateTimeOffset.UtcNow.AddMinutes(1);
            Assert.True(Directory.Exists(overrideRoot));
            Assert.InRange(birth, before, after);

            // Second call must not invent a new epoch just because the folder already exists.
            var again = DodaluLocalState.EnsureRootBirthUtc();
            Assert.Equal(birth, again);
        }
        finally
        {
            DodaluLocalState.SetRootOverride(previous);
            if (Directory.Exists(overrideRoot))
            {
                Directory.Delete(overrideRoot, recursive: true);
            }
        }
    }

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "dodalu-local-state-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
