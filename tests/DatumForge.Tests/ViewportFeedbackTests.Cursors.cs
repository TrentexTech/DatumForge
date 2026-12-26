using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using SkiaSharp;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public Task DrawingToolsHaveDistinctBadgesAtTheSamePoint(double scale) => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnappingAidsEnabled = false };
        window.SetRenderScaling(scale);
        window.MouseMove(new(200, 100));
        var symbols = new List<bool[]>();
        foreach (var tool in DrawingCommands.DrawingTools.Where(tool => tool != "Select"))
        {
            viewport.ActiveTool = tool;
            using var frame = CapturePixels(window);
            Assert.Equal("None", viewport.Cursor?.ToString());
            Assert.Equal(new SKColor(0x73, 0xE7, 0xBF), frame.GetPixel((int)(200 * scale), (int)(100 * scale)));
            // Compare just the illuminated strokes, excluding guides, crosshair and readout.
            var size = (int)(16 * scale);
            var symbol = new bool[size * size];
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                    symbol[y * size + x] = frame.GetPixel((int)(208 * scale) + x, (int)(108 * scale) + y).Blue > 160;
            Assert.True(symbol.Count(lit => lit) > 10, $"Missing {tool} badge at {scale}x");
            Assert.DoesNotContain(symbols, other => other.AsSpan().SequenceEqual(symbol));
            symbols.Add(symbol);
        }
    });

    [Fact]
    public Task DrawingBadgeFollowsTheSnapAndYieldsToTheMouseIndicator() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, GridSpacing = 100 };
        viewport.ActiveTool = "Rectangle";
        window.MouseMove(new(200, 100));
        using var aligned = CapturePixels(window);
        var stroke = new SKColor(0xD6, 0xEC, 0xFF);
        Assert.Equal(stroke, aligned.GetPixel(210, 116));
        window.MouseMove(new(216, 116));
        using var separated = CapturePixels(window);
        Assert.Equal(SKColors.White, separated.GetPixel(216, 116));
        Assert.Equal(stroke, separated.GetPixel(178, 116));
        Assert.NotEqual(stroke, separated.GetPixel(210, 116));
        Click(window, new(216, 116));
        window.MouseMove(new(400, 200));
        using var second = CapturePixels(window);
        Assert.Equal(stroke, second.GetPixel(410, 216));
        Assert.Equal("Corner  (-100,100)", viewport.ReferenceText);
    });

    [Fact]
    public Task DrawingBadgeFlipsAtTheEdgeAndLeavesObjectSnapsVisible() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        line.Points = [new(180, -195), new(295, -195)];
        viewport.ActiveTool = "Rectangle";
        window.MouseMove(new(593, 394));
        Assert.Equal("Endpoint", viewport.SnapModeText);
        using var frame = CapturePixels(window);
        Assert.Equal(new SKColor(0xFF, 0xCA, 0x72), frame.GetPixel(595, 395));
        Assert.Equal(new SKColor(0xD6, 0xEC, 0xFF), frame.GetPixel(573, 379));
    });

    [Fact]
    public Task GridCursorSeparatesTheTargetAndMouseOnlyAsTheyMoveApart() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, GridSpacing = 100 };
        window.MouseMove(new(200, 100));
        using var aligned = CapturePixels(window);
        Assert.Equal(new SKColor(0x73, 0xE7, 0xBF), aligned.GetPixel(200, 100));
        Assert.True(aligned.GetPixel(210, 100).Green > 150);

        // All four positions snap to the same point. Only the mouse indicator changes.
        window.MouseMove(new(203, 104));
        using var near = CapturePixels(window);
        Assert.True(aligned.GetPixelSpan().SequenceEqual(near.GetPixelSpan()));
        window.MouseMove(new(209, 112));
        using var medium = CapturePixels(window);
        Assert.Equal(SKColors.White, medium.GetPixel(209, 112));
        Assert.Equal(aligned.GetPixel(215, 112), medium.GetPixel(215, 112));

        window.MouseMove(new(219, 138));
        using var far = CapturePixels(window);
        Assert.Equal(aligned.GetPixel(200, 100), far.GetPixel(200, 100));
        Assert.Equal(SKColors.White, far.GetPixel(219, 138));
        Assert.True(far.GetPixel(225, 138).Red > 70, "Missing pointer ring");
        var dashes = Enumerable.Range(4, 12).Count(i => far.GetPixel(200 + i, 100 + 2 * i).Blue > 70);
        Assert.InRange(dashes, 2, 10);
    });

    [Fact]
    public Task NavigationAndSelectionReplaceBothPointCursorMarkers() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, GridSpacing = 100 };
        window.MouseMove(new(219, 138));
        using var original = CapturePixels(window);
        var badge = original.GetPixel(216, 116);
        Assert.Equal(new SKColor(0xD6, 0xEC, 0xFF), badge);
        void CheckNativeCursor(string name)
        {
            Assert.Equal(name, viewport.Cursor?.ToString());
            using var frame = CapturePixels(window);
            Assert.NotEqual(original.GetPixel(200, 100), frame.GetPixel(200, 100));
            Assert.NotEqual(badge, frame.GetPixel(216, 116));
            Assert.NotEqual(SKColors.White, frame.GetPixel(219, 138));
        }

        window.MouseDown(new(219, 138), MouseButton.Middle);
        CheckNativeCursor("Hand");
        window.MouseUp(new(219, 138), MouseButton.Middle);
        Assert.Null(viewport.Navigate("ZoomWindow"));
        CheckNativeCursor("Cross");
        Assert.True(viewport.HandleEscape());
        using var restored = CapturePixels(window);
        Assert.True(original.GetPixelSpan().SequenceEqual(restored.GetPixelSpan()));
        viewport.ActiveTool = "Select";
        CheckNativeCursor("BitmapCursor");
    });

    [Fact]
    public Task TypedTargetRemainsVisibleWithoutTheMouseIndicatorAfterExit() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnapToGrid = false };
        viewport.ActiveTool = "Line";
        Assert.True(viewport.SubmitCoordinate("0,50").Success);
        window.MouseMove(new(210, 330));
        viewport.CommandText = "100<0";
        using var inside = CapturePixels(window);
        Assert.Equal("None", viewport.Cursor?.ToString());
        Assert.Equal(new SKColor(0x73, 0xE7, 0xBF), inside.GetPixel(400, 150));
        Assert.Equal(new SKColor(0xD6, 0xEC, 0xFF), inside.GetPixel(412, 170));
        Assert.Equal(SKColors.White, inside.GetPixel(210, 330));

        window.MouseMove(new(-10, -10));
        using var outside = CapturePixels(window);
        Assert.Null(viewport.Cursor);
        Assert.Equal("Typed", viewport.SnapModeText);
        Assert.Equal(inside.GetPixel(400, 150), outside.GetPixel(400, 150));
        Assert.Equal(inside.GetPixel(412, 170), outside.GetPixel(412, 170));
        Assert.Equal(outside.GetPixel(20, 20), outside.GetPixel(210, 330));
    });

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
        window.MouseMove(new(40, 40));
        var idle = viewport.Cursor;
        window.MouseMove(new(250, 200));
        var selection = viewport.Cursor;
        Assert.NotNull(selection);
        Assert.NotSame(idle, selection);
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
        Assert.Same(idle, viewport.Cursor);
        window.MouseMove(new(270, 220));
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
