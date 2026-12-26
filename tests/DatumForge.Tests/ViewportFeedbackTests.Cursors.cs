using Avalonia.Headless;
using Avalonia.Input;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Fact]
    public Task ZoomCursorFollowsPointerPresenceAndRestoresPendingPlacement() => InViewport((window, viewport) =>
    {
        window.MouseMove(new(300, 200));
        Click(window, new(300, 200));
        window.KeyTextInput("25");
        var point = viewport.Cursor;
        Assert.Equal("None", point?.ToString());
        Assert.Null(viewport.Navigate("ZoomWindow"));
        var zoom = viewport.Cursor;
        Assert.Equal("Cross", zoom?.ToString());
        window.MouseMove(new(-10, -10));
        Assert.Null(viewport.Cursor);
        window.MouseMove(new(400, 200));
        Assert.Same(zoom, viewport.Cursor);
        Assert.True(viewport.HandleEscape());
        Assert.Same(point, viewport.Cursor);
        Assert.True(viewport.HasPointTarget);
        Assert.Equal("25", viewport.CommandText);
    });

    [Fact]
    public Task PanOverridesGripPlacementAndCancelReturnsToSelection() => InViewport((window, viewport) =>
    {
        AddGripLine(viewport);
        window.MouseMove(new(250, 200));
        var selection = viewport.Cursor;
        Assert.NotNull(selection);
        Click(window, new(250, 200));
        Click(window, new(300, 200));
        var point = viewport.Cursor;
        Assert.Equal("None", point?.ToString());
        window.MouseDown(new(340, 220), MouseButton.Middle);
        Assert.Equal("Hand", viewport.Cursor?.ToString());
        window.MouseMove(new(360, 240), RawInputModifiers.MiddleMouseButton);
        Assert.Equal("Hand", viewport.Cursor?.ToString());
        window.MouseUp(new(360, 240), MouseButton.Middle);
        Assert.Same(point, viewport.Cursor);
        Assert.True(viewport.HandleEscape());
        Assert.Same(selection, viewport.Cursor);
    });

    [Fact]
    public Task EndingPanResolvesTheCurrentToolWithoutAnExtraMouseMove() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        window.MouseMove(new(100, 100));
        window.MouseDown(new(100, 100), MouseButton.Middle);
        var hand = viewport.Cursor;
        Assert.Equal("Hand", hand?.ToString());
        viewport.ActiveTool = "Line";
        Assert.Same(hand, viewport.Cursor);
        window.MouseUp(new(100, 100), MouseButton.Middle);
        Assert.True(viewport.HasPointTarget);
        Assert.Equal("None", viewport.Cursor?.ToString());
    });

    [Fact]
    public Task DisplayScaleRefreshesTheStationarySelectionCursorOnly() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        window.MouseMove(new(100, 100));
        var original = viewport.Cursor;
        Assert.NotNull(original);
        window.SetRenderScaling(1.5);
        var scaled = viewport.Cursor;
        Assert.NotNull(scaled);
        Assert.NotSame(original, scaled);
        viewport.ActiveTool = "Line";
        var point = viewport.Cursor;
        window.SetRenderScaling(2);
        Assert.Same(point, viewport.Cursor);
        viewport.ActiveTool = "Select";
        Assert.NotSame(scaled, viewport.Cursor);
    });

    [Fact]
    public Task RemovingTheDrawingOrDetachingReleasesTheCursor() => InViewport((window, viewport) =>
    {
        window.MouseMove(new(100, 100));
        var drawing = viewport.Drawing;
        var point = viewport.Cursor;
        Assert.NotNull(point);
        viewport.Drawing = null;
        Assert.Null(viewport.Cursor);
        viewport.Drawing = drawing;
        Assert.Same(point, viewport.Cursor);
        window.Content = null;
        Assert.Null(viewport.Cursor);
        Assert.False(viewport.HasPointTarget);
        window.Content = viewport;
        window.UpdateLayout();
        window.MouseMove(new(110, 110));
        Assert.Equal("None", viewport.Cursor?.ToString());
        Assert.NotSame(point, viewport.Cursor);
    });
}
