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
    public Task ScaleShowsTheSnappedSizeAndReferenceDisplacementUntilCancelled() => InViewport((window, viewport) =>
    {
        static bool Gold(SKBitmap image, int x, int y) =>
            image.GetPixel(x, y) is { Red: > 220, Green: > 150, Blue: < 150 };
        static bool Green(SKBitmap image, int x, int y) =>
            image.GetPixel(x, y) is { Red: < 150, Green: > 190, Blue: > 150 };

        var drawing = viewport.Drawing!;
        viewport.Layout!.ShowGrid = false;
        var rectangle = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Rectangle,
            Points = [new(-100, -50), new(100, 50)]
        };
        drawing.Entities.Add(rectangle);
        viewport.ActiveTool = "Select";
        Click(window, new Point(230, 150));
        viewport.ActiveTool = "Scale";
        window.MouseMove(new Point(400, 200));
        using var start = CapturePixels(window);
        Assert.True(Gold(start, 300, 200));
        // Sample above the pointer, clear of the floating reference prompt.
        Assert.True(start.GetPixel(200, 170).Blue > 200);
        Click(window, new Point(400, 200));

        // The target snaps above the center. The right edge must still move to the right.
        window.MouseMove(new Point(301, 51));
        Assert.Equal("Scale  1.5×", viewport.ToolHint);
        using var enlarged = CapturePixels(window);
        Assert.InRange(enlarged.GetPixel(200, 170).Blue, 60, 140);
        Assert.True(Green(enlarged, 450, 230));
        Assert.True(Gold(enlarged, 430, 200));

        window.MouseMove(new Point(350, 200));
        Assert.Equal("Scale  0.5×", viewport.ToolHint);
        using var reduced = CapturePixels(window);
        Assert.True(Green(reduced, 250, 212));
        Assert.True(Gold(reduced, 380, 200));
        Assert.False(Green(reduced, 450, 230));
        Press(window, PhysicalKey.Escape);
        using var cancelled = CapturePixels(window);
        Assert.False(Green(cancelled, 250, 212));
        Assert.True(cancelled.GetPixel(200, 170).Blue > 200);
        Assert.Equal([new CadPoint(-100, -50), new(100, 50)], rectangle.Points);
    });

    [Fact]
    public void ScalePreviewMatchesTheCommittedSelectionAndLeavesLockedObjectsAlone()
    {
        var layer = new DrawingLayer();
        var locked = new DrawingLayer { IsLocked = true };
        var drawing = new DrawingDocument
        {
            Layers = [layer, locked],
            Entities =
            [
                new() { LayerId = layer.Id, Kind = EntityKind.Rectangle, Points = [new(-80, -50), new(120, 50)] },
                new() { LayerId = layer.Id, Kind = EntityKind.Circle, Points = [new(40, 10)], Radius = 10 },
                new() { LayerId = layer.Id, Kind = EntityKind.Text, Text = "A", TextHeight = 12, Points = [new(20, 0)] },
                new() { LayerId = layer.Id, Kind = EntityKind.Dimension, DimensionOffset = 5, Points = [new(0, 0), new(20, 0)] },
                new() { LayerId = locked.Id, Points = [new(300, 0), new(400, 0)] }
            ]
        };
        var engine = new DrawingCommandEngine(drawing);
        engine.SetSelection(drawing.Entities.Select(entity => entity.Id));
        engine.Execute(DrawingCommand.Scale);
        var pivot = new CadPoint(20, 0);
        Assert.Equal(pivot, engine.Pivot);
        var target = new CadPoint(20, 200);
        Assert.Empty(engine.PreviewScale(target));
        engine.SubmitPoint(pivot);
        Assert.Empty(engine.PreviewScale(target));
        engine.Cancel();
        engine.SubmitPoint(new(120, 0));
        Assert.Empty(engine.PreviewScale(pivot));
        Assert.Empty(engine.PreviewScale(new(20, -100)));
        var preview = engine.PreviewScale(target);
        Assert.Equal(4, preview.Count);
        Assert.Equal(4, preview[0].Points.Count);
        Assert.Equal(new CadPoint(-180, -100), preview[0].Points[0]);
        Assert.Equal(20, preview[1].Radius);
        Assert.Equal(24, preview[2].TextHeight);
        Assert.Equal(10, preview[3].DimensionOffset);
        Assert.False(engine.CanUndo);
        Assert.Equal(2, drawing.Entities[0].Points.Count);
        Assert.Equal(10, drawing.Entities[1].Radius);
        Assert.Equal(12, drawing.Entities[2].TextHeight);
        Assert.Equal(5, drawing.Entities[3].DimensionOffset);

        Assert.True(engine.SubmitPoint(target).Success);
        Assert.Empty(engine.PreviewScale(target));
        for (var i = 0; i < preview.Count; i++)
        {
            Assert.Equal(preview[i].Points, drawing.Entities[i].Points);
            Assert.Equal(preview[i].Radius, drawing.Entities[i].Radius);
            Assert.Equal(preview[i].TextHeight, drawing.Entities[i].TextHeight);
            Assert.Equal(preview[i].DimensionOffset, drawing.Entities[i].DimensionOffset);
        }
        Assert.Equal([new CadPoint(300, 0), new(400, 0)], drawing.Entities[4].Points);
        Assert.True(engine.Execute(DrawingCommand.Undo).Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(10, drawing.Entities[1].Radius);
        Assert.True(engine.Execute(DrawingCommand.Redo).Success);
        Assert.Equal(20, drawing.Entities[1].Radius);
    }
}
