using Avalonia;
using DatumForge.App.Controls;
using DatumForge.Core.Editing;

namespace DatumForge.Tests;

public sealed class ViewportClipTests
{
    private static readonly Rect View = new(-300, -200, 600, 400);

    [Theory]
    [InlineData(-1e12, 0, 1e12, 0, -300, 0, 300, 0)]
    [InlineData(-1e30, -1e30, 1e30, 1e30, -200, -200, 200, 200)]
    [InlineData(-1e30, 10, 1e12, 10, -300, 10, 300, 10)]
    [InlineData(30, 1e9, 30, -1e9, 30, 200, 30, -200)]
    [InlineData(600, 600, -600, -600, 200, 200, -200, -200)]
    [InlineData(-400, 200, 10, 200, -300, 200, 10, 200)]
    [InlineData(-40, 8, 10, 5, -40, 8, 10, 5)]
    public void SegmentKeepsVisiblePortionInDrawingOrder(double x1, double y1, double x2, double y2,
        double ax, double ay, double bx, double by)
    {
        var first = new Point(x1, y1);
        var last = new Point(x2, y2);
        Assert.True(ViewportClip.Segment(View, ref first, ref last));
        Assert.Equal(ax, first.X, 3);
        Assert.Equal(ay, first.Y, 3);
        Assert.Equal(bx, last.X, 3);
        Assert.Equal(by, last.Y, 3);
    }

    [Theory]
    [InlineData(-400, -1e10, -400, 1e10)]
    [InlineData(0, -1000, 1000, 0)]
    [InlineData(double.PositiveInfinity, 0, 0, 0)]
    public void RejectsInvisibleOrInvalidLines(double x1, double y1, double x2, double y2)
    {
        var first = new Point(x1, y1);
        var last = new Point(x2, y2);
        Assert.False(ViewportClip.Segment(View, ref first, ref last));
    }

    [Theory]
    [InlineData(0.001)]
    [InlineData(-0.001)]
    [InlineData(0.000001)]
    public void NearCollinearMajorArcOnlySubmitsTwoShortEnds(double rise)
    {
        Assert.True(ArcGeometry.TryCreate(new(-100, 0), new(200, rise), new(100, 0), out var arc));
        Assert.True(arc.Radius * Math.Abs(arc.SweepAngle) > 90_000_000);
        var pieces = new ViewportClip.ArcSection[ViewportClip.MaxArcSections];
        var count = ViewportClip.ArcSections(View, new Point(arc.Center.X, -arc.Center.Y), arc.Radius,
            -arc.StartAngle, -arc.SweepAngle, pieces);

        Assert.Equal(2, count);
        Assert.Equal(0, pieces[0].Offset);
        Assert.Equal(Math.Abs(arc.SweepAngle), pieces[1].Offset + pieces[1].Length, 12);
        foreach (var piece in pieces[..count]) Assert.InRange(piece.Length * arc.Radius, 199.99, 200.01);
    }

    [Fact]
    public void RejectsSurroundingAndDistantCirclesAndInvisibleHalfOfACrossingCircle()
    {
        var pieces = new ViewportClip.ArcSection[ViewportClip.MaxArcSections];
        Assert.Equal(0, ViewportClip.ArcSections(View, default, 1e9, 0, Math.Tau, pieces));
        Assert.Equal(0, ViewportClip.ArcSections(View, new Point(-1e9, 100), 200, 0, Math.Tau, pieces));
        Assert.Equal(0, ViewportClip.ArcSections(View, new Point(1e9, 0), 1e9, -Math.PI / 2, Math.PI, pieces));
        Assert.Equal(1, ViewportClip.ArcSections(View, new Point(1e9, 0), 1e9, -Math.PI / 2, -Math.PI, pieces));
        Assert.Equal(400, pieces[0].Length * 1e9, 4);
    }

    [Theory]
    [InlineData(0.55, 2 * Math.PI)]
    [InlineData(-0.55, -2 * Math.PI)]
    [InlineData(2.4, -4.7)]
    [InlineData(-3.1, 0.2)]
    public void ArcSectionsMatchVisibilityAcrossAllFourEdges(double start, double sweep)
    {
        var pieces = new ViewportClip.ArcSection[ViewportClip.MaxArcSections];
        var count = ViewportClip.ArcSections(View, default, 320, start, sweep, pieces);
        if (Math.Abs(sweep) == Math.Tau) Assert.Equal(5, count);
        for (var i = 0; i <= 1000; i++)
        {
            var offset = Math.Abs(sweep) * i / 1000;
            var angle = start + Math.Sign(sweep) * offset;
            var point = new Point(320 * Math.Cos(angle), 320 * Math.Sin(angle));
            var included = false;
            for (var j = 0; j < count; j++)
                included |= offset >= pieces[j].Offset && offset <= pieces[j].Offset + pieces[j].Length;
            Assert.Equal(View.Contains(point), included);
        }
    }
}
