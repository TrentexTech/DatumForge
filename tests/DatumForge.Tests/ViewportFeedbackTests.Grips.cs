using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.App.Controls;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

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
