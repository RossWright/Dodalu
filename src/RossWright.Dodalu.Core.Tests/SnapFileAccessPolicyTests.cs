using RossWright.Dodalu.Core;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class SnapFileAccessPolicyTests
{
    [Fact]
    public void Unrestricted_policy_allows_any_folder()
    {
        var policy = new SnapFileAccessPolicy(restricted: false, homeDirectory: "/tmp/unused");

        var decision = policy.Evaluate("/opt/projects/demo");

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void Home_project_is_allowed()
    {
        using var home = new TempHome();
        var policy = Restricted(home.Path);
        var project = Path.Combine(home.Path, "Code", "Demo");

        Assert.True(policy.Evaluate(project).IsAllowed);
    }

    [Fact]
    public void Hidden_directory_under_home_is_refused()
    {
        using var home = new TempHome();
        var policy = Restricted(home.Path);
        var project = Path.Combine(home.Path, ".secret", "board");

        var decision = policy.Evaluate(project);

        Assert.False(decision.IsAllowed);
        Assert.Equal("Hidden folder is not available", decision.Title);
    }

    [Fact]
    public void Snap_directory_under_home_is_refused()
    {
        using var home = new TempHome();
        var policy = Restricted(home.Path);
        var project = Path.Combine(home.Path, "snap", "other", "files");

        var decision = policy.Evaluate(project);

        Assert.False(decision.IsAllowed);
        Assert.Contains("/snap", decision.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Snap_user_data_is_allowed_even_when_it_contains_hidden_segments()
    {
        using var home = new TempHome();
        var data = Path.Combine(home.Path, "snap", "dodalu", "x1");
        var project = Path.Combine(data, ".local", "share", "Dodalu", "boards", "quick");
        var policy = Restricted(home.Path, writableRoots: [data]);

        Assert.True(policy.Evaluate(project).IsAllowed);
    }

    [Fact]
    public void Folder_outside_home_is_refused()
    {
        using var home = new TempHome();
        var policy = Restricted(home.Path);
        var outside = Path.Combine(Path.GetTempPath(), "dodalu-snap-outside-" + Guid.NewGuid().ToString("N"));

        var decision = policy.Evaluate(outside);

        Assert.False(decision.IsAllowed);
        Assert.Equal("Folder is outside this Snap", decision.Title);
        Assert.Contains(home.Path, decision.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Removable_drive_is_refused_until_the_plug_is_connected()
    {
        using var home = new TempHome();
        var policy = Restricted(home.Path, removableConnected: false);

        var decision = policy.Evaluate("/media/ross/DRIVE/project");

        Assert.False(decision.IsAllowed);
        Assert.Equal("Removable drive is not connected", decision.Title);
        Assert.Equal("sudo snap connect dodalu:removable-media", decision.CopyText);
    }

    [Fact]
    public void Removable_prefix_that_normalizes_outside_home_is_refused()
    {
        using var home = new TempHome();
        var policy = Restricted(home.Path, removableConnected: true);

        var decision = policy.Evaluate("/mnt/../etc");

        Assert.False(decision.IsAllowed);
        Assert.Equal("Folder is outside this Snap", decision.Title);
    }

    [Fact]
    public void Removable_drive_is_allowed_when_the_plug_is_connected()
    {
        using var home = new TempHome();
        var policy = Restricted(home.Path, removableConnected: true);

        Assert.True(policy.Evaluate("/mnt/projects/demo").IsAllowed);
        Assert.True(policy.Evaluate("/run/media/ross/DRIVE/demo").IsAllowed);
    }

    [Fact]
    public void EnsureAllowed_throws_the_user_facing_message()
    {
        using var home = new TempHome();
        var policy = Restricted(home.Path);

        var ex = Assert.Throws<InvalidOperationException>(() => policy.EnsureAllowed("/opt/nope"));

        Assert.Contains(home.Path, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_prefers_the_real_home_over_the_rewritten_snap_profile()
    {
        Assert.Equal("/home/ross", SnapUserHome.Resolve("/home/ross/", "/home/ross/snap/dodalu/x1"));
        Assert.Equal("/", SnapUserHome.Resolve("/", "/home/ross"));
    }

    [Fact]
    public void Resolve_uses_the_profile_when_the_real_home_is_blank()
    {
        Assert.Equal("/home/ross", SnapUserHome.Resolve(null, "/home/ross"));
        Assert.Equal("/home/ross", SnapUserHome.Resolve("   ", "/home/ross"));
        Assert.Equal("", SnapUserHome.Resolve(null, null));
    }

    [Fact]
    public void Real_home_allows_a_project_the_rewritten_profile_would_treat_as_outside()
    {
        var home = SnapUserHome.Resolve("/home/ross", "/home/ross/snap/dodalu/x1");
        var policy = new SnapFileAccessPolicy(
            restricted: true,
            homeDirectory: home,
            writableRoots: ["/home/ross/snap/dodalu/x1"]);

        Assert.True(policy.Evaluate("/home/ross/Code/Demo").IsAllowed);
        Assert.True(policy.Evaluate("/home/ross/snap/dodalu/x1/.config/Dodalu").IsAllowed);
        Assert.False(policy.Evaluate("/home/ross/.cursor").IsAllowed);
    }

    private static SnapFileAccessPolicy Restricted(
        string home,
        bool removableConnected = false,
        IReadOnlyList<string>? writableRoots = null) =>
        new(
            restricted: true,
            home,
            writableRoots,
            () => removableConnected);

    private sealed class TempHome : IDisposable
    {
        public TempHome()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "dodalu-snap-access-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
