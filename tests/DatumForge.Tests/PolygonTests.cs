using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;

namespace DatumForge.Tests;

public sealed class PolygonTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;

    private void Run(string command)
    {
        var result = _engine.Execute(command);
        Assert.True(result.Success, result.Message);
    }

    private DrawingEntity CheckRegular(int sides)
    {
        var entity = Assert.Single(Drawing.Entities);
        Assert.Equal(EntityKind.Polyline, entity.Kind);
        Assert.Equal(Drawing.Layers[0].Id, entity.LayerId);
        Assert.Equal(sides + 1, entity.Points.Count);
        Assert.Equal(entity.Points[0], entity.Points[^1]);
        Assert.Equal(sides, EntityGrip.Handles(entity).Count());
        Run("CHECK CLOSED #001");
        Run("CHECK EQUAL_LENGTH #001");
        Run($"CHECK ANGLES #001 (180 - 360 / {sides})");
        return entity;
    }

    [Fact]
    public void InscribedVerticesUseTheGivenRadiusAndFirstAngle()
    {
        Run("POLYGON 6 10,20 12 30");
        var hexagon = CheckRegular(6);
        Assert.Equal(10 + 6 * Math.Sqrt(3), hexagon.Points[0].X, 9);
        Assert.Equal(26, hexagon.Points[0].Y, 9);
        Assert.All(hexagon.Points, p => Assert.Equal(12, EntityGeometry.Distance(new(10, 20), p), 9));
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
        Run("REDO");
        Assert.Equal(hexagon.Id, CheckRegular(6).Id);
        Run("SELECT ALL");
        Run("EXPLODE");
        Assert.Equal(6, Drawing.Entities.Count);
        Assert.All(Drawing.Entities, e => Assert.Equal(EntityKind.Line, e.Kind));
        Run("UNDO");
        CheckRegular(6);
    }

    [Fact]
    public void CircumscribedSidesTouchTheReferenceCircle()
    {
        Run("POL 5 CIRCUMSCRIBED 1,2 @3,4");
        var points = CheckRegular(5).Points;
        Assert.Equal(4, (points[0].X + points[1].X) / 2, 9);
        Assert.Equal(6, (points[0].Y + points[1].Y) / 2, 9);
        for (var i = 0; i < 5; i++)
        {
            var midpoint = new CadPoint((points[i].X + points[i + 1].X) / 2, (points[i].Y + points[i + 1].Y) / 2);
            Assert.Equal(5, EntityGeometry.Distance(new(1, 2), midpoint), 9);
        }
    }

    [Fact]
    public void DirectedEdgeKeepsTheExactPicksAndBuildsOnTheLeft()
    {
        Run("POL 4 EDGE 2,3 5,7");
        var square = CheckRegular(4);
        Assert.Equal(new CadPoint(2, 3), square.Points[0]);
        Assert.Equal(new CadPoint(5, 7), square.Points[1]);
        Assert.True(EntityGeometry.Distance(new(1, 10), square.Points[2]) < 1e-10);
        Assert.Equal(25, EntityProperties.Measurements(square).Single(m => m.IsArea).Value, 9);
        var svg = SvgDrawingExporter.Create(Drawing).ToString();
        Assert.Contains("<polygon", svg);
        var copy = Assert.Single(SvgDrawingImporter.Parse(svg).Drawing.Entities);
        Assert.Equal(EntityKind.Polyline, copy.Kind);
        Assert.Equal(square.Points.Count, copy.Points.Count);
        for (var i = 0; i < copy.Points.Count; i++)
            Assert.True(EntityGeometry.Distance(square.Points[i], copy.Points[i]) < 1e-8);
    }

    [Fact]
    public void NamedScriptSupportsExpressionsAndRollsBackOnInvalidConstruction()
    {
        var result = _engine.ExecuteScript("""
            LET n = 3
            POINT Origin = (10,20)
            CIRCLE Rim = Origin 20
            POLYGON Frame = (n + 2) INSCRIBED Origin 10*2 90°
            CHECK ON_CIRCLE Frame Rim
            CHECK ANGLES Frame 108
            """);
        Assert.True(result.Success, result.Message);
        Assert.Equal(new CadPoint(10, 40), Drawing.Entities[1].Points[0]);
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
        var invalid = _engine.ExecuteScript("POL 3 EDGE 0,0 1,0\nPOL 1 0,0 3");
        Assert.False(invalid.Success);
        Assert.True(invalid.RolledBack);
        Assert.Empty(Drawing.Entities);
        Run("REDO");
        Assert.Equal(2, Drawing.Entities.Count);
    }

    [Fact]
    public void MaximumSideCountAndLayerProtectionApplyToTheWholePolygon()
    {
        Drawing.Layers[0].IsLocked = true;
        Assert.False(_engine.Execute("POL 1024 0,0 100").Success);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
        Drawing.Layers[0].IsLocked = false;
        Run("POL 1024 0,0 100");
        var entity = Assert.Single(Drawing.Entities);
        Assert.Equal(1025, entity.Points.Count);
        Assert.Equal(new CadPoint(100, 0), entity.Points[0]);
        Assert.Equal(new CadPoint(0, 100), entity.Points[256]);
        Assert.Equal(entity.Points[0], entity.Points[^1]);
        Assert.Null(EntityGeometry.ValidationProblem(entity));
    }

    [Fact]
    public void InteractiveChangesKeepCompatibleAnchorsAndDiscardStalePicks()
    {
        Run("POL");
        Assert.Equal(new RegularPolygon(6), _engine.Polygon);
        Assert.False(_engine.SubmitPoint(new(1, 1)).Completed);
        _engine.ConfigurePolygon(new(5, PolygonMode.Circumscribed));
        Assert.Equal(new CadPoint(1, 1), _engine.Anchor);
        Assert.False(_engine.SubmitPoint(new(1, 1)).Success);
        _engine.ConfigurePolygon(new(3, PolygonMode.Edge));
        Assert.Null(_engine.Anchor);
        Run("2,2");
        _engine.ConfigurePolygon(new(0, PolygonMode.Edge));
        Assert.False(_engine.SubmitPoint(new(5, 6)).Success);
        Assert.Empty(Drawing.Entities);
        _engine.ConfigurePolygon(new(3, PolygonMode.Edge));
        Assert.Null(_engine.Polygon.Build(new(2, 2), new(5, 6), out var preview));
        Assert.True(_engine.SubmitPoint(new(5, 6)).Completed);
        Assert.Equal(preview, CheckRegular(3).Points);
        Assert.Null(_engine.Anchor);
    }

    [Theory]
    [InlineData("POL 2 0,0 5")]
    [InlineData("POL 3.5 0,0 5")]
    [InlineData("POL 1025 0,0 5")]
    [InlineData("POL 4 EDGE 5,6 5,6")]
    [InlineData("POL 5 1,1 -4")]
    [InlineData("POL 5 0,0 0")]
    [InlineData("POL 6 CIRCUMSCRIBED 1,1")]
    [InlineData("POL 6 0,0 4 30 extra")]
    [InlineData("POL 4 1e20,1e20 1")]
    public void InvalidCommandsLeaveNoGeometryOrHistory(string input)
    {
        Assert.False(_engine.Execute(input).Success);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
    }
}
