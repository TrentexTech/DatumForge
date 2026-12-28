using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;

namespace DatumForge.Tests;

public sealed class SplineTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;
    private DrawingEntity Shape => Assert.Single(Drawing.Entities);

    private void Run(string input)
    {
        var result = _engine.Execute(input);
        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void InteractiveFitPointsCanBeCorrectedBeforeOneUndoableEdit()
    {
        Run("SP");
        Run("0,0");
        Run("@10,10");
        Assert.False(_engine.Execute("").Success);
        Assert.False(_engine.Execute("CLOSE").Success);
        Assert.False(_engine.SubmitPoint(new(10, 10)).Success);
        Run("12,10");
        Run("BACK");
        Assert.Equal(new CadPoint(10, 10), _engine.Anchor);
        Run("@10,-10");
        Assert.False(_engine.CanUndo);
        Run("");
        Assert.Equal(EntityKind.Spline, Shape.Kind);
        Assert.Equal(3, Shape.Points.Count);
        Assert.True(Assert.Single(EntityProperties.Measurements(Shape)).Value > 20 * Math.Sqrt(2));
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
        Run("REDO");
        Assert.Equal(new CadPoint(20, 0), Shape.Points[^1]);
        Run("SP");
        Run("2,2");
        _engine.Cancel();
        Assert.Empty(_engine.Vertices);
        Assert.False(_engine.HasPendingInput);
    }

    [Theory]
    [InlineData("SP 1,2 3,4")]
    [InlineData("SP 0,0 1,0 0,0 CLOSE")]
    [InlineData("SPLINE 1,2 1,2 3,4 5,6")]
    [InlineData("SPLINE 1,2 3,4 5,6 bad")]
    public void InvalidCommandsLeavePendingWorkIntact(string command)
    {
        Run("LINE");
        Run("3,4");
        Assert.False(_engine.Execute(command).Success);
        Assert.Equal(new CadPoint(3, 4), _engine.Anchor);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" CLOSE")]
    public void UnevenSpansInterpolateAndHaveMatchingTangentDirections(string closing)
    {
        Run("SPLINE 0,0 40,5 41,6 100,10" + closing);
        var spans = SplineGeometry.Spans(Shape.Points).ToArray();
        Assert.Equal(Shape.Points.Count - 1, spans.Length);
        for (var i = 0; i < spans.Length; i++)
        {
            var span = spans[i];
            Assert.Equal(Shape.Points[i], span.PointAt(0));
            Assert.Equal(Shape.Points[i + 1], span.PointAt(1));
            if (i == 0 && closing.Length == 0) continue;
            var incoming = spans[(i + spans.Length - 1) % spans.Length].Second;
            var ax = span.Start.X - incoming.X;
            var ay = span.Start.Y - incoming.Y;
            var bx = span.First.X - span.Start.X;
            var by = span.First.Y - span.Start.Y;
            Assert.Equal(0, ax * by - ay * bx, 9);
            Assert.True(ax * bx + ay * by > 0);
        }
    }

    [Fact]
    public void ClosedSquareFitHasCurvedAreaBoundsAndContactsBeyondTheChords()
    {
        Run("SP 0,0 8,0 8,8 0,8 CLOSE");
        var index = new DrawingSpatialIndex();
        var bottom = new CadPoint(4, -1);
        Assert.Equal(64 * 41d / 30, EntityProperties.Measurements(Shape).Single(m => m.IsArea).Value, 9);
        Assert.Equal(-1, SplineGeometry.Spans(Shape.Points).First().Bounds.Bottom, 10);
        Assert.NotNull(EntityHitTester.HitTest(Drawing, bottom, .01, index));
        Assert.Null(EntityHitTester.HitTest(Drawing, new(4, 0), .1, index));
        Assert.Empty(EntityRectangleSelector.Select(Drawing, new(0, 0), new(8, 8), false, index));
        Assert.Single(EntityRectangleSelector.Select(Drawing, new(-1, -1), new(9, 9), false, index));
        Assert.Single(EntityRectangleSelector.Select(Drawing, new(3.9, -1.1), new(4.1, -.9), true, index));
        Assert.Empty(EntityRectangleSelector.Select(Drawing, new(3.9, -.1), new(4.1, .1), true, index));
        void Snap(ObjectSnapMode mode, CadPoint? from = null)
        {
            var result = ObjectSnapper.FindNearest(Drawing, bottom, .01, mode, index, from);
            Assert.NotNull(result);
            Assert.True(EntityGeometry.Distance(bottom, result.Point) < 1e-8);
        }
        Snap(ObjectSnapMode.Midpoint);
        Snap(ObjectSnapMode.Nearest);
        Snap(ObjectSnapMode.Tangent, new(-2, -1));
        Snap(ObjectSnapMode.Perpendicular, new(4, -5));
        Assert.NotNull(ObjectSnapper.FindNearest(Drawing, new(8, 8), .01, ObjectSnapMode.Endpoint));
        Run("LINE 1,-1 6,-1");
        Snap(ObjectSnapMode.Intersection);
    }

    [Fact]
    public void ClosedSeamMovesOnceWithGripPropertyAndStretch()
    {
        Run("SP 0,0 8,0 8,8 0,8 CLOSE");
        Run("SELECT LAST");
        Assert.Equal(4, EntityGrip.Handles(Shape).Count());
        var grip = _engine.BeginGrip(EntityGrip.Handles(Shape).First());
        Assert.NotNull(grip);
        Assert.True(_engine.ApplyGrip(grip, new(-2, 0)).Success);
        Assert.Equal(new CadPoint(-2, 0), Shape.Points[^1]);
        Run("SET V1X -3");
        Assert.Equal(Shape.Points[0], Shape.Points[^1]);
        Assert.False(_engine.Execute("SET V1X 8").Success);
        Run("STRETCH -4,-1 -2,1 @1,2");
        Assert.Equal(new CadPoint(-2, 2), Shape.Points[0]);
        Assert.Equal(Shape.Points[0], Shape.Points[^1]);
        Run("UNDO");
        Assert.Equal(new CadPoint(-3, 0), Shape.Points[0]);
    }

    [Theory]
    [InlineData("CIRCLE 4,-3 2")]
    [InlineData("ELLIPSE 4,-3 3 2")]
    [InlineData("EA 4,-3 3 2 0 180")]
    public void IntersectionSnapsIncludeTangenciesToOtherCurves(string other)
    {
        Run("SP 0,0 8,0 8,8 0,8 CLOSE");
        Run(other);
        var hit = ObjectSnapper.FindNearest(Drawing, new(4, -1), .01, ObjectSnapMode.Intersection);
        Assert.NotNull(hit);
        Assert.Equal(4, hit.Point.X, 8);
        Assert.Equal(-1, hit.Point.Y, 8);
    }

    [Fact]
    public void MultipleIntersectionsUseTheRequestedExtremeAcrossAllSpans()
    {
        Run("SP wave = 0,-1 5,1 10,-1 15,1 20,-1");
        Assert.False(_engine.Execute("CALC INTERSECTION(wave,XAXIS)").Success);
        Run("LINE INTERSECTION(XAXIS,wave,LEFT) INTERSECTION(wave,XAXIS,RIGHT)");
        var points = Drawing.Entities[1].Points;
        Assert.InRange(points[0].X, 0, 5);
        Assert.InRange(points[1].X, 15, 20);
    }

    [Theory]
    [InlineData("LINE 4,-6 4,-2", "EXTEND END TO #001")]
    [InlineData("LINE 4,-6 4,3", "TRIM 4,2 BY #001")]
    public void BoundaryEditsStopAtTheCurveAndLeaveTheSplineIntact(string line, string edit)
    {
        Run("SP 0,0 8,0 8,8 0,8 CLOSE");
        var spline = Shape;
        Run(line);
        Run("SELECT LAST");
        Run(edit);
        Assert.Same(spline, Drawing.Entities[0]);
        Assert.Equal(-1, Drawing.Entities[1].Points[^1].Y, 9);
        Run("SELECT #001");
        Assert.False(_engine.Execute("SPLIT 4,-1").Success);
    }

    [Fact]
    public void TransformationsPreserveTheInterpolatedCurveAndUndo()
    {
        Run("SP 0,0 8,0 8,8 0,8 CLOSE");
        Run("SELECT LAST");
        Run("MIRROR 0,0 10,0");
        var mirrored = SplineGeometry.Spans(Shape.Points).First().PointAt(.5);
        Assert.Equal(1, mirrored.Y, 10);
        Run("UNDO");
        Assert.Equal(-1, SplineGeometry.Spans(Shape.Points).First().PointAt(.5).Y, 10);
    }

    [Fact]
    public void NamedCurveExposesItsEndpointsAndTrueIntersectionsInScripts()
    {
        var result = _engine.ExecuteScript("SPLINE wave = 0,0 5,5 10,0\nLINE START(wave) END(wave)\nLINE INTERSECTION(wave,LINE((5,0),(5,10))) 7,7");
        Assert.True(result.Success, result.Message);
        Assert.Equal(new CadPoint(10, 0), Drawing.Entities[1].Points[^1]);
        Assert.Equal(new CadPoint(5, 5), Drawing.Entities[2].Points[0]);
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
    }

    [Fact]
    public void ExplodeAndJoinSampleTheCurveAndUndoRestoresFitPoints()
    {
        Run("SP 0,0 10,10 20,0");
        Run("SELECT LAST");
        Run("EXPLODE");
        Assert.True(Drawing.Entities.Count > 10);
        Assert.All(Drawing.Entities, e => Assert.Equal(EntityKind.Line, e.Kind));
        Run("UNDO");
        Assert.Equal(EntityKind.Spline, Shape.Kind);
        Run("LINE 20,0 30,0");
        Run("SELECT ALL");
        Run("JOIN");
        Assert.Equal(EntityKind.Polyline, Shape.Kind);
        Assert.True(Shape.Points.Count > 10);
        Assert.Equal(new CadPoint(30, 0), Shape.Points[^1]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" CLOSE")]
    public void SvgRoundTripRetainsFitPointsAndHonorsExternallyEditedControls(string closing)
    {
        Run("SP 0,0 25,10 26,20 50,1" + closing);
        var svg = SvgDrawingExporter.Create(Drawing);
        var path = svg.Descendants().Single(e => e.Name.LocalName == "path");
        var data = path.Attribute("d")!.Value;
        Assert.Equal(Shape.Points.Count - 1, data.Count(c => c == 'C'));
        Assert.Equal(closing.Length > 0, data.EndsWith('Z'));
        var restored = Assert.Single(SvgDrawingImporter.Parse(svg.ToString()).Drawing.Entities);
        Assert.Equal(EntityKind.Spline, restored.Kind);
        Assert.Equal(Shape.Points, restored.Points);
        path.SetAttributeValue("d", "M 0 0 C 0 10 5 10 5 0 C 5 -10 10 -10 10 0");
        var edited = Assert.Single(SvgDrawingImporter.Parse(svg.ToString()).Drawing.Entities);
        Assert.Equal(EntityKind.Bezier, edited.Kind);
        Assert.Equal(7, edited.Points.Count);
        Assert.Equal(new CadPoint(0, -10), edited.Points[1]);
    }
}
