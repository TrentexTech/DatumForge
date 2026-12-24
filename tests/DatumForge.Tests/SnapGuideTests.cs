using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class SnapGuideTests
{
    private readonly DrawingLayer _layer = new();
    private readonly DrawingDocument _drawing;
    private readonly DrawingSpatialIndex _index = new();

    public SnapGuideTests() => _drawing = new DrawingDocument { Layers = [_layer] };

    private DrawingEntity Add(EntityKind kind, params CadPoint[] points)
    {
        var entity = new DrawingEntity { Kind = kind, LayerId = _layer.Id, Points = [.. points] };
        _drawing.Entities.Add(entity);
        return entity;
    }

    private SnapGuide Acquire(CadPoint pointer, ObjectSnapMode modes = ObjectSnapper.GuideModes)
    {
        var guide = ObjectSnapper.AcquireGuide(_drawing, pointer, 0.1, modes, _index);
        Assert.NotNull(guide);
        return guide;
    }

    [Fact]
    public void ExtensionReachesBeyondBothEndsButNeverInsideTheSegment()
    {
        var source = Add(EntityKind.Line, new(0, 0), new(3, 4));
        var guide = Acquire(new(1.5, 2));
        foreach (var sign in new[] { -1, 1 })
        {
            var pointer = new CadPoint(sign * 300 + 0.4, sign * 400 - 0.3);
            Assert.Empty(_index.Query(_drawing, CadSelectionBounds.Around(pointer, 1)));
            var snap = ObjectSnapper.FindNearest(_drawing, pointer, 1, ObjectSnapMode.Extension, _index, guide: guide);
            Assert.NotNull(snap);
            Assert.Equal(ObjectSnapKind.Extension, snap.Kind);
            Assert.Equal(source.Id, snap.EntityId);
            Assert.Equal(sign * 300, snap.Point.X, 9);
            Assert.Equal(sign * 400, snap.Point.Y, 9);
            Assert.Equal(0.5, snap.Distance, 9);
            Assert.Null(guide.Project(pointer, 0.4, ObjectSnapMode.Extension, null));
        }
        Assert.Null(guide.Project(new(1.5, 2), 1, ObjectSnapMode.Extension, null));
        Assert.Null(guide.Project(new(3, 4), 1, ObjectSnapMode.Extension, null));
    }

    [Fact]
    public void ParallelUsesBothDirectionsThroughTheCurrentReference()
    {
        Add(EntityKind.Polyline, new(-10, 0), new(0, 0), new(3, 4));
        var guide = Acquire(new(1.5, 2));
        var origin = new CadPoint(100, 50);
        Assert.Null(guide.Project(new(130, 90), 1, ObjectSnapMode.Parallel, null));
        Assert.Null(guide.Project(origin, 1, ObjectSnapMode.Parallel, origin));
        Assert.Null(guide.Project(new(130, 95), 1, ObjectSnapMode.Parallel, origin));
        foreach (var sign in new[] { -1, 1 })
        {
            var pointer = new CadPoint(100 + sign * 30 + 0.4, 50 + sign * 40 - 0.3);
            var snap = guide.Project(pointer, 1, ObjectSnapper.GuideModes, origin);
            Assert.NotNull(snap);
            Assert.Equal(ObjectSnapKind.Parallel, snap.Kind);
            Assert.Equal(100 + sign * 30, snap.Point.X, 9);
            Assert.Equal(50 + sign * 40, snap.Point.Y, 9);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void ArcExtendsOnlyOnTheMissingSweepAndCannotSupplyAParallel(int side)
    {
        Add(EntityKind.Arc, new(-5, 0), new(0, side * 5), new(5, 0));
        var guide = Acquire(new(0, side * 5));
        Assert.Null(guide.Project(new(0, side * 5), 1, ObjectSnapMode.Extension, null));
        Assert.Null(guide.Project(new(0, 0), 10, ObjectSnapMode.Extension, null));
        var snap = guide.Project(new(0, -side * 5.2), 1, ObjectSnapMode.Extension, null);
        Assert.Equal(new CadPoint(0, -side * 5), snap?.Point);
        Assert.Null(ObjectSnapper.AcquireGuide(_drawing, new(0, side * 5), 1, ObjectSnapMode.Parallel));
        Assert.Null(guide.Project(new(0, -side * 5), 1, ObjectSnapMode.Parallel, new(10, 1)));
    }

    [Fact]
    public void CornerKeepsTheApproachedEdgeAndHiddenOrDegenerateSourcesAreIgnored()
    {
        Add(EntityKind.Rectangle, new(0, 0), new(20, 10));
        Add(EntityKind.Line, new(1, 1), new(1, 1));
        var edge = Acquire(new(0, 4));
        Assert.Equal(edge, ObjectSnapper.AcquireGuide(_drawing, new(0, 0), 0.1, ObjectSnapMode.Extension, _index, edge));
        Assert.Equal(new CadPoint(0, -6), edge.Project(new(0.1, -6), 1, ObjectSnapMode.Extension, null)?.Point);
        Assert.Null(ObjectSnapper.AcquireGuide(_drawing, new(1, 1), 0.1, ObjectSnapMode.Extension));
        _layer.IsVisible = false;
        Assert.Null(ObjectSnapper.AcquireGuide(_drawing, new(0, 4), 1, ObjectSnapMode.Extension));
        Assert.Null(ObjectSnapper.FindNearest(_drawing, new(0, -6), 1, ObjectSnapMode.Extension, _index, guide: edge));
    }

    [Fact]
    public void PointFeaturesBeatGuidesAndGuidesBeatNearest()
    {
        Add(EntityKind.Line, new(-10, 0), new(0, 0));
        Add(EntityKind.Line, new(20, 1), new(40, 1));
        var guide = Acquire(new(-5, 0));
        var modes = ObjectSnapMode.Extension | ObjectSnapMode.Endpoint | ObjectSnapMode.Nearest;
        Assert.Equal(ObjectSnapKind.Endpoint, ObjectSnapper.FindNearest(_drawing, new(20, 0), 2, modes, guide: guide)?.Kind);
        Assert.Equal(ObjectSnapKind.Extension, ObjectSnapper.FindNearest(_drawing, new(30, 1), 2, modes, guide: guide)?.Kind);
    }
}
