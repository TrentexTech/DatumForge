using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public Task StretchSelectsSharedVerticesAndPreviewsBeforeMovingThem(bool preselect, bool click) => InViewport((window, viewport) =>
    {
        var first = AddGripLine(viewport);
        var second = new DrawingEntity { LayerId = first.LayerId, Points = [new(0, 0), new(0, 100)] };
        var through = new DrawingEntity { LayerId = first.LayerId, Points = [new(-80, -8), new(80, -8)] };
        viewport.Drawing!.Entities.AddRange([second, through]);
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnappingAidsEnabled = false };
        if (!preselect) viewport.ActiveTool = "Stretch";
        if (click)
        {
            window.MouseMove(new(302, 202));
            Click(window, new(302, 202));
        }
        else
        {
            var start = preselect ? new Point(315, 185) : new Point(285, 185);
            var end = preselect ? new Point(285, 215) : new Point(315, 215);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
        }
        if (preselect) viewport.ActiveTool = "Stretch";
        else
        {
            Assert.Contains("2 selected", viewport.ToolHint);
            Press(window, PhysicalKey.Enter);
        }
        window.MouseMove(new(220, 280));
        Assert.Equal("Pick base point", viewport.ToolHint);
        Click(window, new(220, 280));
        window.MouseMove(new(260, 240));
        Assert.Equal(new CadPoint(0, 0), first.Points[1]);
        using var preview = CapturePixels(window);
        Assert.True(preview.GetPixel(270, 180) is { Red: < 150, Green: > 190, Blue: > 150 });
        Click(window, new(260, 240));
        Assert.Equal("Select", viewport.ActiveTool);
        Assert.Equal(new CadPoint(40, 40), first.Points[1]);
        Assert.Equal(first.Points[1], second.Points[0]);
        Assert.Equal(new CadPoint(-100, 0), first.Points[0]);
        Assert.Equal(new CadPoint(0, 100), second.Points[1]);
        Assert.Equal(new CadPoint(-80, -8), through.Points[0]);
        Assert.True(viewport.SubmitCoordinate("UNDO").Success);
        Assert.Equal(new CadPoint(0, 0), first.Points[1]);
        Assert.Equal(first.Points[1], second.Points[0]);
    });

    [Theory]
    [InlineData(EntityKind.Line)]
    [InlineData(EntityKind.Polyline)]
    [InlineData(EntityKind.Rectangle)]
    public Task ChamferPreviewsTwoDistancesBeforeCommittingOneEdit(EntityKind kind) => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        var first = AddGripLine(viewport);
        first.Kind = kind;
        if (kind == EntityKind.Line)
            drawing.Entities.Add(new() { LayerId = first.LayerId, Points = [new(0, 0), new(0, 100)] });
        else first.Points.Add(new(0, 100));
        if (kind == EntityKind.Rectangle) first.Points.Add(new(first.Points[0].X, 100));
        var original = first.Clone();
        viewport.Layout = new LayoutDefinition { SnapToObjects = true, SnapToGrid = true, GridSpacing = 25 };
        viewport.ActiveTool = "Chamfer";
        Click(window, new(250, 200));
        if (kind == EntityKind.Line) Click(window, new(300, 150));
        Assert.Contains("distance", viewport.ToolHint);
        window.KeyTextInput("40");
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("20");
        Assert.Equal("40x20", viewport.CommandText);
        if (kind == EntityKind.Rectangle) Press(window, PhysicalKey.Enter);
        window.MouseMove(new(270, 165));
        Assert.Contains("Click to bevel", viewport.ToolHint);
        using var pixels = CapturePixels(window);
        var pixel = pixels.GetPixel(280, 190);
        Assert.True(pixel.Green > 180 && pixel.Red < 150, $"Missing bevel {pixel}");
        Assert.Equal(original.Points, first.Points);
        Click(window, new(298, 198));
        Assert.Equal("Select", viewport.ActiveTool);
        Assert.Equal(kind == EntityKind.Line ? 3 : 1, drawing.Entities.Count);
        var points = drawing.Entities[^1].Points;
        Assert.Contains(new CadPoint(-40, 0), points);
        Assert.Contains(new CadPoint(0, 20), points);
        Assert.True(viewport.SubmitCoordinate("undo").Success);
        Assert.Equal(kind, first.Kind);
        Assert.Equal(original.Points, first.Points);
        Assert.False(viewport.SubmitCoordinate("undo").Success);
    });

    [Theory]
    [InlineData(EntityKind.Rectangle, 2)]
    [InlineData(EntityKind.Polyline, 3)]
    public Task FilletPicksOnePathAndPreviewsItsNearestCorner(EntityKind kind, int count) => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        var source = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = kind,
            Points = [new(-120, 0), new(0, 0), new(0, 100)]
        };
        if (kind == EntityKind.Rectangle) source.Points.Add(new(-120, 100));
        drawing.Entities.Add(source);
        var original = source.Clone();
        viewport.Layout = new LayoutDefinition { SnapToObjects = true, SnapToGrid = true, GridSpacing = 25 };
        viewport.ActiveTool = "Fillet";
        Assert.Contains("polyline", viewport.ToolHint);
        Click(window, new(210, 200));
        Assert.Contains("radius", viewport.ToolHint);
        window.KeyTextInput("40");
        if (kind == EntityKind.Polyline) Press(window, PhysicalKey.Enter);
        window.MouseMove(new(240, 200));
        AssertProhibition(window, new(240, 200), true);
        window.MouseMove(new(270, 165));
        Assert.Contains("Click to round", viewport.ToolHint);
        using var pixels = CapturePixels(window);
        var pixel = pixels.GetPixel(288, 188);
        Assert.True(pixel.Green > 180 && pixel.Red < 150, $"Missing tangent arc {pixel}");
        Assert.Single(drawing.Entities);
        Assert.Equal(original.Points, source.Points);
        Click(window, new(300, 200));
        Assert.Equal("Select", viewport.ActiveTool);
        Assert.Equal(count, drawing.Entities.Count);
        Assert.Equal(EntityKind.Polyline, source.Kind);
        Assert.Equal(new CadPoint(-40, 0), drawing.Entities[^1].Points[0]);
        Assert.Equal(new CadPoint(0, 40), drawing.Entities[^1].Points[2]);
        Assert.True(viewport.SubmitCoordinate("undo").Success);
        Assert.Equal(kind, Assert.Single(drawing.Entities).Kind);
        Assert.Equal(original.Points, source.Points);
        Assert.False(viewport.SubmitCoordinate("undo").Success);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task FilletShowsTangentArcAndKeepsBothLinesUntilPlacement(bool enter) => InViewport((window, viewport) =>
    {
        var first = AddGripLine(viewport);
        var second = new DrawingEntity { LayerId = first.LayerId, Points = [new(0, 0), new(0, 100)] };
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(second);
        viewport.Layout = new LayoutDefinition { SnapToObjects = true, SnapToGrid = true, GridSpacing = 25 };
        viewport.ActiveTool = "Fillet";
        Assert.Contains("first line", viewport.ToolHint);
        Click(window, new(250, 200));
        Assert.Contains("second line", viewport.ToolHint);
        Click(window, new(300, 150));
        Assert.Contains("radius", viewport.ToolHint);
        window.KeyTextInput("40");
        if (enter) Press(window, PhysicalKey.Enter);
        window.MouseMove(new(350, 150));
        AssertProhibition(window, new(350, 150), true);
        // The readout must leave the arc midpoint at (288.3, 188.3) visible.
        window.MouseMove(new(240, 140));
        Assert.Contains("Click to round", viewport.ToolHint);
        using var pixels = CapturePixels(window);
        var pixel = pixels.GetPixel(288, 188);
        Assert.True(pixel.Green > 180 && pixel.Red < 150, $"Missing tangent arc {pixel}");
        Assert.Equal(2, drawing.Entities.Count);
        Assert.Equal(new CadPoint(0, 0), first.Points[1]);
        Assert.Equal(new CadPoint(0, 0), second.Points[0]);
        Click(window, new(298, 198));
        Assert.Equal("Select", viewport.ActiveTool);
        Assert.Equal(3, drawing.Entities.Count);
        Assert.Equal(new CadPoint(-40, 0), first.Points[1]);
        Assert.Equal(new CadPoint(0, 40), second.Points[0]);
        Assert.Equal(EntityKind.Arc, drawing.Entities[2].Kind);
        Assert.True(viewport.SubmitCoordinate("undo").Success);
        Assert.Equal(2, drawing.Entities.Count);
        Assert.False(viewport.SubmitCoordinate("undo").Success);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task OffsetPreviewsBothSidesBeforeOneClickAndIgnoresSnaps(bool enter) => InViewport((window, viewport) =>
    {
        var source = AddGripLine(viewport);
        viewport.Layout = new LayoutDefinition { SnapToObjects = true, SnapToGrid = true, GridSpacing = 25 };
        viewport.ActiveTool = "Offset";
        Click(window, new(250, 200));
        Assert.Contains("distance", viewport.ToolHint);
        window.KeyTextInput("30");
        if (enter) Press(window, PhysicalKey.Enter);
        window.MouseMove(new(250, 200));
        AssertProhibition(window, new(250, 200), true);
        foreach (var sign in new[] { -1, 1 })
        {
            window.MouseMove(new(250, 200 + sign * 2));
            Assert.Contains("Click to place", viewport.ToolHint);
            using var pixels = CapturePixels(window);
            var pixel = pixels.GetPixel(210, 200 + sign * 30);
            Assert.True(pixel.Green > 190 && pixel.Red < 140, $"Missing offset preview {pixel}");
            Assert.Same(source, Assert.Single(viewport.Drawing!.Entities));
        }
        Click(window, new(250, 202));
        Assert.Equal("Select", viewport.ActiveTool);
        Assert.Equal(new CadPoint(0, -30), viewport.Drawing!.Entities[1].Points[1]);
        Assert.True(viewport.SubmitCoordinate("undo").Success);
        Assert.Same(source, Assert.Single(viewport.Drawing.Entities));
        Assert.False(viewport.SubmitCoordinate("undo").Success);
    });

    [Fact]
    public Task EllipseEditCompatibilityShowsConversionBeforeOffsetAndSupportsUndo() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        var source = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Ellipse,
            Points = [new(0, 0), new(120, 0)],
            Radius = 60
        };
        drawing.Entities.Add(source);
        viewport.Layout = new LayoutDefinition { SnappingAidsEnabled = false, ShowGrid = false };
        viewport.ActiveTool = "Offset";
        Click(window, new(300, 140));
        window.KeyTextInput("10");
        window.MouseMove(new(300, 130));
        Assert.Contains("approximate polyline", viewport.ToolHint);
        Assert.Single(drawing.Entities);
        Click(window, new(300, 130));
        Assert.Equal(EntityKind.Polyline, drawing.Entities[1].Kind);
        Assert.Equal(new CadPoint(130, 0), drawing.Entities[1].Points[0]);
        Assert.True(viewport.SubmitCoordinate("undo").Success);
        Assert.Same(source, Assert.Single(drawing.Entities));
        viewport.ActiveTool = "Split";
        Click(window, new(300, 140));
        Click(window, new(420, 200));
        window.MouseMove(new(180, 200));
        Assert.Contains("two approximate polylines", viewport.ToolHint);
        Click(window, new(180, 200));
        Assert.Equal(2, drawing.Entities.Count);
        Assert.All(drawing.Entities, e => Assert.Equal(EntityKind.Polyline, e.Kind));
    });

    [Fact]
    public Task EscapeClearsFixedOffsetWithoutAddingHistory() => InViewport((window, viewport) =>
    {
        var source = AddGripLine(viewport);
        viewport.ActiveTool = "Offset";
        Click(window, new(250, 200));
        window.KeyTextInput("12");
        Press(window, PhysicalKey.Enter);
        window.MouseMove(new(250, 165));
        Assert.Contains("Click to place", viewport.ToolHint);
        Press(window, PhysicalKey.Escape);
        Assert.Contains("distance", viewport.ToolHint);
        Click(window, new(250, 165));
        Assert.Same(source, Assert.Single(viewport.Drawing!.Entities));
        Assert.False(viewport.SubmitCoordinate("undo").Success);
    });

    [Fact]
    public Task ToolFirstMoveAddsTogglesAndSkipsLockedOverlaps() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        var locked = new DrawingLayer { IsLocked = true };
        drawing.Layers.Add(locked);
        DrawingEntity Line(int y, DrawingLayer layer) => new()
        {
            LayerId = layer.Id,
            Points = [new(-100, y), new(0, y)]
        };
        var first = Line(0, drawing.Layers[0]);
        var second = Line(50, drawing.Layers[0]);
        var fixedLine = Line(0, locked);
        drawing.Entities.AddRange([first, second, fixedLine]);
        viewport.ActiveTool = "Move";
        window.MouseMove(new(250, 200));
        Assert.False(viewport.HasPointTarget);
        Assert.Contains("Select objects", viewport.ToolHint);
        Click(window, new(250, 200));
        Click(window, new(250, 150));
        Click(window, new(350, 100));
        Assert.Contains("2 selected", viewport.ToolHint);
        window.MouseDown(new(250, 150), MouseButton.Left, RawInputModifiers.Control);
        window.MouseUp(new(250, 150), MouseButton.Left);
        Assert.Contains("1 selected", viewport.ToolHint);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Pick base point", viewport.ToolHint);
        Click(window, new(300, 200));
        Click(window, new(400, 200));
        Assert.Equal(new CadPoint(100, 0), first.Points[1]);
        Assert.Equal(new CadPoint(0, 50), second.Points[1]);
        Assert.Equal(new CadPoint(0, 0), fixedLine.Points[1]);
        Assert.Equal("Select", viewport.ActiveTool);
    });

    [Fact]
    public Task ToolFirstWindowAndCrossingCanCancelOrConfirmWithRightClick() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        viewport.ActiveTool = "Copy";
        window.MouseDown(new(190, 170), MouseButton.Left);
        window.MouseMove(new(320, 220));
        window.MouseUp(new(320, 220), MouseButton.Left);
        Assert.Contains("1 selected", viewport.ToolHint);
        Press(window, PhysicalKey.Escape);
        Assert.Equal("Select", viewport.ActiveTool);
        Assert.False(viewport.SubmitCoordinate("undo").Success);
        viewport.ActiveTool = "Copy";
        window.MouseDown(new(255, 170), MouseButton.Left);
        window.MouseMove(new(245, 220));
        window.MouseUp(new(245, 220), MouseButton.Left);
        Assert.Contains("1 selected", viewport.ToolHint);
        window.MouseDown(new(350, 200), MouseButton.Right);
        window.MouseUp(new(350, 200), MouseButton.Right);
        Assert.Equal("Pick base point", viewport.ToolHint);
        Click(window, new(300, 200));
        Click(window, new(300, 100));
        Assert.Equal(2, viewport.Drawing!.Entities.Count);
        Assert.Equal(line.Points[0].X, viewport.Drawing.Entities[1].Points[0].X);
        Assert.Equal(100, viewport.Drawing.Entities[1].Points[0].Y);
    });

    [Theory]
    [InlineData("Split", 250, 3)]
    [InlineData("Trim", 275, 2)]
    [InlineData("Extend", 275, 2)]
    public Task ToolFirstPathPickDoesNotAlsoCutOrExtend(string tool, int pick, int count) => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        var boundaryX = tool == "Extend" ? 50 : -50;
        viewport.Drawing!.Entities.Add(new DrawingEntity
        {
            LayerId = line.LayerId,
            Points = [new(boundaryX, -50), new(boundaryX, 50)]
        });
        viewport.ActiveTool = tool;
        Click(window, new(225, 200));
        Assert.Equal(2, viewport.Drawing.Entities.Count);
        Assert.Equal(new CadPoint(0, 0), line.Points[1]);
        window.MouseMove(new(pick, 200));
        Assert.True(viewport.HasPointTarget);
        Click(window, new(pick, 200));
        Assert.Equal("Select", viewport.ActiveTool);
        Assert.Equal(count, viewport.Drawing.Entities.Count);
        Assert.True(viewport.SubmitCoordinate("undo").Success);
        Assert.False(viewport.SubmitCoordinate("undo").Success);
    });
}
