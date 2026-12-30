using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using DatumForge.App.Controls;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
using DatumForge.Infrastructure.Persistence;
using CursorKind = DatumForge.App.Controls.DrawingViewport.SelectionCursorKind;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    // CI uses small synthetic scenes. The same assertions can be replayed against
    // the numbered drawings in a local QA project without modifying its files.
    private static Task InQaDrawing(int number, double zoom, Func<DrawingDocument> create, Action<QaView> check)
    {
        Task Run(DrawingDocument drawing) => InViewport((window, viewport) =>
        {
            viewport.ActiveTool = "Select";
            viewport.Drawing = drawing;
            viewport.Layout = new LayoutDefinition { Zoom = zoom, ShowGrid = false, SnapToGrid = false };
            check(new QaView(window, viewport));
        });

        if (Environment.GetEnvironmentVariable("DATUMFORGE_QA_PROJECT") is not { Length: > 0 } path)
            return Run(create());

        // Start each headless session on the test thread, never on a file I/O continuation.
        var project = Task.Run(() => new ProjectStore().LoadProjectAsync(path)).GetAwaiter().GetResult();
        var prefix = $"{number:00} ";
        return Run(Assert.Single(project.Drawings.Values, d => d.Name.StartsWith(prefix, StringComparison.Ordinal)));
    }

    private sealed class QaView
    {
        public Window Window { get; }
        public DrawingViewport Viewport { get; }
        public DrawingDocument Drawing => Viewport.Drawing!;
        public LayoutDefinition Layout => Viewport.Layout!;
        private IReadOnlyCollection<Guid> _selection = [];

        public QaView(Window window, DrawingViewport viewport)
        {
            Window = window;
            Viewport = viewport;
            viewport.SelectionChanged += (_, args) => _selection = args.EntityIds;
        }

        public Point Screen(double x, double y) => new(Window.Width / 2 + (x + Layout.Pan.X) * Layout.Zoom,
            Window.Height / 2 - (y + Layout.Pan.Y) * Layout.Zoom);

        public void Pick(double x, double y, DrawingEntity? expected, CursorKind cursor = CursorKind.Hover)
        {
            var point = Screen(x, y);
            Assert.True(new Rect(Viewport.Bounds.Size).Contains(point), $"Offscreen pick at {point}");
            Viewport.ClearSelection();
            Window.MouseMove(point);
            Assert.Equal(expected is null ? CursorKind.Idle : cursor, Viewport.ResolveSelectionCursor());
            Click(Window, point);
            if (expected is null) Assert.Empty(_selection);
            else Assert.Equal(expected.Id, Assert.Single(_selection));
            Viewport.ClearSelection();
        }
    }

    private static DrawingDocument QaScene(params DrawingEntity[] entities)
    {
        var layer = new DrawingLayer();
        foreach (var e in entities) e.LayerId = layer.Id;
        return new DrawingDocument { Layers = [layer], Entities = [.. entities] };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task DrawingQaArrowWingsShortSpansAndReflexArcs(bool filled) =>
        InQaDrawing(filled ? 17 : 16, 6, () =>
        {
            var scene = QaScene(
                new() { Kind = EntityKind.Dimension, Points = [new(-41, 12), new(-7, 12)], DimensionOffset = 9 },
                new() { Kind = EntityKind.Dimension, Points = [new(-18, -16), new(-15, -16)] },
                new() { Kind = EntityKind.Dimension, DimensionKind = DimensionKind.Angular, Points = [new(22, 9), new(5, 9), new(5, 16)], Radius = 11 },
                new() { Kind = EntityKind.Dimension, DimensionKind = DimensionKind.Angular, Points = [new(33, 16), new(33, 9), new(41, 9)], Radius = 6 },
                new() { Kind = EntityKind.Dimension, DimensionKind = DimensionKind.Radius, Points = [new(5, -9), new(14, -6)], Radius = 5 },
                new() { Kind = EntityKind.Dimension, DimensionKind = DimensionKind.Diameter, Points = [new(26, -21), new(17, -19)], Radius = 6 });
            scene.DimensionStyle = new(FilledArrows: filled, InlineText: filled);
            return scene;
        }, view =>
        {
            var entities = view.Drawing.Entities;
            var span = entities[0];
            var shortSpan = entities.Single(e => e.Points[0].X == -18);
            var angular = entities.Where(e => e.DimensionKind == DimensionKind.Angular).ToArray();
            Assert.Equal(filled, view.Drawing.DimensionStyle.FilledArrows);
            using var frame = CapturePixels(view.Window);
            var label = view.Viewport.PaintedLabels.Single(l => l.Entity == span).Bounds;
            Assert.Equal(filled, label.Contains(view.Screen(-24, 21)));
            view.Pick(-41, 17, span);
            view.Pick(-39, filled ? 20.6 : 20.2, span);
            view.Pick(-9, filled ? 20.6 : 20.2, span);
            view.Pick(-17.2, -16.32, shortSpan);
            view.Pick(-15.8, -16.32, shortSpan);
            view.Pick(23, 9, angular[0]);
            view.Pick(5, 21, angular[0]);
            view.Pick(27, 9, angular[1]);
            view.Pick(33, 3, angular[1]);
            view.Pick(15.5, -6, entities.Single(e => e.DimensionKind == DimensionKind.Radius));
            view.Pick(15.5, -19, entities.Single(e => e.DimensionKind == DimensionKind.Diameter));
        });

    [Fact]
    public Task DrawingQaArrayCornersSurviveZoomPanAndReturn() => InQaDrawing(19, 4, () =>
    {
        var holes = from col in Enumerable.Range(0, 16)
                    from row in Enumerable.Range(0, 9)
                    select new DrawingEntity { Kind = EntityKind.Circle, Points = [new(7 * col - 52.5, 7 * row - 28)], Radius = 1.8 };
        return QaScene([.. holes,
            new() { Kind = EntityKind.Dimension, Points = [new(-52.5, 28), new(52.5, 28)], DimensionOffset = 8 },
            new() { Kind = EntityKind.Leader, Points = [new(-52.5, -29.8), new(-46, -37)], HoleCount = 144, Radius = 1.8 },
            new() { Kind = EntityKind.Leader, Points = [new(52.5, -29.8), new(43, -37)], Text = "Last row" }]);
    }, view =>
    {
        var holes = view.Drawing.Entities.Where(e => e.Kind == EntityKind.Circle).ToArray();
        Assert.Equal(144, holes.Length);
        Assert.Equal(144, holes.Select(h => h.Points[0]).Distinct().Count());
        foreach (var hole in new[] { holes[0], holes[^1], holes[0] })
        {
            var center = hole.Points[0];
            view.Layout.Pan = new(-center.X, -center.Y);
            view.Layout.Zoom = 30;
            view.Viewport.LayoutRevision++;
            using var frame = CapturePixels(view.Window);
            Assert.Contains(Enumerable.Range(352, 5), x => frame.GetPixel(x, 200).Green > 80);
            view.Pick(center.X + 1.8, center.Y, hole);
            view.Pick(center.X, center.Y, null);
        }
        view.Layout.Pan = default;
        view.Layout.Zoom = 4;
        view.Viewport.LayoutRevision++;
        var leaders = view.Drawing.Entities.Where(e => e.Kind == EntityKind.Leader).ToArray();
        view.Pick(-44.5, -37, leaders[0]);
        view.Pick(41.5, -37, leaders[1]);
        view.Pick(0, 36, view.Drawing.Entities.Single(e => e.Kind == EntityKind.Dimension));
    });

    private static DrawingDocument QaCurves() => QaScene(
        new() { Kind = EntityKind.Circle, Points = [new(-38, 20)], Radius = 5 },
        new() { Kind = EntityKind.Arc, Points = [new(-19, 20), new(-11, 14), new(-7, 25)] },
        new() { Kind = EntityKind.Ellipse, Points = [new(12, 20), new(18, 22)], Radius = 5 },
        new() { Kind = EntityKind.EllipticalArc, Points = [new(39, 20), new(50, 22)], Radius = 6, EllipseStart = .4, EllipseSweep = 4.8 },
        new() { Kind = EntityKind.Bezier, Points = [new(5, -6), new(19, 4), new(13, -8), new(21, 4)] },
        new() { Kind = EntityKind.Spline, Points = [new(31, -6), new(45, 4), new(39, -8), new(47, 4)] },
        new() { Kind = EntityKind.Line, Points = [new(3, -27), new(21, -14)] },
        new() { Kind = EntityKind.Line, Points = [new(3, -14), new(21, -27)] });

    [Fact]
    public Task DrawingQaConicsRejectTheirEmptyInteriorsAndArcChord() => InQaDrawing(20, 5, QaCurves, view =>
    {
        view.Pick(-43, 20, view.Drawing.Entities[0]);
        view.Pick(-38, 20, null);
        view.Pick(-11, 14, view.Drawing.Entities[1]);
        view.Pick(-13, 22.5, null);
        view.Pick(18, 22, view.Drawing.Entities[2]);
        view.Pick(12, 20, null);
        view.Pick(28, 18, view.Drawing.Entities[3]);
        view.Pick(50, 22, null);
        // Evaluate the cubic independently at t = 1/2.
        view.Pick(15.25, -1.75, view.Drawing.Entities.Single(e => e.Kind == EntityKind.Bezier));
        view.Pick(45, 4, view.Drawing.Entities.Single(e => e.Kind == EntityKind.Spline));
    });

    [Theory]
    [InlineData(ObjectSnapMode.Center, -38, 20)]
    [InlineData(ObjectSnapMode.Quadrant, -38, 25)]
    [InlineData(ObjectSnapMode.Endpoint, -19, 20)]
    [InlineData(ObjectSnapMode.Intersection, 12, -20.5)]
    public Task DrawingQaSnapPreviewCommitsTheExactFeature(ObjectSnapMode mode, double x, double y) =>
        InQaDrawing(20, 5, QaCurves, view =>
        {
            view.Layout.ObjectSnaps = mode;
            view.Viewport.ActiveTool = "Circle";
            var mouse = view.Screen(x, y) + new Point(3, -2);
            view.Window.MouseMove(mouse);
            Assert.Equal(mode.ToString(), view.Viewport.SnapModeText);
            Click(view.Window, mouse);
            Assert.True(view.Viewport.SubmitCoordinate("@2,0").Completed);
            Assert.Equal(new CadPoint(x, y), view.Drawing.Entities[^1].Points[0]);
        });

    private static DrawingDocument QaPlate()
    {
        var scene = QaScene(
            new()
            {
                Kind = EntityKind.Polyline,
                Points = [new(-60, -27), new(-52, -35), new(52, -35), new(60, -27),
                new(60, 27), new(52, 35), new(-52, 35), new(-60, 27), new(-60, -27)]
            },
            new() { Kind = EntityKind.Dimension, Points = [new(-60, 27), new(60, 27)], DimensionOffset = 16 },
            new() { Kind = EntityKind.Dimension, Points = [new(-52, -35), new(-52, 35)], DimensionOffset = 17 },
            new() { Kind = EntityKind.Leader, Points = [new(48.7, -24.6), new(60, -39.6666666667)], HoleCount = 4, Radius = 4.5 },
            new() { Kind = EntityKind.Leader, Points = [new(-36, 8), new(-41, 28)], Text = "2 SLOTS" });
        var layer = scene.Layers[0].Id;
        foreach (var side in new[] { -1, 1 })
        {
            var x = 33 * side;
            foreach (var sign in new[] { -1, 1 })
            {
                var edge = x + sign * 3;
                scene.Entities.AddRange([
                    new() { LayerId = layer, Kind = EntityKind.Circle, Points = [new(side * 46, sign * 21)], Radius = 4.5 },
                    new() { LayerId = layer, Kind = EntityKind.Line, Points = [new(edge, -8), new(edge, 8)] },
                    new() { LayerId = layer, Kind = EntityKind.Arc, Points = [new(x - sign * 3, sign * 8), new(x, sign * 11), new(edge, sign * 8)] }]);
            }
        }
        return scene;
    }

    [Fact]
    public Task DrawingQaMountingPlatePreservesSlotsHolesAndLabelsThroughSvg() => InQaDrawing(21, 3.35, QaPlate, view =>
    {
        var svg = SvgDrawingExporter.Create(view.Drawing);
        var labels = svg.Descendants(XName.Get("text", "http://www.w3.org/2000/svg")).Select(t => t.Value).ToArray();
        foreach (var text in new[] { "120 mm", "70 mm", "4 × Ø9 mm", "2 SLOTS" }) Assert.Contains(text, labels);
        var imported = SvgDrawingImporter.Parse(svg.ToString());
        Assert.Empty(imported.Warnings);
        var entities = imported.Drawing.Entities;
        Assert.Equal(view.Drawing.Entities.Count, entities.Count);
        var outline = entities.Single(e => e.Kind == EntityKind.Polyline).Points;
        Assert.Equal(outline[0], outline[^1]);
        Assert.Equal(120, outline.Max(p => p.X) - outline.Min(p => p.X), 7);
        Assert.Equal(70, outline.Max(p => p.Y) - outline.Min(p => p.Y), 7);
        Assert.Equal(4, entities.Count(e => e.Kind == EntityKind.Arc));
        foreach (var side in new[] { -1, 1 })
        {
            foreach (var sign in new[] { -1, 1 })
            {
                var center = new CadPoint(side * 46, sign * 21);
                Assert.Contains(entities, e => e.Kind == EntityKind.Circle && e.Points[0] == center && e.Radius == 4.5);
                var x = side * 33;
                var edge = x + sign * 3;
                Assert.Contains(entities, e => e.Kind == EntityKind.Line && e.Points[0] == new CadPoint(edge, -8)
                    && e.Points[1] == new CadPoint(edge, 8));
                Assert.Contains(entities, e => e.Kind == EntityKind.Arc &&
                    ArcGeometry.TryCreate(e.Points[0], e.Points[1], e.Points[2], out var arc) &&
                    EntityGeometry.Distance(arc.Center, new(x, sign * 8)) < 1e-7 &&
                    EntityGeometry.Distance(arc.PointAt(.5), new(x, sign * 11)) < 1e-7);
            }
        }
        view.Viewport.Drawing = imported.Drawing;
        Assert.Null(view.Viewport.Navigate("ZoomAll"));
        using var frame = CapturePixels(view.Window);
        Assert.Equal(labels.Length, view.Viewport.PaintedLabels.Count);
        foreach (var (box, _) in view.Viewport.PaintedLabels)
        {
            Assert.True(new Rect(view.Viewport.Bounds.Size).Contains(box));
            Assert.True(box.Height >= 10);
            Assert.Contains(Enumerable.Range((int)box.Top, (int)box.Height),
                y => Enumerable.Range((int)box.Left, (int)box.Width).Any(x => frame.GetPixel(x, y).Green > 110));
        }
    });

    [Fact]
    public Task DrawingQaLayerPoliciesApplyToPickEditAndExport() => InQaDrawing(22, 6, () =>
    {
        var scene = QaScene(new DrawingEntity { Kind = EntityKind.Circle, Points = [new(17, 0)], Radius = 7 });
        var locked = new DrawingLayer { IsLocked = true };
        var hidden = new DrawingLayer { IsVisible = false };
        var notes = new DrawingLayer { IsPrintable = false };
        scene.Layers.AddRange([locked, hidden, notes]);
        scene.Entities.AddRange([
            new() { LayerId = locked.Id, Kind = EntityKind.Centerline, Points = [new(-40, 0), new(40, 0)] },
            new() { LayerId = hidden.Id, Kind = EntityKind.Line, Points = [new(-33, -20), new(33, 20)] },
            new() { LayerId = notes.Id, Kind = EntityKind.Leader, Points = [new(17, 7), new(23, 14)], Text = "CHECK" }]);
        return scene;
    }, view =>
    {
        var drawing = view.Drawing;
        var axis = drawing.Entities.Single(e => e.Kind == EntityKind.Centerline && e.Points[0].Y == 0);
        var diagonal = drawing.Entities.First(e => e.Kind == EntityKind.Line);
        var layer = drawing.Layers.Single(l => l.Id == diagonal.LayerId);
        view.Pick(5, 0, axis, CursorKind.Locked);
        view.Pick(-16.5, -10, null);
        layer.IsVisible = true;
        view.Viewport.LayerStyleRevision++;
        view.Pick(-16.5, -10, diagonal);
        layer.IsVisible = false;
        view.Viewport.LayerStyleRevision++;
        view.Pick(-16.5, -10, null);
        var engine = new DrawingCommandEngine(drawing);
        engine.SetSelection([axis.Id]);
        var points = axis.Points.ToArray();
        Assert.False(engine.Execute("move @5,0").Success);
        Assert.Equal(points, axis.Points);
        var svg = SvgDrawingExporter.Create(drawing).ToString();
        Assert.DoesNotContain("CHECK", svg);
        var roundTrip = SvgDrawingImporter.Parse(svg).Drawing;
        Assert.Contains(roundTrip.Entities, e => e.Kind == EntityKind.Centerline);
        Assert.DoesNotContain(roundTrip.Entities, e => e.Kind is EntityKind.Line or EntityKind.Leader);
    });
}
