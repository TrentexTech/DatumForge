using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class IntersectionSnapTests
{
    private readonly DrawingLayer _layer = new();
    private readonly DrawingDocument _drawing;

    public IntersectionSnapTests() => _drawing = new DrawingDocument { Layers = [_layer] };

    private DrawingEntity Add(EntityKind kind, params CadPoint[] points)
    {
        var entity = new DrawingEntity { Kind = kind, LayerId = _layer.Id, Points = [.. points] };
        _drawing.Entities.Add(entity);
        return entity;
    }

    private DrawingEntity Circle(double x, double y, double radius)
    {
        var circle = Add(EntityKind.Circle, new CadPoint(x, y));
        circle.Radius = radius;
        return circle;
    }

    private ObjectSnapResult? Snap(double x, double y, double tolerance = 0.1) =>
        ObjectSnapper.FindNearest(_drawing, new(x, y), tolerance, ObjectSnapMode.Intersection);

    private void AssertSnap(double x, double y)
    {
        var result = Snap(x + 0.02, y - 0.03);
        Assert.NotNull(result);
        Assert.Equal(ObjectSnapKind.Intersection, result.Kind);
        Assert.Equal(x, result.Point.X, 9);
        Assert.Equal(y, result.Point.Y, 9);
    }

    [Fact]
    public void CrossingTakesPrecedenceOverCoincidentMidpointButRespectsMode()
    {
        Add(EntityKind.Line, new(-10, 0), new(10, 0));
        Add(EntityKind.Line, new(0, -10), new(0, 10));
        var modes = new LayoutDefinition().ObjectSnaps | ObjectSnapMode.Nearest;
        var pointer = new CadPoint(0.1, 0);
        Assert.Equal(ObjectSnapKind.Intersection, ObjectSnapper.FindNearest(_drawing, pointer, 1, modes)?.Kind);
        Assert.Equal(ObjectSnapKind.Midpoint,
            ObjectSnapper.FindNearest(_drawing, pointer, 1, modes & ~ObjectSnapMode.Intersection)?.Kind);
    }

    [Fact]
    public void SmallPerpendicularSegmentsStillHaveAnIntersection()
    {
        Add(EntityKind.Line, new(-1e-6, 0), new(1e-6, 0));
        Add(EntityKind.Line, new(0, -1e-6), new(0, 1e-6));
        Assert.Equal(new CadPoint(0, 0), Snap(0, 0)?.Point);
    }

    [Fact]
    public void SmallCircleOnLargeCircumferenceRetainsBothCrossings()
    {
        Circle(-1e9, 0, 1e9);
        Circle(0, 0, 1);
        AssertSnap(-5e-10, 1);
        AssertSnap(-5e-10, -1);
    }

    [Fact]
    public void LongLineFindsBothCircleCrossings()
    {
        Circle(0, 0, 5);
        Add(EntityKind.Line, new(1e9, 3), new(-1e9, 3));
        AssertSnap(-4, 3);
        AssertSnap(4, 3);
        Assert.Null(Snap(0, 3));
    }

    [Fact]
    public void SegmentEndsAndArcSweepClipCandidatePoints()
    {
        Add(EntityKind.Arc, new(-5, 0), new(0, 5), new(5, 0));
        Add(EntityKind.Line, new(3, -10), new(3, 10));
        Add(EntityKind.Line, new(-3, 1), new(-3, 3.99));
        AssertSnap(3, 4);
        Assert.Null(Snap(3, -4));
        Assert.Null(Snap(-3, 4));
    }

    [Fact]
    public void SlopedTangentAndRectangleEdgesSnapToCircle()
    {
        Circle(0, 0, 5);
        Add(EntityKind.Line, new(-5, 10), new(11, -2));
        Add(EntityKind.Rectangle, new(-10, -3), new(10, -2));
        AssertSnap(3, 4);
        AssertSnap(-4, -3);
        AssertSnap(4, -3);
    }

    [Theory]
    [InlineData(6, 5, 3, 4)]
    [InlineData(10, 5, 5, 0)]
    [InlineData(3, 2, 5, 0)]
    [InlineData(3, 8, -5, 0)]
    public void CirclesSupportCrossingsAndBothKindsOfTangency(double center, double radius, double x, double y)
    {
        Circle(0, 0, 5);
        Circle(center, 0, radius);
        AssertSnap(x, y);
        if (y != 0) AssertSnap(x, -y);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(0, 3)]
    [InlineData(2.999, 2)]
    [InlineData(10.001, 5)]
    public void NoSnapForCoincidentNestedOrSeparatedCircles(double center, double radius)
    {
        Circle(0, 0, 5);
        Circle(center, 0, radius);
        Assert.Null(Snap(0, 0, 20));
    }

    [Fact]
    public void ArcAndCircleCheckBothSweepsAndLayerVisibility()
    {
        Add(EntityKind.Arc, new(-5, 0), new(0, 5), new(5, 0));
        var second = Circle(6, 0, 5);
        AssertSnap(3, 4);
        Assert.Null(Snap(3, -4));

        second.Kind = EntityKind.Arc;
        second.Points = [new(1, 0), new(6, -5), new(11, 0)];
        Assert.Null(Snap(3, 4));
        Assert.Null(Snap(3, -4));
        second.Points = [new(11, 0), new(6, 5), new(1, 0)];
        AssertSnap(3, 4);

        var hidden = new DrawingLayer { IsVisible = false };
        _drawing.Layers.Add(hidden);
        second.LayerId = hidden.Id;
        Assert.Null(Snap(3, 4));
    }

    [Fact]
    public void PolylineSelfCrossingsAreDistinctFromOrdinaryCorners()
    {
        Add(EntityKind.Polyline, new(-5, -5), new(5, 5), new(-5, 5), new(5, -5));
        AssertSnap(0, 0);
        Assert.Null(Snap(5, 5));
    }
}
