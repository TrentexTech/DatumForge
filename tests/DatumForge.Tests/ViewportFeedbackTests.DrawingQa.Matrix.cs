using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.App.Controls;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
using CursorKind = DatumForge.App.Controls.DrawingViewport.SelectionCursorKind;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    private static DrawingDocument UnitAnnotations(DrawingUnits units)
    {
        var mm = 1 / units.MillimetersPerUnit();
        CadPoint P(double x, double y) => new(x * mm, y * mm);
        var scene = QaScene(
            new() { Kind = EntityKind.Dimension, Points = [P(-20, 7), P(20, 7)], Text = "A" },
            new() { Kind = EntityKind.Leader, Points = [P(-20, -14), P(-10, -5)], Text = "Note" },
            new() { Kind = EntityKind.Dimension, DimensionKind = DimensionKind.Radius, Points = [P(4, -11), P(13, -11)], Radius = 5 * mm, Text = "R" },
            new() { Kind = EntityKind.Text, Points = [P(9, -3)], Text = "WW", TextHeight = 3.5 * mm });
        scene.Units = units;
        return scene;
    }

    [Theory]
    [InlineData(23, DrawingUnits.Millimeters, 1)]
    [InlineData(24, DrawingUnits.Centimeters, 10)]
    [InlineData(25, DrawingUnits.Meters, 1000)]
    [InlineData(26, DrawingUnits.Inches, 25.4)]
    [InlineData(27, DrawingUnits.Feet, 304.8)]
    public Task DrawingQaPhysicalAnnotationsKeepSizeAndPicksAcrossZoom(int number, DrawingUnits units, double scale) =>
        InQaDrawing(number, 10 * scale, () => UnitAnnotations(units), view =>
        {
            Assert.Equal(units, view.Drawing.Units);
            var objects = view.Drawing.Entities;
            double? widthMm = null;
            foreach (var pixelsPerMm in new[] { 10, 2, 6, 10 })
            {
                view.Layout.Zoom = pixelsPerMm * scale;
                view.Viewport.LayoutRevision++;
                using var frame = CapturePixels(view.Window);
                var labels = view.Viewport.PaintedLabels;
                Assert.Equal(3, labels.Count);
                foreach (var (box, _) in labels)
                {
                    Assert.Equal(5.5 * pixelsPerMm, box.Height, 6);
                    Assert.True(new Rect(view.Viewport.Bounds.Size).Contains(box));
                }
                var above = labels.Single(l => l.Entity == objects[0]).Bounds;
                Assert.Equal(200 - 7.5 * pixelsPerMm, above.Bottom, 6);
                var note = labels.Single(l => l.Entity == objects[1]).Bounds;
                Assert.Equal(300 - 7 * pixelsPerMm, note.Left, 6);
                widthMm ??= note.Width / pixelsPerMm;
                Assert.Equal(widthMm.Value * pixelsPerMm, note.Width, 6);
                var target = view.Viewport.ToWorld(note.Center);
                view.Pick(target.X, target.Y, objects[1]);
                view.Pick(-8.5 / scale, -5 / scale, objects[1]);
                view.Pick(4 / scale, -10.1 / scale, objects[2]);
                view.Pick(14.5 / scale, -1 / scale, objects[3]);
                view.Pick(-18 / scale, 6.2 / scale, objects[0]);
                view.Pick(-20 / scale, 8.3 / scale, objects[0]);
            }
        });

    private static DrawingDocument ObliqueText() => QaScene(
        new() { Kind = EntityKind.Text, Points = [new(-18, -6)], Text = "WWWW", TextHeight = 3.5, TextRotationDegrees = 37 },
        new() { Kind = EntityKind.Text, Points = [new(4, 8)], Text = "iiiiiiii", TextHeight = 3.5, TextRotationDegrees = 323 });

    [Theory]
    [InlineData(0, 37)]
    [InlineData(1, -37)]
    public Task DrawingQaObliqueTextUsesLocalAxesForClicksAndWindows(int index, int degrees) =>
        InQaDrawing(28, 10, ObliqueText, view =>
        {
            var entity = view.Drawing.Entities[index];
            var start = entity.Points[0];
            var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
            CadPoint Local(double x, double y) => new(start.X + x * cos - y * sin, start.Y + x * sin + y * cos);
            Assert.NotNull(entity.Text);
            var width = DrawingViewport.MeasureLetteringInEms(entity.Text) * entity.TextHeight;
            var hit = Local(width - 1, 2);
            var miss = Local(width + 1, 2);
            var below = Local(width / 2, -1);
            view.Pick(hit.X, hit.Y, entity);
            view.Pick(miss.X, miss.Y, null);
            view.Pick(below.X, below.Y, null);
            var center = view.Screen(hit.X, hit.Y);
            var end = center - new Point(4, 4);
            view.Window.MouseDown(center + new Point(4, 4), MouseButton.Left);
            view.Window.MouseMove(end);
            view.Window.MouseUp(end, MouseButton.Left);
            Assert.Null(view.Viewport.Navigate("ZoomSelection"));
            Assert.True(view.Layout.Zoom > 20);
        });

    private static DrawingDocument OpposedLabels() => QaScene(
        new() { Kind = EntityKind.Leader, Text = "LEFT", Points = [new(0, -3), new(-9, 6)] },
        new() { Kind = EntityKind.Leader, Text = "RIGHT", Points = [new(0, -3), new(9, 6)] },
        new() { Kind = EntityKind.Dimension, Text = "LIMIT\n±0.05", Points = [new(14, -10), new(-14, -10)], DimensionOffset = 4 });

    [Fact]
    public Task DrawingQaOppositeElbowsAndMultilineDimensionKeepAnchorsThroughSvg() =>
        InQaDrawing(29, 7, OpposedLabels, view =>
        {
            var svg = SvgDrawingExporter.Create(view.Drawing);
            var copy = SvgDrawingImporter.Parse(svg.ToString());
            Assert.Empty(copy.Warnings);
            foreach (var drawing in new[] { view.Drawing, copy.Drawing })
            {
                view.Viewport.Drawing = drawing;
                Assert.Null(view.Viewport.Navigate("ZoomAll"));
                using var frame = CapturePixels(view.Window);
                var boxes = view.Viewport.PaintedLabels;
                Assert.Equal(3, boxes.Count);
                Assert.All(boxes, l => Assert.True(new Rect(view.Viewport.Bounds.Size).Contains(l.Bounds)));
                var left = boxes.Single(l => l.Entity.Text == "LEFT");
                var right = boxes.Single(l => l.Entity.Text == "RIGHT");
                var lower = boxes.Single(l => l.Entity.Kind == EntityKind.Dimension);
                Assert.Equal(view.Screen(-12, 6).X, left.Bounds.Right, 6);
                Assert.Equal(view.Screen(12, 6).X, right.Bounds.Left, 6);
                Assert.Equal(view.Screen(0, -14.5).Y, lower.Bounds.Top, 6);
                Assert.Equal(9.7 * view.Layout.Zoom, lower.Bounds.Height, 6);
                view.Pick(-10.5, 6, left.Entity);
                view.Pick(10.5, 6, right.Entity);
                view.Pick(0, -21, lower.Entity);
            }
        });

    private static DrawingDocument StackedTargets()
    {
        var scene = QaScene(new DrawingEntity { Kind = EntityKind.Line, Points = [new(-24, 6), new(24, 6)] });
        var middle = new DrawingLayer { Name = "Leader", Color = "#68D9B4" };
        var top = new DrawingLayer { Name = "Front line", Color = "#FF9466" };
        scene.Layers.AddRange([middle, top]);
        scene.Entities.AddRange([
            new() { LayerId = middle.Id, Kind = EntityKind.Leader, Text = "NOTE", Points = [new(-14, -8), new(-6, 6)] },
            new() { LayerId = top.Id, Kind = EntityKind.Line, Points = [new(1, -8), new(1, 15)] }]);
        return scene;
    }

    [Fact]
    public Task DrawingQaStationaryPointerTracksStackedLayerChanges() => InQaDrawing(30, 10, StackedTargets, view =>
    {
        var drawing = view.Drawing;
        var back = drawing.Entities[0];
        var label = drawing.Entities[1];
        var front = drawing.Entities[2];
        var point = view.Screen(1, 6);
        view.Window.MouseMove(point);
        using var frame = CapturePixels(view.Window);
        Assert.True(Assert.Single(view.Viewport.PaintedLabels).Bounds.Contains(point));
        view.Pick(1, 6, front);
        drawing.Layers[2].Opacity = 0;
        view.Viewport.LayerStyleRevision++;
        view.Pick(1, 6, label);
        drawing.Layers[1].IsVisible = false;
        view.Viewport.LayerStyleRevision++;
        view.Pick(1, 6, back);
        drawing.Layers[0].IsLocked = true;
        view.Viewport.LayerStyleRevision++;
        Assert.Equal(CursorKind.Locked, view.Viewport.ResolveSelectionCursor());
        drawing.Layers[2].Opacity = 1;
        view.Viewport.LayerStyleRevision++;
        Assert.Equal(CursorKind.Hover, view.Viewport.ResolveSelectionCursor());
        view.Pick(1, 6, front);
    });

    private static DrawingDocument IndexThreshold()
    {
        var dots = from col in Enumerable.Range(0, 14)
                   from row in Enumerable.Range(0, 9)
                   select new DrawingEntity { Kind = EntityKind.Circle, Points = [new(4 * col - 26, 4 * row - 12)], Radius = 1 };
        return QaScene([.. dots, new() { Kind = EntityKind.Leader, Points = [new(-26, -13), new(-20, -20)], Text = "126 HOLES" }]);
    }

    [Fact]
    public Task DrawingQaIndexThresholdSurvivesAppendUndoAndRedo() => InQaDrawing(31, 7, IndexThreshold, view =>
    {
        var drawing = view.Drawing;
        Assert.Equal(127, drawing.Entities.Count);
        var engine = new DrawingCommandEngine(drawing);
        var note = drawing.Entities[^1];
        view.Pick(-18.5, -20, note);
        foreach (var (command, count) in new[] { ("line 10,-20 20,-20", 128), ("line 10,-24 20,-24", 129),
                     ("undo", 128), ("undo", 127), ("redo", 128), ("redo", 129) })
        {
            var result = engine.Execute(command);
            Assert.True(result.Success, result.Message);
            view.Viewport.RevisionToken++;
            Assert.Equal(count, drawing.Entities.Count);
            view.Pick(15, -20, count >= 128 ? drawing.Entities[127] : null);
            view.Pick(15, -24, count >= 129 ? drawing.Entities[128] : null);
            view.Pick(-18.5, -20, note);
        }
    });

    private static DrawingDocument DiagonalCaps()
    {
        var scene = QaScene(new DrawingEntity { Kind = EntityKind.Line, Points = [new(-12, -12), new(12, 12)] });
        var thick = new DrawingLayer { Name = "Flat caps", LineWeightMm = 1.5, Color = "#EC7668" };
        scene.Layers.Add(thick);
        scene.Entities.Add(new DrawingEntity { LayerId = thick.Id, Kind = EntityKind.Line, Points = [new(-6, -6), new(6, 6)] });
        return scene;
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public Task DrawingQaDiagonalFlatCapsYieldToTheVisibleLine(int sign) => InQaDrawing(32, 15, DiagonalCaps, view =>
    {
        view.Layout.ScaleLineWeights = true;
        view.Viewport.LayoutRevision++;
        var top = view.Drawing.Entities[1];
        var bottom = view.Drawing.Entities[0];
        view.Pick(sign * 5.9, sign * 5.9, top);
        view.Pick(sign * 6.3, sign * 6.3, bottom);
        view.Pick(sign * 6.6, sign * 6, null);
        view.Pick(sign * 6, sign * 5.2, top);
    });
}
