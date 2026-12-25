using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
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
