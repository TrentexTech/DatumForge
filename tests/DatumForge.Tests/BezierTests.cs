using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;

namespace DatumForge.Tests;

public sealed class BezierTests
{
    private const string Arch = "BZ 0,0 0,8 8,8 8,0";
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;
    private DrawingEntity Shape => Assert.Single(Drawing.Entities);
    private static CubicSpan SingleSpan(DrawingEntity e) => Assert.Single(BezierGeometry.Spans(e.Points));

    private void Run(string input)
    {
        var result = _engine.Execute(input);
        Assert.True(result.Success, result.Message);
    }

    private static void Near(CadPoint expected, CadPoint actual) =>
        Assert.True(EntityGeometry.Distance(expected, actual) < 1e-8, $"Expected {expected}, found {actual}");

    [Fact]
    public void FourPicksAllowBackAndRelativeEntryAndCommitOnce()
    {
        Run("Bézier");
        Run("0,0");
        Run("8<90");
        Run("6,8");
        Run("BACK");
        Assert.Equal(2, _engine.Vertices.Count);
        Assert.False(_engine.Execute("").Success);
        Assert.False(_engine.Execute("CLOSE").Success);
        Run("@8,0");
        Assert.False(_engine.CanUndo);
        Run("@0,-8");
        Assert.Empty(_engine.Vertices);
        Assert.Equal(EntityKind.Bezier, Shape.Kind);
        Near(new(4, 6), SingleSpan(Shape).PointAt(.5));
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
        Run("REDO");
        Assert.Equal(16, Assert.Single(EntityProperties.Measurements(Shape)).Value, 9);
        Run("BZ");
        Run("1,1");
        _engine.Cancel();
        Assert.Empty(_engine.Vertices);
        Assert.False(_engine.HasPendingInput);
    }

    [Theory]
    [InlineData("BZ 1,2 1,2 1,2 1,2")]
    [InlineData("BEZIER 0,0 1,2 2,3")]
    [InlineData("BZ 1,2 3,4 5,6 7,8 9,10")]
    [InlineData("BZ 1,2 3,4 5,6 bad")]
    public void InvalidCommandsLeaveAnUnfinishedLineIntact(string command)
    {
        Run("LINE");
        Run("3,4");
        Assert.False(_engine.Execute(command).Success);
        Assert.Equal(new CadPoint(3, 4), _engine.Anchor);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void CoincidentHandlesAreValidAndNamedCurvesExposeEndpointsAndMidpoint()
    {
        var result = _engine.ExecuteScript("BEZIER arch = 0,0 0,0 8,8 8,8\nLINE START(arch) MIDPOINT(arch)\nLINE MIDPOINT(arch) END(arch)");
        Assert.True(result.Success, result.Message);
        Near(new(4, 4), Drawing.Entities[1].Points[1]);
        Near(new(8, 8), Drawing.Entities[2].Points[1]);
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
    }

    [Fact]
    public void RetractedHandlesDoNotCreateFalseTangentsOrPerpendiculars()
    {
        Run("BZ 0,0 0,0 6,0 6,0");
        var mode = ObjectSnapMode.Tangent | ObjectSnapMode.Perpendicular;
        Assert.Null(ObjectSnapper.FindNearest(Drawing, new(0, 0), .01, mode, reference: new(2, 1)));
        Assert.Null(ObjectSnapper.FindNearest(Drawing, new(6, 0), .01, mode, reference: new(2, 1)));
        Assert.NotNull(ObjectSnapper.FindNearest(Drawing, new(0, 0), .01, mode, reference: new(0, 1)));
    }

    [Fact]
    public void SelectionAndSnapsFollowTheCurveAndIgnoreTheControlPolygon()
    {
        Run(Arch);
        var index = new DrawingSpatialIndex();
        var top = new CadPoint(4, 6);
        Assert.Equal(new CadSelectionBounds(0, 0, 8, 6), EntityGeometry.VisibleBounds(Drawing));
        Assert.Single(EntityRectangleSelector.Select(Drawing, new(0, 0), new(8, 6), false, index));
        Assert.Single(EntityRectangleSelector.Select(Drawing, new(3.9, 5.9), new(4.1, 6.1), true, index));
        Assert.Empty(EntityRectangleSelector.Select(Drawing, new(-.1, 7.9), new(.1, 8.1), true, index));
        Assert.Null(EntityHitTester.HitTest(Drawing, new(0, 8), .1, index));
        Assert.NotNull(EntityHitTester.HitTest(Drawing, top, .1, index));
        Assert.Null(ObjectSnapper.FindNearest(Drawing, new(0, 8), .1, ObjectSnapMode.Endpoint, index));
        Assert.NotNull(ObjectSnapper.FindNearest(Drawing, new(8, 0), .1, ObjectSnapMode.Endpoint, index));
        void Snap(ObjectSnapMode mode, CadPoint? origin = null)
        {
            var hit = ObjectSnapper.FindNearest(Drawing, top, .1, mode, index, origin);
            Assert.NotNull(hit);
            Near(top, hit.Point);
        }
        Snap(ObjectSnapMode.Nearest);
        Snap(ObjectSnapMode.Midpoint);
        Snap(ObjectSnapMode.Perpendicular, new(4, 10));
        Snap(ObjectSnapMode.Tangent, new(12, 6));
        Run("LINE 4,0 4,10");
        Snap(ObjectSnapMode.Intersection);
        Assert.Null(ObjectSnapper.FindNearest(Drawing, new(4, 8), .1, ObjectSnapMode.Intersection));
    }

    [Fact]
    public void HandlesMoveIndependentlyAndAnchorsCarryHandlesExactlyOnce()
    {
        Run(Arch);
        Run("SELECT LAST");
        var grip = _engine.BeginGrip(EntityGrip.Handles(Shape).ElementAt(1));
        Assert.NotNull(grip);
        Assert.True(_engine.ApplyGrip(grip, new(-1, 9)).Success);
        Assert.Equal(new CadPoint(0, 0), Shape.Points[0]);
        Assert.Equal(new CadPoint(8, 8), Shape.Points[2]);
        Run("SET V1X 1");
        Near(new(0, 9), Shape.Points[1]);
        Run("SET V3Y 7");
        Near(new(8, 0), Shape.Points[3]);
        Run("STRETCH 7,-1 9,9 @2,3");
        Near(new(10, 10), Shape.Points[2]);
        Near(new(10, 3), Shape.Points[3]);
        Run("UNDO");
        Near(new(8, 7), Shape.Points[2]);
        Near(new(8, 0), Shape.Points[3]);
    }

    [Fact]
    public void SplitJoinAndExplodePreserveCubicGeometryAcrossTheSeam()
    {
        Run(Arch);
        var original = SingleSpan(Shape);
        Run("SELECT LAST");
        Run("SPLIT 4,6");
        Assert.Equal(2, Drawing.Entities.Count);
        var left = SingleSpan(Drawing.Entities[0]);
        var right = SingleSpan(Drawing.Entities[1]);
        for (var i = 0; i <= 20; i++)
        {
            Near(original.PointAt(i / 40d), left.PointAt(i / 20d));
            Near(original.PointAt(.5 + i / 40d), right.PointAt(i / 20d));
        }
        Run("SELECT ALL");
        Run("JOIN");
        Assert.Equal(EntityKind.Bezier, Shape.Kind);
        Assert.Equal(7, Shape.Points.Count);
        Run("SELECT LAST");
        Run("SET V4Y 7");
        Assert.Equal(7, Shape.Points[2].Y, 8);
        Assert.Equal(7, Shape.Points[4].Y, 8);
        Run("UNDO");
        Run("SELECT LAST");
        Run("EXPLODE");
        Assert.Equal(left, SingleSpan(Drawing.Entities[0]));
        Assert.Equal(right, SingleSpan(Drawing.Entities[1]));
        Run("SELECT #001");
        Run("EXPLODE");
        Assert.True(Drawing.Entities.Count > 3);
        Assert.Single(Drawing.Entities, e => e.Kind == EntityKind.Bezier);
    }

    [Fact]
    public void ClosedCurveCanBeCutAcrossTheSeamAndRetainsAreaAndLinkedGrips()
    {
        Run("BZ 0,0 0,8 8,8 0,0");
        Assert.Equal(3, EntityGrip.Handles(Shape).Count());
        Assert.True(EntityProperties.Measurements(Shape).Single(m => m.IsArea).Value > 0);
        var before = SingleSpan(Shape);
        Run("SELECT LAST");
        Run("SET V1X 2");
        Near(new(2, 0), Shape.Points[^1]);
        Near(new(2, 8), Shape.Points[1]);
        Near(new(10, 8), Shape.Points[2]);
        Run("UNDO");
        Run("SELECT LAST");
        Run("SPLIT 1.125,4.5 3.375,4.5");
        Assert.Equal(2, Drawing.Entities.Count);
        Near(before.PointAt(.5), SingleSpan(Drawing.Entities[0]).PointAt(.5));
        var wrap = BezierGeometry.Spans(Drawing.Entities[1].Points).ToArray();
        Assert.Equal(2, wrap.Length);
        Near(before.PointAt(.875), wrap[0].PointAt(.5));
        Near(before.PointAt(.125), wrap[1].PointAt(.5));
    }

    [Theory]
    [InlineData("BZ 4,-2 2,3 6,9 4,14")]
    [InlineData("BZ 1,9 3,5 5,5 7,9")]
    [InlineData("BZ 4,0 4,0 4,12 4,12")]
    [InlineData("SP 4,-5 4,5 4,15")]
    public void CubicIntersectionsSnapAndTrimAcrossCurvesOfDifferentDegrees(string other)
    {
        Run(Arch);
        Run(other);
        var hit = ObjectSnapper.FindNearest(Drawing, new(4, 6), .01, ObjectSnapMode.Intersection);
        Assert.NotNull(hit);
        Near(new(4, 6), hit.Point);
        Run("SELECT #001");
        Run("TRIM 1.25,4.5 BY #002");
        Near(new(4, 6), SingleSpan(Drawing.Entities[0]).Start);
    }

    [Fact]
    public void TwoCubicCrossingsCanRemoveTheMiddleWithoutFlatteningEitherSide()
    {
        Run(Arch);
        Run("BZ 0,9 0,1 8,1 8,9");
        Run("SELECT #001");
        Run("TRIM 4,6 BY #002");
        Assert.Equal(3, Drawing.Entities.Count);
        Near(new(1.25, 4.5), SingleSpan(Drawing.Entities[0]).End);
        Near(new(6.75, 4.5), SingleSpan(Drawing.Entities[1]).Start);
        Run("UNDO");
        Run("LINE INTERSECTION(#001,#002,LEFT) INTERSECTION(#002,#001,RIGHT)");
        Near(new(1.25, 4.5), Drawing.Entities[2].Points[0]);
        Near(new(6.75, 4.5), Drawing.Entities[2].Points[1]);
    }

    [Fact]
    public void TrimKeepsEditableCubicsAndExtendUsesTheActualBoundary()
    {
        Run(Arch);
        var original = SingleSpan(Shape);
        Run("LINE 4,-1 4,10");
        Run("SELECT #001");
        Run("TRIM 1.25,4.5 BY #002");
        var retained = SingleSpan(Drawing.Entities[0]);
        Near(original.PointAt(.5), retained.Start);
        Near(original.PointAt(.75), retained.PointAt(.5));
        Run("UNDO");
        Run("LINE 4,0 4,3");
        Run("SELECT LAST");
        Run("EXTEND END TO #001");
        Near(new(4, 6), Drawing.Entities[2].Points[^1]);
    }

    [Theory]
    [InlineData("BZ 0,0 0,8 8,8 8,0")]
    [InlineData("BZ 0,0 0,8 8,8 0,0")]
    public void SvgRoundTripPreservesAllFourControlPoints(string command)
    {
        Run(command);
        var svg = SvgDrawingExporter.Create(Drawing);
        var path = svg.Descendants().Single(e => e.Name.LocalName == "path");
        Assert.Contains(" C ", path.Attribute("d")!.Value);
        var result = SvgDrawingImporter.Parse(svg.ToString());
        var entity = Assert.Single(result.Drawing.Entities);
        Assert.Equal(EntityKind.Bezier, entity.Kind);
        Assert.Equal(Shape.Points, entity.Points);
    }
}
