using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using RossWright.Dodalu.App.Views;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class StageTitleLayoutTests
{
    private static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(TestApp));

    [Fact]
    public void Centered_stage_title_uses_center_alignment()
    {
        var text = new TextBlock { Text = "Needs Testing" };
        DashboardView.ApplyCenteredStageTitle(text, center: true);
        Assert.Equal(TextAlignment.Center, text.TextAlignment);
        Assert.Equal(HorizontalAlignment.Stretch, text.HorizontalAlignment);
    }

    [Fact]
    public async Task Inline_title_editor_sits_between_count_and_actions()
    {
        await Session.Dispatch(
            async () =>
        {
            var title = new ContentControl();
            var area = new Border { Child = title };
            var count = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                ZIndex = 1
            };
            var actions = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                ZIndex = 1
            };
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*"),
                Children = { count, area, actions }
            };

            var restore = DashboardView.ReserveCenteredTitleEditorSlot(title);
            Assert.NotNull(restore);
            Assert.Equal(3, row.ColumnDefinitions.Count);
            Assert.Equal(0, Grid.GetColumn(count));
            Assert.Equal(1, Grid.GetColumn(area));
            Assert.Equal(2, Grid.GetColumn(actions));
            Assert.Equal(0, count.ZIndex);
            Assert.Equal(0, actions.ZIndex);

            restore();
            Assert.Single(row.ColumnDefinitions);
            Assert.Equal(0, Grid.GetColumn(area));
            Assert.Equal(1, count.ZIndex);
            Assert.Equal(HorizontalAlignment.Right, actions.HorizontalAlignment);
            await Task.CompletedTask;
        },
            CancellationToken.None);
    }
}
