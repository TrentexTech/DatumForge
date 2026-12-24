using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Fact]
    public Task ClickAndWindowSelectionShareToggleAndCancellationBehavior() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        var drawing = viewport.Drawing!;
        DrawingEntity Line(double y) => new()
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(-200, y), new(-100, y)]
        };
        var first = Line(100);
        var second = Line(-40);
        drawing.Entities.AddRange([first, second]);

        var changes = new List<IReadOnlyCollection<Guid>>();
        viewport.SelectionChanged += (_, args) => changes.Add(args.EntityIds);
        var top = new Point(150, 100);
        var bottom = new Point(150, 240);
        Click(window, top);
        Assert.Equal(first.Id, Assert.Single(changes[0]));

        window.MouseDown(bottom, MouseButton.Left, RawInputModifiers.Control);
        window.MouseUp(bottom, MouseButton.Left);
        Assert.Equal(2, changes[1].Count);
        Assert.Contains(first.Id, changes[1]);
        Assert.Contains(second.Id, changes[1]);

        // A left-to-right window encloses the first line. Shift toggles it out.
        window.MouseDown(new Point(80, 80), MouseButton.Left, RawInputModifiers.Shift);
        window.MouseMove(new Point(220, 120));
        window.MouseUp(new Point(220, 120), MouseButton.Left);
        Assert.Equal(second.Id, Assert.Single(changes[2]));

        // Cancel a crossing selection without changing the existing selection.
        var start = new Point(160, 70);
        var end = new Point(140, 260);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end);
        Press(window, PhysicalKey.Escape);
        window.MouseUp(end, MouseButton.Left);
        Assert.Equal(3, changes.Count);

        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end);
        window.MouseUp(end, MouseButton.Left);
        Assert.Equal(2, changes[3].Count);
        Click(window, new Point(40, 40));
        Assert.Empty(changes[4]);
    });

    [Fact]
    public Task LayerChangesReachAllEntitiesOnTheNextFrame() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false };
        var drawing = viewport.Drawing!;
        var layer = drawing.Layers[0];
        layer.Color = "#FF0000";
        layer.LineWeightMm = 1;
        foreach (var y in new[] { 100, -100 })
            drawing.Entities.Add(new DrawingEntity
            {
                LayerId = layer.Id,
                Kind = EntityKind.Line,
                Points = [new(-200, y), new(-100, y)]
            });

        using var before = CapturePixels(window);
        layer.Color = "#00FF00";
        layer.LineType = CadLineType.Dashed;
        layer.LineWeightMm = 2;
        viewport.LayerStyleRevision++;
        using var after = CapturePixels(window);
        layer.IsVisible = false;
        viewport.RevisionToken++;
        using var hidden = CapturePixels(window);
        foreach (var y in new[] { 100, 300 })
        {
            Assert.Equal(SkiaSharp.SKColors.Red, before.GetPixel(150, y));
            Assert.Equal(SkiaSharp.SKColors.Lime, after.GetPixel(110, y + 2));
            Assert.Equal(hidden.GetPixel(60, y), after.GetPixel(160, y));
            Assert.Equal(hidden.GetPixel(60, y), hidden.GetPixel(150, y));
        }
    });
}
