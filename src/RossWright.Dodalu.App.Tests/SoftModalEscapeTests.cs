using Avalonia.Controls;
using Avalonia.Headless;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class SoftModalEscapeTests
{
    private static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(TestApp));

    [Fact]
    public Task Escape_closes_top_soft_modal_including_sticky() =>
        Session.Dispatch(() =>
        {
            var window = new Window { Width = 800, Height = 600 };
            var launcher = new Button { Content = "Open" };
            window.Content = launcher;
            window.Show();

            Assert.False(LightDismissPopupHelper.TryDismissTopSoftModal());

            var first = LightDismissPopupHelper.ShowCentered(
                window,
                new Border { Width = 180, Height = 80 },
                minWidth: 180,
                minHeight: 80);
            var sticky = LightDismissPopupHelper.ShowNear(
                window,
                launcher,
                new Border { Width = 200, Height = 90 },
                minWidth: 200,
                minHeight: 80,
                isLightDismissEnabled: false);

            Assert.True(first.IsOpen);
            Assert.True(sticky.IsOpen);
            Assert.True(LightDismissPopupHelper.TryDismissTopSoftModal());
            Assert.False(sticky.IsOpen);
            Assert.True(first.IsOpen);

            Assert.True(LightDismissPopupHelper.TryDismissTopSoftModal());
            Assert.False(first.IsOpen);
            Assert.False(LightDismissPopupHelper.TryDismissTopSoftModal());

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
}
