using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class DirectionalSnapTests
{
    private readonly DrawingLayer _layer = new();
    private readonly DrawingDocument _drawing;

    public DirectionalSnapTests() => _drawing = new DrawingDocument { Layers = [_layer] };

    private DrawingEntity Add(EntityKind kind, params CadPoint[] points)
    {
        var entity = new DrawingEntity { Kind = kind, Points = [.. points], LayerId = _layer.Id };
        _drawing.Entities.Add(entity);
        return entity;
    }

    private ObjectSnapResult? Snap(ObjectSnapMode mode, CadPoint origin, CadPoint pointer, double tolerance = 0.1) =>
        ObjectSnapper.FindNearest(_drawing, pointer, tolerance, mode, reference: origin);

    private static void AssertContact(ObjectSnapResult? snap, ObjectSnapKind kind, double x, double y)
    {
        Assert.NotNull(snap);
        Assert.Equal(kind, snap.Kind);
        Assert.Equal(x, snap.Point.X, 9);
        Assert.Equal(y, snap.Point.Y, 9);
    }

    [Fact]
    public void PerpendicularProjectsOntoSlopingSegmentAndTakesPriorityOverNearest()
    {
        var line = Add(EntityKind.Line, new(1, 2), new(7, 10));
        var result = Snap(ObjectSnapMode.Perpendicular | ObjectSnapMode.Nearest, new(0, 9), new(4.03, 6.04));
        AssertContact(result, ObjectSnapKind.Perpendicular, 4, 6);
        Assert.Equal(line.Id, result!.EntityId);
        Assert.Equal(0.05, result.Distance, 9);
    }

    [Fact]
    public void CoincidentMidpointShowsPerpendicularUnlessAnIntersectionWins()
    {
        Add(EntityKind.Line, new(0, 5), new(10, 5));
        var modes = new LayoutDefinition().ObjectSnaps | ObjectSnapMode.Perpendicular;
        AssertContact(Snap(modes, new(5, 1e17), new(5, 5)), ObjectSnapKind.Perpendicular, 5, 5);
        Add(EntityKind.Line, new(5, -2), new(5, 8));
        AssertContact(Snap(modes, new(5, 20), new(5, 5)), ObjectSnapKind.Intersection, 5, 5);
    }

    [Fact]
    public void PerpendicularUsesPolylineSegmentsAndClosingRectangleEdge()
    {
        Add(EntityKind.Polyline, new(-8, -4), new(0, -4), new(0, 8));
        Add(EntityKind.Rectangle, new(10, -5), new(20, 7));
        AssertContact(Snap(ObjectSnapMode.Perpendicular, new(4, 3), new(0, 3)), ObjectSnapKind.Perpendicular, 0, 3);
        AssertContact(Snap(ObjectSnapMode.Perpendicular, new(4, 3), new(10, 3)), ObjectSnapKind.Perpendicular, 10, 3);
    }

    [Fact]
    public void NoSnapWithoutReferenceOrForExtensionsDegenerateGeometryAndZeroLengthDirections()
    {
        Add(EntityKind.Line, new(0, 0), new(10, 0));
        Add(EntityKind.Line, new(2, 1), new(2, 1));
        const ObjectSnapMode modes = ObjectSnapMode.Perpendicular | ObjectSnapMode.Tangent;
        Assert.Null(ObjectSnapper.FindNearest(_drawing, new(5, 0), 1, modes));
        Assert.Null(Snap(modes, new(12, 3), new(10, 0), 3));
        Assert.Null(Snap(modes, new(5, 0), new(5, 0)));
        Assert.Null(Snap(modes, new(2, 5), new(2, 1)));
        Assert.Null(Snap(modes, new(2, 5), new(3, 0)));
        Assert.Null(Snap(ObjectSnapMode.Tangent, new(2, 5), new(2, 0)));
    }

    [Fact]
    public void CircleOffersBothPerpendicularsAndBothTangentsNearestThePointer()
    {
        Add(EntityKind.Circle, new CadPoint(10, -3)).Radius = 3;
        var origin = new CadPoint(10, 2);
        AssertContact(Snap(ObjectSnapMode.Perpendicular, origin, new(10, 0)), ObjectSnapKind.Perpendicular, 10, 0);
        AssertContact(Snap(ObjectSnapMode.Perpendicular, origin, new(10, -6)), ObjectSnapKind.Perpendicular, 10, -6);
        AssertContact(Snap(ObjectSnapMode.Tangent, origin, new(7.6, -1.2)), ObjectSnapKind.Tangent, 7.6, -1.2);
        AssertContact(Snap(ObjectSnapMode.Tangent, origin, new(12.4, -1.2)), ObjectSnapKind.Tangent, 12.4, -1.2);
        _layer.IsVisible = false;
        Assert.Null(Snap(ObjectSnapMode.Tangent, origin, new(12.4, -1.2)));
        Assert.Null(Snap(ObjectSnapMode.Perpendicular, origin, new(10, 0)));
    }

    [Fact]
    public void TangentRequiresAnExternalReferenceAndPositiveRadius()
    {
        var circle = Add(EntityKind.Circle, new CadPoint(0, 0));
        circle.Radius = 3;
        Assert.Null(ObjectSnapper.FindNearest(_drawing, new(3, 0), 10, ObjectSnapMode.Tangent));
        Assert.Null(Snap(ObjectSnapMode.Tangent, new(2, 0), new(3, 0), 10));
        Assert.Null(Snap(ObjectSnapMode.Tangent, new(3, 0), new(3, 0), 10));
        Assert.Null(Snap(ObjectSnapMode.Perpendicular, new(3, 0), new(3, 0)));
        Assert.Null(Snap(ObjectSnapMode.Perpendicular, new(0, 0), new(3, 0)));
        circle.Radius = 0;
        Assert.Null(Snap(ObjectSnapMode.Tangent | ObjectSnapMode.Perpendicular, new(5, 0), new(0, 0)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ArcOnlyOffersContactsOnItsActualSweep(int side)
    {
        Add(EntityKind.Arc, new(-3, 0), new(0, 3 * side), new(3, 0));
        AssertContact(Snap(ObjectSnapMode.Tangent, new(5, 0), new(1.8, 2.4 * side)), ObjectSnapKind.Tangent, 1.8, 2.4 * side);
        Assert.Null(Snap(ObjectSnapMode.Tangent, new(5, 0), new(1.8, -2.4 * side)));
        AssertContact(Snap(ObjectSnapMode.Perpendicular, new(0, 5), new(0, 3 * side)), ObjectSnapKind.Perpendicular, 0, 3 * side);
        Assert.Null(Snap(ObjectSnapMode.Perpendicular, new(0, 5), new(0, -3 * side)));
    }
}
