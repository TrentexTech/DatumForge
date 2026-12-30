using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class RadialDimensionTests
{
    private readonly DrawingDocument _drawing = new() { Layers = [new DrawingLayer()] };
    private readonly DrawingCommandEngine _engine;

    public RadialDimensionTests() => _engine = new DrawingCommandEngine(_drawing);

    private CommandResult Run(string input)
    {
        var result = _engine.Execute(input);
        Assert.True(result.Success, $"{input} — {result.Message}");
        return result;
    }

    private static CadDimension Geometry(DrawingEntity entity)
    {
        Assert.True(DimensionGeometry.TryCreate(entity, out var line));
        return line;
    }

    [Theory]
    [InlineData("DIMRADIUS #001 17,26", DimensionKind.Radius, 2, 6, "R25 in")]
    [InlineData("DRA #001 @3,4", DimensionKind.Radius, 2, 6, "R25 in")]
    [InlineData("DIMDIAMETER #001 32,46", DimensionKind.Diameter, -13, -14, "Ø50 in")]
    [InlineData("DDI #001 5,10", DimensionKind.Diameter, -13, -14, "Ø50 in")]
    public void CircleMeasurementUsesTheCurveRegardlessOfLeaderLength(string command, DimensionKind kind,
        double x, double y, string label)
    {
        var source = Run("CIRCLE 2,6 25").CreatedEntity!;
        var dimension = Run(command).CreatedEntity!;
        Assert.Equal(EntityKind.Dimension, dimension.Kind);
        Assert.Equal(kind, dimension.DimensionKind);
        var line = Geometry(dimension);
        Assert.Equal(new CadPoint(x, y), line.Start);
        Assert.Equal(new CadPoint(17, 26), line.End);
        Assert.Equal(label, DimensionGeometry.Label(line, DrawingUnits.Inches));
        Assert.Equal("25", Run("MEASURE RADIUS #002").Message);
        Assert.Equal("50", Run("MEASURE DIAMETER #002").Message);
        Assert.Equal("50", Run("MEASURE DIAMETER #001").Message);
        Assert.Equal(kind == DimensionKind.Radius ? "25" : "50", Run("MEASURE LENGTH #002").Message);
        Assert.Contains(kind.ToString(), Run("INSPECT #002").Message);
        Assert.Contains("0 invalid entities", Run("VALIDATE").Message);
        Run("UNDO");
        Assert.Same(source, Assert.Single(_drawing.Entities));
        Run("REDO");
        Assert.Equal(line, Geometry(_drawing.Entities[1]));
    }

    [Theory]
    [InlineData("CCW", -12, 9, 0, 5)]
    [InlineData("CCW", 12, -9, 5, 0)]
    [InlineData("CCW", 12, 9, 4, 3)]
    [InlineData("CW", -12, 9, -4, 3)]
    [InlineData("CW", 12, 9, 5, 0)]
    public void RadiusStaysOnTheDrawnArcAndRetainsPlacementDistance(string sense, int x, int y, int endX, int endY)
    {
        Run($"ARC CENTER 0,0 START 5,0 END 0,5 {sense}");
        Run("DRA");
        Assert.False(Run("#001").Completed);
        Assert.True(_engine.TryPendingRadialDimension(new(x, y), out var preview, out var label));
        Assert.Equal(endX, preview.End.X, 9);
        Assert.Equal(endY, preview.End.Y, 9);
        Assert.Equal(15, double.Hypot(label.X, label.Y), 9);
        Assert.Single(_drawing.Entities);
        Assert.True(_engine.SubmitPoint(new(x, y)).Completed);
        Assert.Equal(preview, Geometry(_drawing.Entities[1]));
        Assert.Equal(label, _drawing.Entities[1].Points[1]);
    }

    [Fact]
    public void CurvePickerIgnoresCoveringLinesAndHiddenCurvesAndSupportsLockedSources()
    {
        var circle = Run("CIRCLE 0,0 5").CreatedEntity!;
        Run("LAYER CREATE Notes");
        Run("LINE 5,-10 5,10");
        _drawing.Layers[0].IsLocked = true;
        Run("DDI");
        var index = new DrawingSpatialIndex();
        Assert.Null(_engine.FindDimensionCurve(new(6, 0), .5, index));
        var pick = _engine.FindDimensionCurve(new(6, 0), 2, index);
        Assert.Same(circle, pick!.Value.Source);
        Assert.True(_engine.SubmitDimensionCurve(circle).Success);
        Assert.False(_engine.SubmitPoint(new(0, 0)).Success);
        _drawing.Layers[0].IsVisible = false;
        Assert.False(_engine.SubmitPoint(new(10, 0)).Success);
        _engine.Cancel();
        Assert.Null(_engine.Anchor);
        Assert.Null(_engine.FindDimensionCurve(new(5, 0), 1, index));
        Assert.False(_engine.Execute("DRA #001 10,0").Success);
        _drawing.Layers[0].IsVisible = true;
        Assert.False(Run("5,0").Completed);
        var dimension = Run("10,0").CreatedEntity!;
        Assert.Equal(_drawing.Layers[1].Id, dimension.LayerId);
        Assert.Equal(5, circle.Radius);
    }

    [Fact]
    public void PreselectionAndExplicitReferencesSupportAutomaticOrManualPlacement()
    {
        Run("CIRCLE 10,20 7");
        Run("SELECT #001");
        Run("DRA");
        Assert.Equal(new CadPoint(10, 20), _engine.Anchor);
        var automatic = Run("").CreatedEntity!;
        Assert.Equal(7, Geometry(automatic).Length);
        Assert.Null(_engine.Anchor);
        Run("SELECT #001");
        var placed = Run("DDI @10<90").CreatedEntity!;
        Assert.Equal(new CadPoint(10, 30), placed.Points[1]);
        Assert.Equal(14, Geometry(placed).Length);
        Assert.Equal(7, Geometry(Run("DRA #001").CreatedEntity!).Length);
    }

    [Theory]
    [InlineData("DRA #001 1,1")]
    [InlineData("DDI #002 2,2")]
    [InlineData("DRA #003 0,0")]
    [InlineData("DDI #003 5,4 1,1")]
    [InlineData("DIMRADIUS Missing 3,4")]
    [InlineData("DDI #999")]
    public void InvalidCommandsLeaveHistoryAndObjectsAlone(string command)
    {
        Assert.True(_engine.ExecuteScript("LINE 0,0 1,1\nARC START -5,0 MID 0,5 END 5,0\nCIRCLE 0,0 3").Success);
        Assert.False(_engine.Execute(command).Success);
        Assert.Equal(3, _drawing.Entities.Count);
        Run("UNDO");
        Assert.Empty(_drawing.Entities);
    }

    [Fact]
    public void NamedCurveAndPlacementExpressionsParticipateInAtomicScripts()
    {
        var result = _engine.ExecuteScript("""
            CIRCLE Bore = 20,0 5
            POINT Label = OFFSET(CENTER(Bore),10,10)
            DIMRADIUS Note = Bore Label
            DDI Width = Bore 10,-10
            INSPECT Width
            """);
        Assert.True(result.Success, result.Message);
        Assert.Equal(new CadPoint(30, 10), _drawing.Entities[1].Points[1]);
        Assert.Contains("Diameter", result.Report);
        Assert.True(_engine.ExecuteScript("DDI #001 25,5\nDRA #002 20,0").RolledBack);
        Assert.Equal(3, _drawing.Entities.Count);
        Run("UNDO");
        Assert.Empty(_drawing.Entities);
    }

    [Fact]
    public void EditsTransformsAndUndoKeepTheAnnotationIndependent()
    {
        var circle = Run("CIRCLE 0,0 5").CreatedEntity!;
        var dimension = Run("DDI #001 10,0").CreatedEntity!;
        Run("SELECT #002");
        Assert.False(_engine.Execute("SET OFFSET 3").Success);
        Assert.False(_engine.Execute("SET LABELX 0").Success);
        Assert.True(_engine.PreviewProperty("DIAMETER", "3*4", out var preview).Success);
        Assert.Equal(12, Geometry(Assert.Single(preview)).Length);
        Assert.Equal(10, Geometry(dimension).Length);
        Run("SET DIAMETER 12");
        Run("SET ANGLE 90");
        Assert.Equal(new CadPoint(0, 10), dimension.Points[1]);
        Assert.Equal(new CadPoint(0, -6), Geometry(dimension).Start);
        Run("SET CENTERX 1");
        Assert.Equal(new CadPoint(1, 10), dimension.Points[1]);
        Run("SCALE 2");
        Assert.Equal(24, Geometry(dimension).Length, 9);
        Run("UNDO");
        Assert.Equal(12, Geometry(dimension).Length, 9);
        Run("SELECT #002");
        Run("MIRROR 0,0 1,0");
        Assert.Equal(new CadPoint(1, -6), Geometry(dimension).End);
        Assert.Equal(5, circle.Radius);
        Run("SELECT #001");
        Run("SET RADIUS 9");
        Assert.Equal(12, Geometry(dimension).Length);
    }

    [Fact]
    public void VerticalLeaderExtensionTracksUnitsAndWindowSelection()
    {
        _drawing.Units = DrawingUnits.Meters;
        var leader = Run("LEADER 0,0 0,10 Note").CreatedEntity!;
        var index = new DrawingSpatialIndex();
        Assert.Null(EntityHitTester.HitTest(_drawing, new(1, 10), .01, index));
        _drawing.Units = DrawingUnits.Millimeters;
        Assert.Same(leader, EntityHitTester.HitTest(_drawing, new(3, 10), .01, index));
        Assert.Null(EntityHitTester.HitTest(_drawing, new(3.1, 10), .01, index));
        Assert.Null(EntityHitTester.HitTest(_drawing, new(-1, 10), .01, index));
        Assert.Equal(leader.Id, Assert.Single(EntityRectangleSelector.Select(_drawing, new(1, 9), new(2, 11), true, index)));
        Assert.Empty(EntityRectangleSelector.Select(_drawing, new(-2, -1), new(2, 11), false, index));
        Assert.Equal(leader.Id, Assert.Single(EntityRectangleSelector.Select(_drawing, new(-2, -1), new(3, 11), false, index)));
    }

    [Theory]
    [InlineData(DimensionKind.Radius)]
    [InlineData(DimensionKind.Diameter)]
    public void OnlyRadialLabelsOnOrOutsideTheRimHaveAnExtension(DimensionKind kind)
    {
        _drawing.Units = DrawingUnits.Millimeters;
        var entity = new DrawingEntity
        {
            LayerId = _drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            DimensionKind = kind,
            Radius = 10,
            Points = [new(0, 0), new(0, 5)]
        };
        _drawing.Entities.Add(entity);
        Assert.Null(EntityHitTester.HitTest(_drawing, new(2, 5), .01));
        entity.Points[1] = new(0, 10);
        Assert.Same(entity, EntityHitTester.HitTest(_drawing, new(2, 10), .01));
        entity.Points[1] = new(0, 15);
        Assert.Same(entity, EntityHitTester.HitTest(_drawing, new(0, 13), .01));
        Assert.Same(entity, EntityHitTester.HitTest(_drawing, new(2, 15), .01));
    }

    [Theory]
    [InlineData("LEADER 0,0 10,0 Note", 0, 1)]
    [InlineData("DRA #001 20,0", 10, 1)]
    [InlineData("DDI #001 20,0", 10, -1)]
    [InlineData("DDI #001 20,0", -10, 1)]
    public void PickingDistinguishesOpenAndFilledLeaderArrows(string command, double tip, int direction)
    {
        _drawing.Units = DrawingUnits.Millimeters;
        Run("CIRCLE 0,0 10");
        var leader = Run(command).CreatedEntity!;
        var index = new DrawingSpatialIndex();
        DrawingEntity? Pick(double x, double y) => EntityHitTester.HitTest(_drawing, new(tip + direction * x, y), .01, index);
        Assert.Same(leader, Pick(2.5, 1));
        Assert.Null(Pick(2, .4));
        _drawing.DimensionStyle = DimensionStyle.Technical;
        Assert.Same(leader, Pick(2, .4));
        Assert.Null(Pick(2.6, .4));
    }

    [Fact]
    public void IndexHitTestsAndSnapsIncludeFarRimAndLeader()
    {
        Run("CIRCLE 0,0 10");
        var dimension = Run("DDI #001 20,0").CreatedEntity!;
        Run("SELECT #001");
        Run("ERASE");
        var index = new DrawingSpatialIndex();
        Assert.Equal(new CadSelectionBounds(-10, 0, 20, 0), EntityGeometry.VisibleBounds(_drawing));
        Assert.Same(dimension, EntityHitTester.HitTest(_drawing, new(-8, 0), .1, index));
        Assert.Same(dimension, EntityHitTester.HitTest(_drawing, new(18, 0), .1, index));
        Assert.Equal(new CadPoint(-10, 0), ObjectSnapper.FindNearest(_drawing, new(-10, 0), .1, ObjectSnapMode.Endpoint, index)!.Point);
        Assert.Equal(dimension.Id, Assert.Single(EntityRectangleSelector.Select(_drawing, new(-9, -1), new(-8, 1), true, index)));
        Assert.Empty(EntityRectangleSelector.Select(_drawing, new(0, -1), new(21, 1), false, index));
    }

    [Fact]
    public async Task DrawingRoundTripKeepsBothDimensionKindsAndPlacement()
    {
        Run("CIRCLE 0,0 7");
        Run("DRA #001 20,0");
        Run("DDI #001 0,-12");
        Run("DHO 0,0 4,5 8");
        var directory = Directory.CreateTempSubdirectory("DatumForge.Radial.");
        try
        {
            var store = new ProjectStore();
            var path = Path.Combine(directory.FullName, "Radial.dfdraw");
            await store.SaveDrawingAsync(path, _drawing);
            var saved = await store.LoadDrawingAsync(path);
            Assert.Equal(_drawing.Entities.Skip(1).Select(Geometry), saved.Entities.Skip(1).Select(Geometry));
            Assert.Equal(new CadPoint(20, 0), saved.Entities[1].Points[1]);
            Assert.Equal(new CadPoint(0, -12), saved.Entities[2].Points[1]);
        }
        finally { directory.Delete(true); }
    }
}
