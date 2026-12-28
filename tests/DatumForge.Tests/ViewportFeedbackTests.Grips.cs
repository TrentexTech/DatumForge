using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.App.Controls;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using SelectionCursor = DatumForge.App.Controls.DrawingViewport.SelectionCursorKind;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    private static DrawingEntity AddGripLine(DrawingViewport viewport)
    {
        viewport.ActiveTool = "Select";
        var drawing = viewport.Drawing!;
        var line = new DrawingEntity
        {
            Kind = EntityKind.Line,
            LayerId = drawing.Layers[0].Id,
            Points = [new(-100, 0), new(0, 0)]
        };
        drawing.Entities.Add(line);
        return line;
    }

    [Theory]
    [InlineData(EntityKind.Line)]
    [InlineData(EntityKind.Polyline)]
    [InlineData(EntityKind.Arc)]
    [InlineData(EntityKind.Dimension)]
    [InlineData(EntityKind.Text)]
    [InlineData(EntityKind.Rectangle)]
    [InlineData(EntityKind.Circle)]
    public Task GripCursorFollowsEachHandleAndItsSnappedPlacement(EntityKind kind) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        var drawing = viewport.Drawing!;
        var entity = new DrawingEntity
        {
            Kind = kind,
            LayerId = drawing.Layers[0].Id,
            Points = kind switch
            {
                EntityKind.Circle or EntityKind.Text => [new(0, 0)],
                EntityKind.Rectangle => [new(-100, -50), new(0, 0)],
                EntityKind.Arc or EntityKind.Polyline => [new(-100, 0), new(-50, 50), new(0, 0)],
                _ => [new(-100, 0), new(0, 0)]
            },
            Radius = 50,
            Text = "Label",
            TextHeight = 12
        };
        drawing.Entities.Add(entity);
        var engine = new DrawingCommandEngine(drawing) { Layout = viewport.Layout };
        viewport.CommandEngine = engine;
        engine.SetSelection([entity.Id]);

        foreach (var handle in EntityGrip.Handles(entity))
        {
            var point = new Point(300 + handle.Position.X, 200 - handle.Position.Y);
            window.MouseMove(point);
            var expected = kind switch
            {
                EntityKind.Text => SelectionCursor.GripMove,
                EntityKind.Rectangle => SelectionCursor.GripCorner,
                EntityKind.Circle => handle.Index == 0 ? SelectionCursor.GripMove : SelectionCursor.GripRadius,
                _ => SelectionCursor.GripPoint
            };
            Assert.Equal(expected, viewport.ResolveSelectionCursor());
            var hover = viewport.Cursor;
            Click(window, point);
            window.MouseMove(new(372, 123));
            Assert.Equal("None", viewport.Cursor?.ToString());
            Assert.Equal("Grid", viewport.SnapModeText);
            using var frame = CapturePixels(window);
            Assert.True(frame.GetPixel(375, 125).Green > 180);
            // The same gold symbol follows the grid target, independent of the raw pointer.
            using var native = DrawingViewport.CreateSelectionCrosshair(1, out var center, expected);
            using var stream = new MemoryStream();
            native.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var cursor = SkiaSharp.SKBitmap.Decode(stream.ToArray());
            var gold = new SkiaSharp.SKColor(0xFF, 0xCA, 0x72);
            var count = 0;
            for (var y = 3; y <= 16; y++)
                for (var x = 3; x <= 16; x++)
                {
                    if (cursor.GetPixel(center.X + x, center.Y + y) != gold) continue;
                    Assert.Equal(gold, frame.GetPixel(375 + 6 + x, 125 + 6 + y));
                    count++;
                }
            Assert.True(count > 5);
            Assert.True(viewport.HandleEscape());
            window.MouseMove(point);
            Assert.Same(hover, viewport.Cursor);
        }
    });

    [Fact]
    public Task GripBadgeStaysVisibleWhenDraggingToTheBottomRightEdge() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        viewport.Layout = new LayoutDefinition { SnappingAidsEnabled = false };
        Click(window, new(250, 200));
        window.MouseDown(new(300, 200), MouseButton.Left);
        window.MouseMove(new(596, 396), RawInputModifiers.LeftMouseButton);
        using var frame = CapturePixels(window);
        Assert.Equal(new SkiaSharp.SKColor(0xFF, 0xCA, 0x72), frame.GetPixel(582, 376));
        window.MouseUp(new(596, 396), MouseButton.Left);
        Assert.Equal(new CadPoint(296, -196), line.Points[1]);
        Assert.Equal(SelectionCursor.GripPoint, viewport.ResolveSelectionCursor());
    });

    [Theory]
    [InlineData(PhysicalKey.ControlLeft, RawInputModifiers.Control)]
    [InlineData(PhysicalKey.ShiftLeft, RawInputModifiers.Shift)]
    public Task StationaryGripYieldsToSelectionAndUnavailableEdits(PhysicalKey key, RawInputModifiers modifier)
        => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        Click(window, new(250, 200));
        window.MouseMove(new(300, 200));
        var grip = viewport.Cursor;
        Assert.Equal(SelectionCursor.GripPoint, viewport.ResolveSelectionCursor());
        window.KeyPressQwerty(key, modifier);
        Assert.Equal(SelectionCursor.Remove, viewport.ResolveSelectionCursor());
        Assert.NotSame(grip, viewport.Cursor);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Assert.Same(grip, viewport.Cursor);
        viewport.CommandText = "move";
        Assert.Equal(SelectionCursor.Hover, viewport.ResolveSelectionCursor());
        viewport.CommandText = "";
        Assert.Same(grip, viewport.Cursor);
        viewport.PropertyPreview = [line.Clone()];
        Assert.Equal(SelectionCursor.Hover, viewport.ResolveSelectionCursor());
        viewport.PropertyPreview = null;
        Assert.Same(grip, viewport.Cursor);
        viewport.Drawing!.Layers[0].IsLocked = true;
        viewport.LayerStyleRevision++;
        Assert.Equal(SelectionCursor.Locked, viewport.ResolveSelectionCursor());
    });

    [Fact]
    public Task BezierPreviewAndOffCurveHandlesFollowThePointer() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { SnappingAidsEnabled = false, ShowGrid = false };
        viewport.ActiveTool = "Bezier";
        Click(window, new(150, 300));
        window.MouseMove(new(150, 60));
        Assert.Contains("first handle", viewport.ToolHint);
        Click(window, new(150, 60));
        Click(window, new(400, 80));
        Press(window, PhysicalKey.Backspace);
        window.MouseMove(new(450, 60));
        Assert.Contains("second handle", viewport.ToolHint);
        Click(window, new(450, 60));
        window.MouseMove(new(450, 300));
        Assert.Contains("endpoint", viewport.ToolHint);
        using var preview = CapturePixels(window);
        Assert.Contains(Enumerable.Range(290, 20), x => preview.GetPixel(x, 120).Green > 100);
        Assert.Empty(viewport.Drawing!.Entities);
        Click(window, new(450, 300));
        var curve = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal(EntityKind.Bezier, curve.Kind);
        viewport.ActiveTool = "Select";
        Click(window, new(300, 120));
        window.MouseMove(new(40, 350));
        using var selected = CapturePixels(window);
        Assert.True(selected.GetPixel(150, 60) is { Blue: > 200, Green: > 180, Red: < 140 });
        window.MouseMove(new(150, 60));
        Assert.Equal(SelectionCursor.GripPoint, viewport.ResolveSelectionCursor());
        window.MouseDown(new(150, 60), MouseButton.Left);
        window.MouseMove(new(100, 100), RawInputModifiers.LeftMouseButton);
        Assert.Equal(new CadPoint(-150, 140), curve.Points[1]);
        window.MouseUp(new(100, 100), MouseButton.Left);
        Assert.Equal(new CadPoint(-200, 100), curve.Points[1]);
        Assert.Equal(new CadPoint(-150, -100), curve.Points[0]);
        Assert.True(viewport.SubmitCoordinate("undo").Success);
        Assert.Equal(new CadPoint(-150, 140), curve.Points[1]);
    });

    [Fact]
    public Task GripDragPreviewsSnapsAndKeepsSelectionThroughUndo() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        var engine = new DrawingCommandEngine(viewport.Drawing) { Layout = viewport.Layout };
        viewport.CommandEngine = engine;
        var other = line.Clone();
        other.Id = Guid.NewGuid();
        other.Points = [new(43, 62), new(140, 62)];
        viewport.Drawing!.Entities.Add(other);
        Click(window, new(250, 200));
        window.MouseDown(new(301, 202), MouseButton.Left);
        window.MouseMove(new(344, 140));
        Assert.Equal("Endpoint", viewport.SnapModeText);
        Assert.Equal(new CadPoint(0, 0), line.Points[1]);
        Assert.False(engine.CanUndo);
        using var frame = CapturePixels(window);
        Assert.True(frame.GetPixel(271, 169).Green > 140);
        window.MouseUp(new(344, 140), MouseButton.Left);
        Assert.Equal(new CadPoint(43, 62), line.Points[1]);
        Assert.Contains(line.Id, engine.Selection);
        Assert.False(viewport.HasPointTarget);
        Assert.True(viewport.SubmitCoordinate("undo").Success);
        Assert.Equal(new CadPoint(0, 0), line.Points[1]);
        Assert.False(engine.CanUndo);
        Assert.True(viewport.SubmitCoordinate("redo").Success);
        Assert.Equal(new CadPoint(43, 62), line.Points[1]);
    });

    [Fact]
    public Task GripClickAcceptsLengthAndAngleAndEscCancelsADrag() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        Click(window, new(250, 200));
        window.MouseDown(new(300, 200), MouseButton.Left);
        window.MouseMove(new(320, 160));
        Press(window, PhysicalKey.Escape);
        window.MouseUp(new(320, 160), MouseButton.Left);
        Assert.Equal(new CadPoint(0, 0), line.Points[1]);
        Assert.False(viewport.HasPointTarget);
        Click(window, new(300, 200));
        window.KeyTextInput("125");
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("90");
        Assert.Equal("125<90", viewport.CommandText);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(-100, 125), line.Points[1]);
        Assert.Equal("", viewport.CommandText);
        Assert.False(viewport.HasPointTarget);
    });

    [Fact]
    public Task SmallGripMoveDoesNotSnapToItselfAndShiftStillToggles() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        viewport.Layout!.SnapToGrid = false;
        viewport.Layout.OrthographicTracking = true;
        Click(window, new(250, 200));
        Click(window, new(300, 200));
        window.MouseMove(new(307, 196));
        Assert.Equal("Ortho", viewport.SnapModeText);
        Click(window, new(307, 196));
        Assert.Equal(new CadPoint(7, 0), line.Points[1]);
        window.MouseDown(new(307, 200), MouseButton.Left, RawInputModifiers.Shift);
        window.MouseUp(new(307, 200), MouseButton.Left);
        Assert.False(viewport.HasPointTarget);
        Click(window, new(307, 200));
        Assert.False(viewport.HasPointTarget);
    });

    [Fact]
    public Task CornerDragPreviewsBothEdgesAtNonDefaultZoom() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { Zoom = 2, GridSpacing = 12.5 };
        var drawing = viewport.Drawing!;
        var rectangle = new DrawingEntity
        {
            Kind = EntityKind.Rectangle,
            LayerId = drawing.Layers[0].Id,
            Points = [new(-100, -50), new(0, -50), new(0, 0), new(-100, 0)]
        };
        drawing.Entities.Add(rectangle);
        Click(window, new(175, 300));
        window.MouseDown(new(300, 200), MouseButton.Left);
        window.MouseMove(new(451, 77));
        Assert.Equal("Grid", viewport.SnapModeText);
        Assert.Contains("175", viewport.ToolHint);
        Assert.Contains("112.5", viewport.ToolHint);
        using var frame = CapturePixels(window);
        Assert.True(frame.GetPixel(200, 75).Green > 140);
        Assert.True(frame.GetPixel(450, 250).Green > 140);
        window.MouseUp(new(451, 77), MouseButton.Left);
        Assert.Equal([new(-100, -50), new(75, -50), new(75, 62.5), new(-100, 62.5)], rectangle.Points);
    });

    [Fact]
    public Task CircleQuadrantResizesAndCenterMovesWithoutResizing() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        var drawing = viewport.Drawing!;
        var circle = new DrawingEntity
        {
            Kind = EntityKind.Circle,
            LayerId = drawing.Layers[0].Id,
            Radius = 50,
            Points = [new(0, 0), new(30, 40)]
        };
        drawing.Entities.Add(circle);
        Click(window, new(350, 200));
        Click(window, new(300, 150));
        Assert.True(viewport.SubmitCoordinate("62.5").Success);
        Assert.Equal(62.5, circle.Radius);
        window.MouseDown(new(300, 200), MouseButton.Left);
        window.MouseUp(new(331, 154), MouseButton.Left);
        Assert.Equal(new CadPoint(25, 50), circle.Points[0]);
        Assert.Equal(new CadPoint(25, 112.5), circle.Points[1]);
        Assert.Equal(62.5, circle.Radius);
    });

    [Fact]
    public Task LockedGripCannotStartAndInvalidTargetCanBeCorrected() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        var layer = viewport.Drawing!.Layers[0];
        layer.IsLocked = true;
        Click(window, new(250, 200));
        Click(window, new(300, 200));
        Assert.False(viewport.HasPointTarget);
        layer.IsLocked = false;
        Click(window, new(300, 200));
        Assert.False(viewport.SubmitCoordinate("-100,0").Success);
        Assert.True(viewport.HasPointTarget);
        Assert.Equal(new CadPoint(0, 0), line.Points[1]);
        Assert.True(viewport.SubmitCoordinate("@10,5").Success);
        Assert.Equal(new CadPoint(10, 5), line.Points[1]);
    });
}
