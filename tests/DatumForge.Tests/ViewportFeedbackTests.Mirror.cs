using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using SkiaSharp;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Fact]
    public Task MirrorFollowsTheSnappedAxisAndTypedDirectionUntilCancelled() => InViewport((window, viewport) =>
    {
        static bool Gold(SKBitmap image, int x, int y) =>
            image.GetPixel(x, y) is { Red: > 220, Green: > 150, Blue: < 150 };
        static bool Green(SKBitmap image, int x, int y) =>
            image.GetPixel(x, y) is { Red: < 150, Green: > 190, Blue: > 150 };

        var drawing = viewport.Drawing!;
        // Leave room on the right for the readout even with wider font metrics.
        // Keep the drawing origin at (300, 200) and all pointer and pixel coordinates fixed.
        window.Width = 1000;
        window.UpdateLayout();
        viewport.Layout!.Pan = new(-200, 0);
        viewport.Layout.ShowGrid = false;
        var rectangle = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Rectangle,
            Points = [new(-225, -100), new(-125, 0)]
        };
        drawing.Entities.Add(rectangle);
        viewport.ActiveTool = "Select";
        Click(window, new Point(75, 230));
        viewport.ActiveTool = "Mirror";
        window.MouseMove(new Point(301, 174));
        Assert.Equal("Pick first axis point", viewport.ToolHint);
        Click(window, new Point(301, 174));
        Assert.Equal("Pick a different second axis point", viewport.ToolHint);
        Assert.Equal("Axis start  (0,25)", viewport.ReferenceText);

        window.MouseMove(new Point(301, 74));
        Assert.Equal("Axis  100 in    90°", viewport.ToolHint);
        using var vertical = CapturePixels(window);
        Assert.True(Gold(vertical, 300, 175));
        // The entire interior of the picked segment must be solid, unlike the dashed extension.
        for (var y = 95; y <= 155; y++)
            Assert.True(Gold(vertical, 300, y), $"Missing gold mirror axis at (300, {y}): {vertical.GetPixel(300, y)}");
        Assert.InRange(vertical.GetPixel(75, 230).Blue, 60, 140);
        Assert.True(Green(vertical, 425, 230));
        Assert.True(Green(vertical, 525, 230));
        Assert.True(Gold(vertical, 400, 250));

        // Override the vertical pointer direction without moving the mouse.
        window.KeyTextInput("125");
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("0");
        using var horizontal = CapturePixels(window);
        Assert.True(Gold(horizontal, 360, 175));
        Assert.False(Gold(horizontal, 300, 120));
        Assert.True(Green(horizontal, 75, 100));
        Assert.False(Green(horizontal, 425, 230));
        Assert.False(Green(horizontal, 525, 230));
        Press(window, PhysicalKey.Escape);
        Press(window, PhysicalKey.Escape);
        using var cancelled = CapturePixels(window);
        Assert.False(Green(cancelled, 75, 100));
        Assert.False(Green(cancelled, 525, 230));
        Assert.False(Gold(cancelled, 300, 175));
        Assert.False(Gold(cancelled, 360, 175));
        Assert.True(cancelled.GetPixel(75, 230).Blue > 200);
        Assert.Equal([new CadPoint(-225, -100), new(-125, 0)], rectangle.Points);
    });

    [Fact]
    public void MirrorPreviewMatchesTheCommittedReflectionAndLeavesLockedObjectsAlone()
    {
        var layer = new DrawingLayer();
        var locked = new DrawingLayer { IsLocked = true };
        var drawing = new DrawingDocument
        {
            Layers = [layer, locked],
            Entities =
            [
                new() { LayerId = layer.Id, Kind = EntityKind.Rectangle, Points = [new(10, 0), new(30, 20)] },
                new() { LayerId = layer.Id, Kind = EntityKind.Circle, Points = [new(10, 20)], Radius = 4 },
                new() { LayerId = layer.Id, Kind = EntityKind.Text, Text = "A", TextRotationDegrees = 30, Points = [new(10, 0)] },
                new() { LayerId = layer.Id, Kind = EntityKind.Dimension, DimensionOffset = 5, Points = [new(0, 0), new(20, 0)] },
                new() { LayerId = locked.Id, Points = [new(300, 0), new(400, 0)] }
            ]
        };
        var engine = new DrawingCommandEngine(drawing);
        engine.SetSelection(drawing.Entities.Select(entity => entity.Id));
        engine.Execute(DrawingCommand.Mirror);
        Assert.Null(engine.Pivot);
        var start = new CadPoint(0, 0);
        var end = new CadPoint(50, 50);
        Assert.Empty(engine.PreviewMirror(end));
        engine.SubmitPoint(start);
        Assert.Empty(engine.PreviewMirror(start));
        Assert.False(engine.SubmitPoint(start).Success);
        var preview = engine.PreviewMirror(end);
        Assert.Equal(4, preview.Count);
        Assert.Equal(4, preview[0].Points.Count);
        Assert.Equal(new CadPoint(20, 10), preview[1].Points[0]);
        Assert.Equal(4, preview[1].Radius);
        Assert.Equal(60, preview[2].TextRotationDegrees, 8);
        Assert.Equal(-5, preview[3].DimensionOffset);
        Assert.False(engine.CanUndo);
        Assert.Equal(2, drawing.Entities[0].Points.Count);
        Assert.Equal(new CadPoint(10, 20), drawing.Entities[1].Points[0]);
        Assert.Equal(30, drawing.Entities[2].TextRotationDegrees);
        Assert.Equal(5, drawing.Entities[3].DimensionOffset);

        Assert.True(engine.SubmitPoint(end).Success);
        Assert.Empty(engine.PreviewMirror(end));
        Assert.Null(engine.MirrorSourceCenter);
        for (var i = 0; i < preview.Count; i++)
        {
            Assert.Equal(preview[i].Points, drawing.Entities[i].Points);
            Assert.Equal(preview[i].TextRotationDegrees, drawing.Entities[i].TextRotationDegrees);
            Assert.Equal(preview[i].DimensionOffset, drawing.Entities[i].DimensionOffset);
        }
        Assert.Equal([new CadPoint(300, 0), new(400, 0)], drawing.Entities[4].Points);
        Assert.True(engine.Execute(DrawingCommand.Undo).Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(5, drawing.Entities[3].DimensionOffset);
        Assert.True(engine.Execute(DrawingCommand.Redo).Success);
        Assert.Equal(-5, drawing.Entities[3].DimensionOffset);
    }
}
