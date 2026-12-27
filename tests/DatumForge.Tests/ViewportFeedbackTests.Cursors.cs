using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.App.Controls;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using SkiaSharp;
using CursorMode = DatumForge.App.Controls.DrawingViewport.CursorMode;
using SelectionCursor = DatumForge.App.Controls.DrawingViewport.SelectionCursorKind;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    // Compare just the illuminated strokes, excluding guides, crosshair and readout.
    private static bool[] BadgePixels(SKBitmap frame, int centerX, int centerY, double scale = 1)
    {
        var size = (int)(16 * scale);
        var symbol = new bool[size * size];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                symbol[y * size + x] = frame.GetPixel(centerX - size / 2 + x, centerY - size / 2 + y).Blue > 160;
        return symbol;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public Task DrawingToolsHaveDistinctBadgesAtTheSamePoint(double scale) => InViewport((window, viewport) =>
    {
        // Supply valid sources for the tools that begin by picking a curve or a line.
        var drawing = viewport.Drawing!;
        var layer = drawing.Layers[0].Id;
        drawing.Entities.Add(new DrawingEntity { LayerId = layer, Kind = EntityKind.Circle, Points = [new(-100, 50)], Radius = 50 });
        drawing.Entities.Add(new DrawingEntity { LayerId = layer, Points = [new(-150, 100), new(-50, 100)] });
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnappingAidsEnabled = false };
        window.SetRenderScaling(scale);
        window.MouseMove(new(200, 100));
        var symbols = new List<bool[]>();
        foreach (var tool in DrawingCommands.DrawingTools.Where(tool => tool != "Select"))
        {
            viewport.ActiveTool = tool;
            using var frame = CapturePixels(window);
            Assert.Equal("None", viewport.Cursor?.ToString());
            var accent = tool is "DimRadius" or "DimDiameter" or "DimAngular"
                ? new SKColor(0xFF, 0xCA, 0x72) : new SKColor(0x73, 0xE7, 0xBF);
            Assert.Equal(accent, frame.GetPixel((int)(200 * scale), (int)(100 * scale)));
            var symbol = BadgePixels(frame, (int)(216 * scale), (int)(116 * scale), scale);
            Assert.True(symbol.Count(lit => lit) > 10, $"Missing {tool} badge at {scale}x");
            Assert.DoesNotContain(symbols, other => other.AsSpan().SequenceEqual(symbol));
            symbols.Add(symbol);
        }
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public Task ModifyBadgesMatchAcrossSelectionAndPlacement(double scale) => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        // The left half of this line needs both an interior cutter and an extension boundary.
        foreach (var x in new[] { -50, -150 })
            viewport.Drawing!.Entities.Add(new DrawingEntity { LayerId = line.LayerId, Points = [new(x, -50), new(x, 50)] });
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnappingAidsEnabled = false };
        window.SetRenderScaling(scale);
        var symbols = new List<bool[]>();
        var cursors = new HashSet<Cursor>();
        foreach (var tool in DrawingCommands.ModifyTools.Append("Erase"))
        {
            line.Kind = tool == "Explode" ? EntityKind.Polyline : EntityKind.Line;
            viewport.ActiveTool = tool;
            window.MouseMove(new(224, 200));
            Assert.Equal(SelectionCursor.Hover, viewport.ResolveSelectionCursor());
            Assert.NotNull(viewport.Cursor);
            Assert.True(cursors.Add(viewport.Cursor), $"Reused a different tool's cursor for {tool}");
            var badge = DrawingViewport.CreateToolBadge(tool);
            Assert.NotNull(badge);
            using var bitmap = DrawingViewport.CreateSelectionCrosshair(scale, out var center, SelectionCursor.Hover, badge);
            using var stream = new MemoryStream();
            bitmap.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var pixels = SKBitmap.Decode(stream.ToArray());
            Assert.Equal(pixels.Width / 2, center.X);
            Assert.Equal(pixels.Height / 2, center.Y);
            Assert.Equal(SKColors.White, pixels.GetPixel(center.X, center.Y));
            Assert.Equal(0, pixels.GetPixel(center.X + 3, center.Y + 3).Alpha);
            var offset = (int)(12 * scale);
            var symbol = BadgePixels(pixels, center.X + offset, center.Y + offset, scale);
            Assert.True(symbol.Count(lit => lit) > 10, $"Missing {tool} badge at {scale}x");
            Assert.DoesNotContain(symbols, other => other.AsSpan().SequenceEqual(symbol));
            symbols.Add(symbol);

            Click(window, new(224, 200));
            if (tool is "Erase" or "Join" or "Explode")
            {
                Assert.False(viewport.HasPointTarget);
                Assert.True(viewport.HandleEscape());
                Assert.Equal(3, viewport.Drawing!.Entities.Count);
                Assert.Contains(line, viewport.Drawing.Entities);
                continue;
            }
            if (tool is "Fillet" or "Chamfer") Click(window, new(250, 175));
            if (!viewport.HasPointTarget) Press(window, PhysicalKey.Enter);
            if (tool is "Offset" or "Fillet" or "Chamfer")
            {
                Assert.True(viewport.SubmitCoordinate("10").Success);
                window.MouseMove(new(224, 160));
            }
            Assert.Equal("None", viewport.Cursor?.ToString());
            using var placed = CapturePixels(window);
            var badgeY = tool is "Offset" or "Fillet" or "Chamfer" ? 176 : 216;
            Assert.Equal(symbol, BadgePixels(placed, (int)(240 * scale), (int)(badgeY * scale), scale));
            viewport.ActiveTool = "Select";
            viewport.ClearSelection();
        }
    });

    [Fact]
    public Task ModifyCursorsYieldToTogglesAndWindowSelectionAndReturnOnCancel() => InViewport((window, viewport) =>
    {
        AddGripLine(viewport);
        viewport.Focus();
        window.MouseMove(new(250, 200));
        var plain = viewport.Cursor;
        viewport.ActiveTool = "Copy";
        var copy = viewport.Cursor;
        Assert.NotSame(plain, copy);
        window.KeyPressQwerty(PhysicalKey.ControlLeft, RawInputModifiers.Control);
        var add = viewport.Cursor;
        Assert.Equal(SelectionCursor.Add, viewport.ResolveSelectionCursor());
        Assert.NotSame(copy, add);
        window.KeyReleaseQwerty(PhysicalKey.ControlLeft, RawInputModifiers.None);
        Assert.Same(copy, viewport.Cursor);
        Click(window, new(250, 200));
        window.KeyPressQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
        Assert.Equal(SelectionCursor.Remove, viewport.ResolveSelectionCursor());
        Assert.NotSame(copy, viewport.Cursor);
        window.KeyReleaseQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.None);
        Assert.Same(copy, viewport.Cursor);
        Assert.True(viewport.HandleEscape());
        Assert.Same(plain, viewport.Cursor);

        viewport.ActiveTool = "Move";
        var move = viewport.Cursor;
        Assert.NotSame(copy, move);
        window.KeyPressQwerty(PhysicalKey.ControlLeft, RawInputModifiers.Control);
        Assert.Same(add, viewport.Cursor);
        window.KeyReleaseQwerty(PhysicalKey.ControlLeft, RawInputModifiers.None);
        window.MouseDown(new(230, 170), MouseButton.Left);
        window.MouseMove(new(260, 210), RawInputModifiers.LeftMouseButton);
        var enclosure = viewport.Cursor;
        Assert.Equal(SelectionCursor.Window, viewport.ResolveSelectionCursor());
        Assert.NotSame(move, enclosure);
        window.MouseMove(new(210, 200), RawInputModifiers.LeftMouseButton);
        Assert.Equal(SelectionCursor.Crossing, viewport.ResolveSelectionCursor());
        Assert.NotSame(enclosure, viewport.Cursor);
        Assert.True(viewport.HandleEscape());
        Assert.Same(move, viewport.Cursor);
        window.MouseUp(new(210, 200), MouseButton.Left);
        Assert.True(viewport.HandleEscape());
        Assert.Same(plain, viewport.Cursor);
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

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public Task NavigationCursorsKeepTheirHotspotsAndDistinctSymbols(double scale) => InViewport((_, _) =>
    {
        SKBitmap Render(CursorMode mode)
        {
            using var bitmap = DrawingViewport.CreateNavigationCursor(scale, out var hotspot, mode);
            Assert.Equal(bitmap.PixelSize.Width / 2, hotspot.X);
            Assert.Equal(bitmap.PixelSize.Height / 2, hotspot.Y);
            using var stream = new MemoryStream();
            bitmap.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            return SKBitmap.Decode(stream.ToArray());
        }

        using var pan = Render(CursorMode.Pan);
        using var zoom = Render(CursorMode.ZoomWindow);
        using var drag = Render(CursorMode.ZoomDrag);
        var mint = new SKColor(0x73, 0xE7, 0xBF);
        Assert.Equal(0, pan.GetPixel(0, 0).Alpha);
        var origin = pan.Width / 2;
        Assert.Equal(SKColors.White, pan.GetPixel(origin, origin));
        foreach (var direction in new[] { -1, 1 })
        {
            var gap = origin + direction * (int)Math.Round(3 * scale);
            var shaft = origin + direction * (int)(7 * scale);
            var head = origin + direction * (int)Math.Round(10 * scale);
            Assert.Equal(0, pan.GetPixel(gap, origin).Alpha);
            Assert.Equal(0, pan.GetPixel(origin, gap).Alpha);
            Assert.Equal(mint, pan.GetPixel(shaft, origin));
            Assert.Equal(mint, pan.GetPixel(origin, shaft));
            foreach (var side in new[] { -1, 1 })
            {
                var wing = origin + side * (int)Math.Round(2 * scale);
                Assert.True(pan.GetPixel(head, wing).Green > 150);
                Assert.True(pan.GetPixel(wing, head).Green > 150);
            }
        }

        Assert.Equal(zoom.Width, drag.Width);
        var center = zoom.Width / 2;
        var arm = center + (int)(8 * scale);
        var lens = center + (int)(11 * scale);
        foreach (var cursor in new[] { zoom, drag })
        {
            Assert.Equal(SKColors.White, cursor.GetPixel(center, center));
            Assert.Equal(0, cursor.GetPixel(center + 3, center).Alpha);
            Assert.True(cursor.GetPixel(lens + (int)(6 * scale), lens).Blue > 160);
        }
        Assert.Equal(SKColors.White, zoom.GetPixel(arm, center));
        Assert.Equal(mint, drag.GetPixel(arm, center));
        Assert.Equal(0, zoom.GetPixel(lens, lens).Alpha);
        Assert.True(drag.GetPixel(lens, lens).Blue > 160);
    });

    [Fact]
    public Task ZoomDragChangesOnPressAndRestoresSelectionOnReleaseOrCancel() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        window.MouseMove(new(100, 100));
        var selection = viewport.Cursor;
        Assert.Null(viewport.Navigate("ZoomWindow"));
        var ready = viewport.Cursor;
        Assert.NotSame(selection, ready);
        window.MouseDown(new(100, 100), MouseButton.Left);
        var dragging = viewport.Cursor;
        Assert.Equal("BitmapCursor", dragging?.ToString());
        Assert.NotSame(ready, dragging);
        window.MouseMove(new(350, 260), RawInputModifiers.LeftMouseButton);
        Assert.Same(dragging, viewport.Cursor);
        Assert.True(viewport.HandleEscape());
        Assert.Same(selection, viewport.Cursor);
        window.MouseUp(new(350, 260), MouseButton.Left);
        Assert.Equal(1, viewport.Layout!.Zoom);

        Assert.Null(viewport.Navigate("ZoomWindow"));
        Assert.Same(ready, viewport.Cursor);
        window.MouseDown(new(350, 260), MouseButton.Left);
        Assert.Same(dragging, viewport.Cursor);
        window.MouseMove(new(100, 100), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new(100, 100), MouseButton.Left);
        Assert.Same(selection, viewport.Cursor);
        Assert.True(viewport.Layout.Zoom > 1);
        window.MouseWheel(new(100, 100), new(0, -1));
        Assert.Same(selection, viewport.Cursor);
    });

    [Fact]
    public Task ScalingRefreshesPanAndBothZoomCursorsDuringNavigation() => InViewport((window, viewport) =>
    {
        window.MouseMove(new(150, 100));
        var original = viewport.Cursor;
        window.MouseDown(new(150, 100), MouseButton.Middle);
        var pan = viewport.Cursor;
        window.SetRenderScaling(1.25);
        Assert.NotSame(pan, viewport.Cursor);
        Assert.Equal("BitmapCursor", viewport.Cursor?.ToString());
        window.MouseUp(new(150, 100), MouseButton.Middle);
        Assert.Same(original, viewport.Cursor);
        Assert.Null(viewport.Navigate("ZoomWindow"));
        var zoom = viewport.Cursor;
        window.SetRenderScaling(1.5);
        Assert.NotSame(zoom, viewport.Cursor);
        window.MouseDown(new(150, 100), MouseButton.Left);
        var drag = viewport.Cursor;
        window.SetRenderScaling(2);
        Assert.NotSame(drag, viewport.Cursor);
        Assert.Equal("BitmapCursor", viewport.Cursor?.ToString());
        window.MouseUp(new(150, 100), MouseButton.Left);
        Assert.Same(original, viewport.Cursor);
    });

    [Fact]
    public Task NavigationAndSelectionReplaceBothPointCursorMarkers() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, GridSpacing = 100 };
        window.MouseMove(new(219, 138));
        using var original = CapturePixels(window);
        var badge = original.GetPixel(216, 116);
        Assert.Equal(new SKColor(0xD6, 0xEC, 0xFF), badge);
        void CheckNativeCursor()
        {
            Assert.Equal("BitmapCursor", viewport.Cursor?.ToString());
            using var frame = CapturePixels(window);
            Assert.NotEqual(original.GetPixel(200, 100), frame.GetPixel(200, 100));
            Assert.NotEqual(badge, frame.GetPixel(216, 116));
            Assert.NotEqual(SKColors.White, frame.GetPixel(219, 138));
        }

        window.MouseDown(new(219, 138), MouseButton.Middle);
        var pan = viewport.Cursor;
        CheckNativeCursor();
        window.MouseUp(new(219, 138), MouseButton.Middle);
        Assert.Null(viewport.Navigate("ZoomWindow"));
        var zoom = viewport.Cursor;
        Assert.NotSame(pan, zoom);
        CheckNativeCursor();
        Assert.True(viewport.HandleEscape());
        using var restored = CapturePixels(window);
        Assert.True(original.GetPixelSpan().SequenceEqual(restored.GetPixelSpan()));
        viewport.ActiveTool = "Select";
        CheckNativeCursor();
        Assert.NotSame(pan, viewport.Cursor);
        Assert.NotSame(zoom, viewport.Cursor);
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
        Assert.Equal("BitmapCursor", zoom?.ToString());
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
        var pan = viewport.Cursor;
        Assert.Equal("BitmapCursor", pan?.ToString());
        window.MouseMove(new(360, 240), RawInputModifiers.MiddleMouseButton);
        Assert.Same(pan, viewport.Cursor);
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
        var pan = viewport.Cursor;
        Assert.Equal("BitmapCursor", pan?.ToString());
        viewport.ActiveTool = "Line";
        Assert.Same(pan, viewport.Cursor);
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
