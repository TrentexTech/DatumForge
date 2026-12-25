using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using SkiaSharp;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Theory]
    [InlineData("Move")]
    [InlineData("Copy")]
    public Task TranslationPreviewTracksSnapsAndTypedDistanceUntilCancelled(string tool) => InViewport((window, viewport) =>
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
            Points = [new(-225, -100), new(-125, 0)]
        };
        drawing.Entities.Add(rectangle);
        viewport.ActiveTool = "Select";
        Click(window, new Point(75, 230));
        viewport.ActiveTool = tool;
        window.MouseMove(new Point(176, 299));
        Assert.Equal("Pick base point", viewport.ToolHint);
        Click(window, new Point(176, 299));
        Assert.Equal("Base  (-125,-100)", viewport.ReferenceText);
        Assert.Equal("Pick a target away from the base point", viewport.ToolHint);

        window.MouseMove(new Point(476, 301));
        Assert.Equal($"{tool}    ΔX  300 in    ΔY  0 in", viewport.ToolHint);
        using var snapped = CapturePixels(window);
        Assert.True(Gold(snapped, 175, 300));
        Assert.True(Gold(snapped, 310, 300));
        Assert.True(Green(snapped, 475, 230));
        var blue = snapped.GetPixel(75, 230).Blue;
        if (tool == "Move") Assert.InRange(blue, 60, 140);
        else Assert.True(blue > 200);

        window.KeyTextInput("200");
        using var typed = CapturePixels(window);
        Assert.True(Green(typed, 375, 230));
        Assert.False(Green(typed, 475, 230));
        Press(window, PhysicalKey.Escape);
        Press(window, PhysicalKey.Escape);
        using var cancelled = CapturePixels(window);
        Assert.False(Gold(cancelled, 175, 300));
        Assert.False(Green(cancelled, 375, 230));
        Assert.False(Green(cancelled, 475, 230));
        Assert.True(cancelled.GetPixel(75, 230).Blue > 200);
        Assert.Same(rectangle, Assert.Single(drawing.Entities));
        Assert.Equal([new CadPoint(-225, -100), new(-125, 0)], rectangle.Points);
    });

    [Theory]
    [InlineData(DrawingCommand.Move)]
    [InlineData(DrawingCommand.Copy)]
    public void TranslationPreviewMatchesEditableGeometryWithoutCreatingObjectsOrHistory(DrawingCommand tool)
    {
        var layer = new DrawingLayer();
        var locked = new DrawingLayer { IsLocked = true };
        var rectangle = new DrawingEntity { LayerId = layer.Id, Kind = EntityKind.Rectangle, Points = [new(10, 0), new(30, 20)] };
        var circle = new DrawingEntity { LayerId = layer.Id, Kind = EntityKind.Circle, Points = [new(10, 20)], Radius = 4 };
        var edge = new DrawingEntity { LayerId = locked.Id, Points = [new(300, 0), new(400, 0)] };
        var drawing = new DrawingDocument { Layers = [layer, locked], Entities = [rectangle, circle, edge] };
        var engine = new DrawingCommandEngine(drawing);
        engine.SetSelection(drawing.Entities.Select(entity => entity.Id));
        engine.Execute(tool);
        Assert.Null(engine.Pivot);
        var start = new CadPoint(50, -10);
        var end = new CadPoint(-10, 40);
        Assert.Empty(engine.PreviewTranslation(end));
        engine.SubmitPoint(start);
        Assert.Empty(engine.PreviewTranslation(start));
        Assert.False(engine.SubmitPoint(start).Success);
        var preview = engine.PreviewTranslation(end);
        Assert.Equal(2, preview.Count);
        Assert.Equal(4, preview[0].Points.Count);
        Assert.Equal(new CadPoint(-50, 50), preview[0].Points[0]);
        Assert.Equal(new CadPoint(-50, 70), preview[1].Points[0]);
        Assert.Equal(4, preview[1].Radius);
        Assert.False(engine.CanUndo);
        Assert.Equal(3, drawing.Entities.Count);
        Assert.Equal(2, rectangle.Points.Count);
        Assert.Equal(new CadPoint(10, 20), circle.Points[0]);

        Assert.True(engine.SubmitPoint(end).Success);
        Assert.Empty(engine.PreviewTranslation(end));
        Assert.Null(engine.TranslationSourceBounds);
        var copy = tool == DrawingCommand.Copy;
        Assert.Equal(copy ? 5 : 3, drawing.Entities.Count);
        var result = drawing.Entities[copy ? 3 : 0];
        Assert.Equal(preview[0].Points, result.Points);
        Assert.Equal(preview[1].Points, drawing.Entities[copy ? 4 : 1].Points);
        Assert.Equal(layer.Id, result.LayerId);
        Assert.Equal(copy, result.Id != rectangle.Id);
        if (copy) Assert.Equal(new CadPoint(10, 0), rectangle.Points[0]);
        Assert.Equal(new CadPoint(300, 0), edge.Points[0]);
        Assert.True(engine.Execute(DrawingCommand.Undo).Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(3, drawing.Entities.Count);
        Assert.Equal(new CadPoint(10, 0), rectangle.Points[0]);
        Assert.True(engine.Execute(DrawingCommand.Redo).Success);
        Assert.Equal(preview[0].Points, drawing.Entities.Single(entity => entity.Id == result.Id).Points);
    }
}
