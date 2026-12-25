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
    public Task RotationShowsTheSignedSweepAndGhostUntilCancelled() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        viewport.Layout!.ShowGrid = false;
        var rectangle = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Rectangle,
            Points = [new(-150, -75), new(150, 75)]
        };
        drawing.Entities.Add(rectangle);
        viewport.ActiveTool = "Select";
        Click(window, new Point(225, 125));
        viewport.ActiveTool = "Rotate";
        window.MouseMove(new Point(450, 200));
        static bool Gold(SKBitmap image, int x, int y) =>
            image.GetPixel(x, y) is { Red: > 220, Green: > 150, Blue: < 150 };
        static bool Green(SKBitmap image, int x, int y) =>
            image.GetPixel(x, y) is { Red: < 150, Green: > 190, Blue: > 150 };

        using var start = CapturePixels(window);
        Assert.True(Gold(start, 300, 200));
        Assert.True(start.GetPixel(190, 275).Blue > 200);
        Click(window, new Point(450, 200));
        window.MouseMove(new Point(301, 51)); // Snaps to the grid directly above the pivot.
        Assert.Equal("Rotation  90°", viewport.ToolHint);
        using var preview = CapturePixels(window);
        Assert.InRange(preview.GetPixel(190, 275).Blue, 60, 140);
        Assert.True(Green(preview, 225, 290));
        Assert.True(Gold(preview, 345, 154));
        Assert.False(Gold(preview, 254, 245));

        // Same destination, but the typed clockwise sweep takes the long way around.
        window.KeyTextInput("-270");
        Assert.Equal("Rotation  -270°", viewport.ToolHint);
        using var typed = CapturePixels(window);
        Assert.True(Green(typed, 225, 290));
        Assert.False(Gold(typed, 345, 154));
        Assert.True(Gold(typed, 254, 245));
        Press(window, PhysicalKey.Escape);
        Press(window, PhysicalKey.Escape);
        using var cancelled = CapturePixels(window);
        Assert.False(Green(cancelled, 225, 290));
        Assert.True(cancelled.GetPixel(190, 275).Blue > 200);
        Assert.Equal([new CadPoint(-150, -75), new(150, 75)], rectangle.Points);
    });

    [Fact]
    public Task RotationPreviewIncludesObjectsMovingIntoTheIndexedView() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        AddDistantLines(drawing);
        var layer = drawing.Layers[0].Id;
        drawing.Entities.AddRange([
            new() { LayerId = layer, Points = [new(-50, 250), new(50, 250)] },
            new() { LayerId = layer, Points = [new(-50, -250), new(50, -250)] }
        ]);
        viewport.Layout = new LayoutDefinition { Zoom = 0.5, ShowGrid = false };
        viewport.ActiveTool = "Select";
        window.MouseDown(new Point(250, 50), MouseButton.Left);
        window.MouseMove(new Point(350, 350));
        window.MouseUp(new Point(350, 350), MouseButton.Left);
        viewport.ActiveTool = "Rotate";
        viewport.Layout = new LayoutDefinition { ShowGrid = false };
        Click(window, new Point(400, 200));
        window.MouseMove(new Point(300, 100));
        using var preview = CapturePixels(window);
        Assert.True(preview.GetPixel(50, 210).Green > 190);
        Assert.True(preview.GetPixel(550, 210).Green > 190);
    });

    [Fact]
    public void RotationPreviewMatchesOneUndoableEditAndExcludesLockedObjects()
    {
        var layer = new DrawingLayer();
        var locked = new DrawingLayer { IsLocked = true };
        var drawing = new DrawingDocument
        {
            Layers = [layer, locked],
            Entities =
            [
                new() { LayerId = layer.Id, Kind = EntityKind.Rectangle, Points = [new(-100, -50), new(100, 50)] },
                new() { LayerId = layer.Id, Kind = EntityKind.Text, Text = "A", TextRotationDegrees = 15, Points = [new(0, 0)] },
                new() { LayerId = layer.Id, Kind = EntityKind.Dimension, DimensionAxisDegrees = 0, DimensionOffset = 5,
                    Points = [new(10, 10), new(20, 10)] },
                new() { LayerId = locked.Id, Points = [new(300, 0), new(400, 0)] }
            ]
        };
        var engine = new DrawingCommandEngine(drawing);
        engine.SetSelection(drawing.Entities.Select(entity => entity.Id));
        engine.Execute(DrawingCommand.Rotate);
        Assert.Equal(new CadPoint(0, 0), engine.Pivot);
        var target = new CadPoint(0, 100);
        Assert.Empty(engine.PreviewRotation(target));
        engine.SubmitPoint(new(100, 0));
        Assert.Empty(engine.PreviewRotation(new(0, 0)));
        Assert.Empty(engine.PreviewRotation(new(100, 0)));
        var preview = engine.PreviewRotation(target);
        Assert.Equal(3, preview.Count);
        Assert.Equal(4, preview[0].Points.Count);
        Assert.Equal(105, preview[1].TextRotationDegrees, 8);
        Assert.Equal(-90, preview[2].DimensionAxisDegrees);
        Assert.Equal(-5, preview[2].DimensionOffset);
        Assert.Equal(2, drawing.Entities[0].Points.Count);
        Assert.Equal(15, drawing.Entities[1].TextRotationDegrees);
        Assert.Equal(5, drawing.Entities[2].DimensionOffset);
        Assert.False(engine.CanUndo);

        Assert.True(engine.SubmitPoint(target).Success);
        Assert.Empty(engine.PreviewRotation(target));
        for (var i = 0; i < preview.Count; i++)
        {
            Assert.Equal(preview[i].Points, drawing.Entities[i].Points);
            Assert.Equal(preview[i].TextRotationDegrees, drawing.Entities[i].TextRotationDegrees);
            Assert.Equal(preview[i].DimensionAxisDegrees, drawing.Entities[i].DimensionAxisDegrees);
            Assert.Equal(preview[i].DimensionOffset, drawing.Entities[i].DimensionOffset);
        }
        Assert.Equal([new CadPoint(300, 0), new(400, 0)], drawing.Entities[3].Points);
        Assert.True(engine.Execute(DrawingCommand.Undo).Success);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute(DrawingCommand.Redo).Success);
        Assert.Equal(preview[0].Points, drawing.Entities[0].Points);
    }
}
