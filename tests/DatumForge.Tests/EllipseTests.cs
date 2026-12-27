using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class EllipseTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;

    private void Run(string command)
    {
        var result = _engine.Execute(command);
        Assert.True(result.Success, result.Message);
    }

    private CadEllipse Shape()
    {
        Assert.True(CadEllipse.TryCreate(Assert.Single(Drawing.Entities), out var ellipse));
        return ellipse;
    }

    [Fact]
    public void NamedEllipseAcceptsExpressionsAndMeasuresAsAClosedCurve()
    {
        var result = _engine.ExecuteScript("ELLIPSE Oval = 10,20 2+3 3 30\nCHECK CLOSED Oval\nMEASURE AREA Oval");
        Assert.True(result.Success, result.Message);
        var ellipse = Shape();
        Assert.Equal(new CadPoint(10, 20), ellipse.Center);
        Assert.Equal(Math.PI / 6, ellipse.Angle, 10);
        var measurements = EntityProperties.Measurements(Drawing.Entities[0]);
        Assert.Equal(15 * Math.PI, measurements.Single(m => m.IsArea).Value, 9);
        Assert.Equal(25.5269988634, measurements.Single(m => m.Label == "Perimeter").Value, 9);
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
        Run("REDO");
        Assert.Equal(ellipse, Shape());
    }

    [Fact]
    public void ConstructionFunctionsRespectLineExtentsAndEllipseTangents()
    {
        Run("EL Oval = 0,0 5 3");
        Run("LINE Ray = CENTER(Oval) INTERSECTION(Oval,XAXIS,RIGHT)");
        Assert.Equal(new CadPoint(5, 0), Drawing.Entities[1].Points[1]);
        Run("LINE 10,0 TANGENT((10,0),Oval,TOP)");
        Assert.Equal(2.5, Drawing.Entities[2].Points[1].X, 9);
        Run("LINE 0,0 INTERSECTION(Ray,Oval)");
        Assert.Equal(new CadPoint(5, 0), Drawing.Entities[3].Points[1]);
    }

    [Fact]
    public void InteractiveInputProjectsThirdPickAndResetsConstructionState()
    {
        Run("EL");
        Assert.False(_engine.SubmitPoint(default).Completed);
        Assert.False(_engine.SubmitPoint(default).Success);
        Assert.True(_engine.SubmitPoint(new(4, 3)).Success);
        Assert.False(_engine.SubmitPoint(new(8, 6)).Success);
        Assert.Empty(Drawing.Entities);
        Assert.True(_engine.TryPendingEllipse(new(1, 7), null, out var preview));
        Assert.True(_engine.SubmitPoint(new(1, 7)).Completed);
        Assert.Equal(preview, Shape());
        Assert.Equal(5, preview.RadiusY, 10);
        Assert.Null(_engine.EllipseAxis);
        Run("EL");
        _engine.SubmitPoint(new(2, 2));
        _engine.SubmitPoint(new(2, 6));
        _engine.Cancel();
        Assert.Null(_engine.EllipseAxis);
        Assert.Null(_engine.Anchor);
        Assert.Equal(preview, Shape());
    }

    [Theory]
    [InlineData("ELLIPSE 0,0 0 2")]
    [InlineData("EL 0,0 3 -2")]
    [InlineData("EL 0,0 3,4 6,8")]
    [InlineData("EL 0,0 5 3 invalid")]
    [InlineData("EL 0,0 5")]
    public void InvalidArgumentsLeaveNoGeometryOrHistory(string input)
    {
        Assert.False(_engine.Execute(input).Success);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
        Assert.Null(_engine.EllipseAxis);
        Run("EL 0,0 4 2");
        Assert.Equal(4, Shape().RadiusX);
    }

    [Fact]
    public void RotatedBoundsAndCrossingSelectionUseTheOutlineOnly()
    {
        Run("EL 0,0 4,3 0,2.5");
        var ellipse = Shape();
        Assert.Equal(2, ellipse.RadiusY, 10);
        Assert.Equal(double.Hypot(4, 1.2), ellipse.Bounds.Right, 10);
        Assert.Equal(double.Hypot(3, 1.6), ellipse.Bounds.Top, 10);
        var index = new DrawingSpatialIndex();
        Assert.Null(EntityHitTester.HitTest(Drawing, new(2, 1.5), .1, index));
        Assert.Same(Drawing.Entities[0], EntityHitTester.HitTest(Drawing, new(-1.2, 1.6), .1, index));
        Assert.Empty(EntityRectangleSelector.Select(Drawing, new(-1, -1), new(1, 1), true, index));
        Assert.Single(EntityRectangleSelector.Select(Drawing, new(-1.3, 1.5), new(-1.1, 1.7), true, index));
        Assert.Empty(EntityRectangleSelector.Select(Drawing, new(-4, -3), new(4, 3), false, index));
        Assert.Single(EntityRectangleSelector.Select(Drawing, new(-5, -4), new(5, 4), false, index));
    }

    [Fact]
    public void SnapsCoverAxesTangencyNearestAndSegmentIntersections()
    {
        Run("EL 0,0 5 3");
        var index = new DrawingSpatialIndex();
        void Snap(ObjectSnapMode mode, CadPoint expected, CadPoint? from = null)
        {
            var hit = ObjectSnapper.FindNearest(Drawing, expected, .01, mode, index, from);
            Assert.NotNull(hit);
            Assert.True(EntityGeometry.Distance(expected, hit.Point) < 1e-8);
        }
        Snap(ObjectSnapMode.Center, default);
        Snap(ObjectSnapMode.Quadrant, new(0, -3));
        Snap(ObjectSnapMode.Tangent, new(2.5, 1.5 * Math.Sqrt(3)), new(10, 0));
        Snap(ObjectSnapMode.Nearest, new(3, 2.4));
        Snap(ObjectSnapMode.Perpendicular, new(3, 2.4), new(3 + 3d / 25, 2.4 + 2.4 / 9));
        Assert.Null(ObjectSnapper.FindNearest(Drawing, new(5, 0), .1, ObjectSnapMode.Endpoint));
        Run("LINE -10,2.4 10,2.4");
        Snap(ObjectSnapMode.Intersection, new(3, 2.4));
        Snap(ObjectSnapMode.Intersection, new(-3, 2.4));
    }

    [Fact]
    public void GripsAndPropertiesKeepRadiiIndependentThroughTransforms()
    {
        Run("ELLIPSE 1,2 5 3");
        var entity = Assert.Single(Drawing.Entities);
        _engine.SetSelection([entity.Id]);
        void Drag(int index, CadPoint to)
        {
            var grip = EntityGrip.Handles(entity).ElementAt(index);
            var result = _engine.ApplyGrip(_engine.BeginGrip(grip)!, to);
            Assert.True(result.Success, result.Message);
        }
        Assert.Equal(5, EntityGrip.Handles(entity).Count());
        Drag(3, new(-7, 2));
        Drag(4, new(1, -2));
        Drag(0, new(10, 10));
        Assert.Equal(new CadPoint(18, 10), Shape().Quadrant(0));
        Assert.Equal(4, Shape().RadiusY);
        Run("SET RADIUSX 6");
        Run("SET RADIUSY 2");
        Run("SET ANGLE 90");
        Run("SCALE 2");
        Assert.Equal(12, Shape().RadiusX, 9);
        Assert.Equal(4, Shape().RadiusY, 9);
        Assert.Equal(Math.PI / 2, Shape().Angle, 9);
        Run("STRETCH 11,11 9,9 @5,0");
        Assert.Equal(new CadPoint(15, 10), Shape().Center);
        Assert.Equal(12, Shape().RadiusX, 9);
    }
}
