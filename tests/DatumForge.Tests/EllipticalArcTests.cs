using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;

namespace DatumForge.Tests;

public sealed class EllipticalArcTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;

    private void Run(string input)
    {
        var result = _engine.Execute(input);
        Assert.True(result.Success, result.Message);
    }

    private static CadEllipse Arc(DrawingEntity entity)
    {
        Assert.Equal(EntityKind.EllipticalArc, entity.Kind);
        Assert.True(CadEllipse.TryCreate(entity, out var arc));
        Assert.True(arc.IsArc);
        return arc;
    }

    private CadEllipse Shape => Arc(Assert.Single(Drawing.Entities));
    private static void Near(CadPoint expected, CadPoint actual) =>
        Assert.True(EntityGeometry.Distance(expected, actual) < 1e-8, $"Expected {expected}, found {actual}");

    [Fact]
    public void InteractivePicksProjectOntoRotatedAxesAndCancelClearsEachStage()
    {
        Run("EA");
        Run("2,1");
        Run("2,11");
        Run("5");
        Assert.NotNull(_engine.ArcEllipse);
        Assert.False(_engine.SubmitPoint(new(2, 1)).Success);
        Run("2,2");
        Assert.False(_engine.SubmitPoint(new(2, 20)).Success);
        Assert.True(_engine.TryPendingEllipticalArc(new(4, 1), null, out var preview));
        Assert.False(_engine.CanUndo);
        Run("4,1");
        Assert.Equal(preview, Shape);
        Near(new(2, 11), Shape.Start);
        Near(new(7, 1), Shape.End);
        Assert.Equal(1.5 * Math.PI, Shape.SweepAngle, 10);
        Run("0,0");
        Run("4");
        Run("3");
        Run("45");
        _engine.Cancel();
        Assert.Null(_engine.ArcEllipse);
        Assert.Null(_engine.EllipseStart);
        Assert.False(_engine.HasPendingInput);
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
        Run("REDO");
        Assert.Equal(preview, Shape);
    }

    [Theory]
    [InlineData("EA 0,0 5 3 0 0")]
    [InlineData("EA 0,0 5 3 35 -360")]
    [InlineData("EA 0,0 5 3 0 361")]
    [InlineData("EA 0,0 -5 3 0 90")]
    [InlineData("EA 0,0 5 0 15 90")]
    [InlineData("EA 0,0 5 3 0")]
    [InlineData("EA 0,0 5 3 0 90 bad")]
    public void InvalidCommandsNeverCommitAFullEllipseOrDisturbOtherWork(string input)
    {
        Run("LINE");
        Run("1,1");
        Assert.False(_engine.Execute(input).Success);
        Assert.Equal(new CadPoint(1, 1), _engine.Anchor);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void ScriptExposesRealEndpointsAndMeasuresOnlyTheRetainedSpan()
    {
        var result = _engine.ExecuteScript("ELLIPTICALARC rim = 0,0 2+3 3 90 -45*2\nLINE START(rim) END(rim)");
        Assert.True(result.Success, result.Message);
        var arc = Arc(Drawing.Entities[0]);
        Near(new(0, 3), Drawing.Entities[1].Points[0]);
        Near(new(5, 0), Drawing.Entities[1].Points[1]);
        var measure = Assert.Single(EntityProperties.Measurements(Drawing.Entities[0]));
        Assert.False(measure.IsArea);
        Assert.Equal(arc.Perimeter / 4, measure.Value, 8);
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
    }

    [Fact]
    public void WindowPicksSnapsAndIntersectionsExcludeTheMissingPortion()
    {
        Run("EA 0,0 10 5 180 -180");
        var arc = Shape;
        var index = new DrawingSpatialIndex();
        Assert.Equal(0, arc.Bounds.Bottom, 10);
        Assert.Equal(5, arc.Bounds.Top, 10);
        Near(new(0, 5), arc.Nearest(new(0, -.2)));
        Assert.Null(EntityHitTester.HitTest(Drawing, new(0, -5), .1, index));
        Assert.NotNull(EntityHitTester.HitTest(Drawing, new(0, 5), .1, index));
        Assert.Single(EntityRectangleSelector.Select(Drawing, new(-10, 0), new(10, 5), false, index));
        Assert.Empty(EntityRectangleSelector.Select(Drawing, new(-1, -6), new(1, -4), true, index));
        Assert.NotNull(ObjectSnapper.FindNearest(Drawing, arc.Start, .01, ObjectSnapMode.Endpoint));
        Assert.NotNull(ObjectSnapper.FindNearest(Drawing, arc.Midpoint, .01, ObjectSnapMode.Midpoint));
        Assert.Null(ObjectSnapper.FindNearest(Drawing, new(0, -5), .01, ObjectSnapMode.Quadrant));
        Run("LINE 0,-10 0,10");
        Assert.Null(ObjectSnapper.FindNearest(Drawing, new(0, -5), .01, ObjectSnapMode.Intersection));
        Assert.NotNull(ObjectSnapper.FindNearest(Drawing, new(0, 5), .01, ObjectSnapMode.Intersection));
    }

    [Fact]
    public void EditingAndMirroringPreserveLocalParametersAndUndo()
    {
        Run("EA 0,0 8 4 0 180");
        Run("SELECT LAST");
        var entity = Drawing.Entities[0];
        var grip = _engine.BeginGrip(EntityGrip.Handles(entity).Last());
        Assert.NotNull(grip);
        Assert.True(_engine.ApplyGrip(grip, new(0, 5)).Success);
        Near(new(0, 4), Shape.End);
        Run("SET RADIUSX 10");
        Run("SET STARTANGLE 90");
        Run("SET SWEEP -90");
        Assert.False(_engine.Execute("SET SWEEP 360").Success);
        var original = Shape;
        Run("MIRROR 0,0 10,0");
        Near(new(0, -4), Shape.Start);
        Near(new(10, 0), Shape.End);
        Assert.Equal(Math.PI / 2, Shape.SweepAngle, 9);
        Run("UNDO");
        Assert.Equal(original, Shape);
        Run("REDO");
        Near(new(0, -4), Shape.Start);
    }

    [Fact]
    public void SplitJoinAndExtendPreserveClockwiseTraversalAcrossTheSeam()
    {
        Run("EA 0,0 5 3 90 -180");
        var original = Shape;
        Run("SELECT LAST");
        Run("SPLIT 5,0");
        Assert.Equal(2, Drawing.Entities.Count);
        Assert.All(Drawing.Entities, e => Assert.Equal(-Math.PI / 2, Arc(e).SweepAngle, 10));
        Run("SELECT ALL");
        Run("JOIN");
        Assert.Equal(original, Shape);
        Run("LINE -8,0 -2,0");
        Run("SELECT #001");
        Run("EXTEND END TO #002");
        var extended = Arc(Drawing.Entities[0]);
        Near(new(-5, 0), extended.End);
        Assert.Equal(-1.5 * Math.PI, extended.SweepAngle, 10);
        Run("UNDO");
        Assert.Equal(original, Arc(Drawing.Entities[0]));
    }

    [Fact]
    public void JoiningBothSplitPiecesRestoresTheEllipseAndUndoRestoresTheArcs()
    {
        Run("EL 1,2 10 5 35");
        var original = Assert.Single(Drawing.Entities).Clone();
        Assert.True(CadEllipse.TryCreate(original, out var ellipse));
        Run("SELECT LAST");
        Run("SPLIT");
        Assert.True(_engine.SubmitPoint(ellipse.PointAt(1)).Success);
        Assert.True(_engine.SubmitPoint(ellipse.PointAt(5)).Success);
        Run("SELECT ALL");
        Run("JOIN");
        Assert.Equal(EntityKind.Ellipse, Assert.Single(Drawing.Entities).Kind);
        Assert.Equal(original.Points, Drawing.Entities[0].Points);
        Run("UNDO");
        Assert.Equal(2, Drawing.Entities.Count);
        Assert.Equal(Math.Tau, Drawing.Entities.Sum(e => Arc(e).SweepAngle), 9);
    }

    [Fact]
    public void TrimKeepsTwoNativeClockwisePiecesAndOffsetStaysOpen()
    {
        Run("EA 0,0 5 3 180 -180");
        Run("LINE -10,2.4 10,2.4");
        Run("SELECT #001");
        Run("TRIM 0,3 BY #002");
        var left = Arc(Drawing.Entities[0]);
        var right = Arc(Drawing.Entities[1]);
        Near(new(-3, 2.4), left.End);
        Near(new(3, 2.4), right.Start);
        Near(new(5, 0), right.End);
        Run("SELECT #002");
        Run("OFFSET 1 6,0");
        var offset = Drawing.Entities[^1];
        Assert.Equal(EntityKind.Polyline, offset.Kind);
        Assert.NotEqual(offset.Points[0], offset.Points[^1]);
        Near(new(6, 0), offset.Points[^1]);
    }

    [Theory]
    [InlineData(10, 4, 25, 240, 33)]
    [InlineData(4, 9, 300, -110, -55)]
    [InlineData(4, 9, 20, -180, 34)]
    public void SvgRoundTripPreservesRotatedAxesAndTraversal(int x, int y, int start, int sweep, int rotation)
    {
        Run($"EA 3,7 {x} {y} {start} {sweep} {rotation}");
        var before = Shape;
        var svg = SvgDrawingExporter.Create(Drawing).ToString();
        Assert.Contains(" A ", svg);
        var result = SvgDrawingImporter.Parse(svg);
        Assert.Empty(result.Warnings);
        var after = Arc(Assert.Single(result.Drawing.Entities));
        Near(before.Center, after.Center);
        Near(before.Start, after.Start);
        Near(before.Midpoint, after.Midpoint);
        Near(before.End, after.End);
        Assert.Equal(before.SweepAngle, after.SweepAngle, 8);
    }
}
