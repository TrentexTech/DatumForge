using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class DrawingSpatialIndexTests
{
    private readonly DrawingLayer _layer = new();
    private readonly DrawingDocument _drawing;
    private readonly DrawingSpatialIndex _index = new();

    public DrawingSpatialIndexTests() => _drawing = new DrawingDocument { Layers = [_layer] };

    private DrawingEntity Add(EntityKind kind, params CadPoint[] points)
    {
        var entity = new DrawingEntity { Kind = kind, LayerId = _layer.Id, Points = [.. points] };
        _drawing.Entities.Add(entity);
        return entity;
    }

    [Fact]
    public void LargeGridQueryReturnsOnlyLocalEntitiesInDrawingOrderAndReusesTree()
    {
        var builds = 0;
        var index = new DrawingSpatialIndex(_ =>
        {
            builds++;
            return default;
        });
        var random = new Random(24);
        for (var i = 0; i < 10_000; i++)
        {
            var x = random.Next(-5000, 5000);
            var y = random.Next(-5000, 5000);
            Add(EntityKind.Line, new(x, y), new(x + 40, y + 20));
        }

        for (var x = -4500; x < 4500; x += 150)
        {
            var area = new CadSelectionBounds(x, -200, x + 250, 200);
            var expected = _drawing.Entities.Where(e =>
                CadSelectionBounds.FromPoints(e.Points[0], e.Points[1]).Intersects(area)).ToArray();
            Assert.Equal(expected, index.Query(_drawing, area));
        }
        Assert.Equal(_drawing.Entities.Count, builds);
    }

    [Fact]
    public void ArcSweepAndRemoteCenterAreIndependentlySearchable()
    {
        var arc = Add(EntityKind.Arc, new(-100, 0), new(0, 1), new(100, 0));
        Add(EntityKind.Line, new(20000, 0), new(20010, 0));
        Assert.True(ArcGeometry.TryCreate(arc.Points[0], arc.Points[1], arc.Points[2], out var geometry));
        var center = geometry.Center;
        Assert.Empty(_index.Query(_drawing, CadSelectionBounds.Around(center, 5)));
        Assert.Empty(_index.Query(_drawing, CadSelectionBounds.Around(new(0, -1000), 5), includeArcCenters: true));
        Assert.Equal(arc.Id, ObjectSnapper.FindNearest(_drawing, center, 1, ObjectSnapMode.Center, _index)?.EntityId);
        Assert.Same(arc, Assert.Single(_index.Query(_drawing, CadSelectionBounds.Around(center, 6000), includeArcCenters: true)));

        // A major arc extends well outside the box around its three picks.
        var major = Add(EntityKind.Arc, new(5, 0), new(0, -5), new(0, 5));
        Assert.Contains(major, _index.Query(_drawing, CadSelectionBounds.Around(new(-5, 0), 0.1)));
        Assert.Equal(major.Id, ObjectSnapper.FindNearest(_drawing, new(-5, 0), 0.01, ObjectSnapMode.Quadrant, _index)?.EntityId);
    }

    [Fact]
    public void CrossingRetainsTheEndpointToleranceOfVeryLongSegments()
    {
        var line = Add(EntityKind.Line, new(-1e10, 0), new(-1, 0));
        var first = new CadPoint(0, -2);
        var last = new CadPoint(5, 2);
        var expected = EntityRectangleSelector.Select(_drawing, first, last, true);
        Assert.Equal(line.Id, Assert.Single(expected));
        Assert.Equal(expected, EntityRectangleSelector.Select(_drawing, first, last, true, _index));
    }

    [Fact]
    public void VisibilityAndEqualDistanceTiesUseCurrentLayerStateAndDrawingOrder()
    {
        var top = new DrawingLayer();
        _drawing.Layers.Add(top);
        var first = Add(EntityKind.Line, new(0, 0), new(90, 0));
        for (var i = 0; i < 200; i++) Add(EntityKind.Line, new(i + 100, i), new(i + 200, i));
        var last = Add(EntityKind.Line, new(0, 0), new(-90, 0));
        last.LayerId = top.Id;
        Assert.Equal(first.Id, ObjectSnapper.FindNearest(_drawing, default, 0, ObjectSnapMode.Endpoint, _index)?.EntityId);
        Assert.Same(last, EntityHitTester.HitTest(_drawing, default, 0, _index));
        top.IsVisible = false;
        Assert.Same(first, EntityHitTester.HitTest(_drawing, default, 0, _index));
        _layer.IsVisible = false;
        Assert.Null(ObjectSnapper.FindNearest(_drawing, default, 1, ObjectSnapMode.Endpoint, _index));
    }

    [Fact]
    public void IndexedSnapsHitsAndWindowSelectionsMatchDirectSearch()
    {
        for (var i = -10; i <= 10; i++)
        {
            var x = i * 30;
            Add(EntityKind.Line, new(x - 10, -20), new(x + 10, 20));
            Add(EntityKind.Polyline, new(x, 8), new(x + 8, 0), new(x, 0), new(x + 8, 8));
            Add(EntityKind.Arc, new(x - 10, 0), new(x, 10), new(x + 10, 0));
            Add(EntityKind.Circle, new CadPoint(x, 0)).Radius = 7;
            Add(EntityKind.Rectangle, new(x - 5, -12), new(x + 5, -2));
            Add(EntityKind.Dimension, new(x - 8, 12), new(x + 9, 12));
            var text = Add(EntityKind.Text, new CadPoint(x, 25));
            text.Text = "Test";
            text.TextHeight = 4;
            text.TextRotationDegrees = 45;
        }
        var random = new Random(47);
        var modes = new[]
        {
            ObjectSnapMode.Endpoint, ObjectSnapMode.Midpoint, ObjectSnapMode.Center, ObjectSnapMode.Quadrant,
            ObjectSnapMode.Nearest, ObjectSnapMode.Intersection, ObjectSnapMode.Perpendicular, ObjectSnapMode.Tangent,
            new LayoutDefinition().ObjectSnaps
        };
        for (var i = 0; i < 140; i++)
        {
            var point = new CadPoint(random.Next(-290, 290), random.Next(-16, 36));
            var mode = modes[i % modes.Length];
            var reference = new CadPoint(37, 45);
            Assert.Equal(ObjectSnapper.FindNearest(_drawing, point, 6, mode, reference: reference),
                ObjectSnapper.FindNearest(_drawing, point, 6, mode, _index, reference));
            Assert.Same(EntityHitTester.HitTest(_drawing, point, 4), EntityHitTester.HitTest(_drawing, point, 4, _index));
            var other = new CadPoint(point.X + 32, point.Y + 24);
            Assert.Equal(EntityRectangleSelector.Select(_drawing, point, other, i % 2 == 0),
                EntityRectangleSelector.Select(_drawing, point, other, i % 2 == 0, _index));
        }
    }

    [Fact]
    public void AppendsAndCopiesAreSearchableWithoutRebuildingForEveryEntry()
    {
        var journal = new DrawingEditJournal();
        var visited = 0;
        var index = new DrawingSpatialIndex(_ =>
        {
            visited++;
            return default;
        });
        var area = CadSelectionBounds.Around(default, 1);
        for (var i = 0; i < 1000; i++) Add(EntityKind.Line, new(100, i), new(200, i));
        Assert.Empty(index.Query(_drawing, area));
        var local = Add(EntityKind.Line, new(0, 0), new(10, 0));
        journal.RecordEntityAdded(_drawing, local);
        index.OnDrawingChanged(_drawing);
        Assert.Same(local, Assert.Single(index.Query(_drawing, area)));
        journal.Copy(_drawing, [local.Id], default, new(0, 5));
        Assert.Single(index.Query(_drawing, CadSelectionBounds.Around(new(0, 5), 1)));
        Assert.Equal(1002, visited);

        for (var i = 0; i < 150; i++)
        {
            var entity = Add(EntityKind.Line, new(0, -i - 10), new(10, -i - 10));
            journal.RecordEntityAdded(_drawing, entity);
            Assert.Same(entity, Assert.Single(index.Query(_drawing, CadSelectionBounds.Around(entity.Points[0], 0))));
        }
        Assert.InRange(visited, 2000, 3000);
        journal.Move(_drawing, [local.Id], default, new(500, 0));
        Assert.Empty(index.Query(_drawing, area));
    }

    [Fact]
    public void EditsUndoRedoAndReplacementRefreshBoundsWithoutSaving()
    {
        var journal = new DrawingEditJournal();
        var line = Add(EntityKind.Line, new(0, 0), new(10, 0));
        bool Near(double x) => _index.Query(_drawing, CadSelectionBounds.Around(new(x, 0), 1)).Count > 0;
        Assert.True(Near(0));
        journal.Move(_drawing, [line.Id], default, new(100, 0));
        Assert.False(Near(0));
        Assert.True(Near(100));
        journal.Undo(_drawing);
        Assert.True(Near(0));
        journal.Redo(_drawing);
        Assert.False(Near(0));
        journal.Erase(_drawing, [line.Id]);
        Assert.False(Near(100));
        journal.Undo(_drawing);
        Assert.True(Near(100));
        _drawing.Entities = [new DrawingEntity { Points = [new(50, 0), new(60, 0)] }];
        Assert.True(Near(50));
        Assert.False(Near(100));
        Assert.Equal(0, _drawing.Revision);
    }
}
