using RossWright.MetalOculus.Avalonia;
using RossWright.Dodalu.App.Models;
using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class ProjectPaneLayoutServiceTests
{
    [Fact]
    public void RestoreCardDocument_uses_current_default_width_when_no_width_was_saved()
    {
        var service = new ProjectPaneLayoutService();
        var session = new ProjectShellSession();
        var state = CreateCardDocumentState();
        session.CardDocument.LeftWidth = 0;
        session.CardDocument.RightWidth = 0;

        service.RestoreCardDocument(session, state, defaultDockWidth: 812);

        Assert.Equal(812, state.LeftWidth);
        Assert.Equal(812, state.RightWidth);
    }

    [Fact]
    public void SaveCardDocument_writes_layout_metadata()
    {
        var service = new ProjectPaneLayoutService();
        var session = new ProjectShellSession();
        var state = CreateCardDocumentState();
        state.DockLeft();
        state.LeftWidth = 555;
        state.FloatingX = 123;
        state.FloatingY = 456;
        state.FloatingWidth = 900;
        state.FloatingHeight = 700;

        service.SaveCardDocument(session, state);

        Assert.Equal("left", session.CardDocument.Placement);
        Assert.Equal(555, session.CardDocument.LeftWidth);
        Assert.Equal(123, session.CardDocument.FloatingX);
        Assert.Equal(456, session.CardDocument.FloatingY);
        Assert.Equal(900, session.CardDocument.FloatingWidth);
        Assert.Equal(700, session.CardDocument.FloatingHeight);
    }

    [Fact]
    public void RestoreHelp_uses_fallback_widths_when_none_saved()
    {
        var service = new ProjectPaneLayoutService();
        var help = new HelpPaneLayout
        {
            LeftWidth = 0,
            RightWidth = 0,
            FloatingWidth = 0,
            FloatingHeight = 0
        };
        var state = CreateHelpState();

        service.RestoreHelp(help, state);

        Assert.Equal(480, state.LeftWidth);
        Assert.Equal(480, state.RightWidth);
        Assert.Equal(520, state.FloatingWidth);
        Assert.Equal(640, state.FloatingHeight);
    }

    [Fact]
    public void SaveHelp_writes_layout_metadata()
    {
        var service = new ProjectPaneLayoutService();
        var help = new HelpPaneLayout();
        var state = CreateHelpState();
        state.DockLeft();
        state.LeftWidth = 444;
        state.FloatingX = 10;
        state.FloatingY = 20;
        state.FloatingWidth = 600;
        state.FloatingHeight = 500;

        service.SaveHelp(help, state);

        Assert.Equal("left", help.Placement);
        Assert.Equal(444, help.LeftWidth);
        Assert.Equal(10, help.FloatingX);
        Assert.Equal(20, help.FloatingY);
        Assert.Equal(600, help.FloatingWidth);
        Assert.Equal(500, help.FloatingHeight);
    }

    private static DockablePaneState CreateHelpState()
    {
        return new DockablePaneState
        {
            Placement = DockablePanePlacement.Right,
            LeftWidth = 480,
            RightWidth = 480,
            FloatingWidth = 520,
            FloatingHeight = 640,
            MinimumDockWidth = 320,
            FallbackDockWidth = 480,
            MinimumFloatingSize = 280,
            FallbackFloatingWidth = 520,
            FallbackFloatingHeight = 640
        };
    }

    private static DockablePaneState CreateCardDocumentState()
    {
        return new DockablePaneState
        {
            Placement = DockablePanePlacement.Right,
            LeftWidth = 640,
            RightWidth = 640,
            FloatingWidth = 760,
            FloatingHeight = 820,
            MinimumDockWidth = 360,
            FallbackDockWidth = 640,
            MinimumFloatingSize = 320,
            FallbackFloatingWidth = 760,
            FallbackFloatingHeight = 820
        };
    }
}
