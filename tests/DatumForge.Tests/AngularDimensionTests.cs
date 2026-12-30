using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class AngularDimensionTests
{
    private readonly DrawingDocument _drawing = new() { Layers = [new DrawingLayer()] };
    private readonly DrawingCommandEngine _engine;

    public AngularDimensionTests() => _engine = new DrawingCommandEngine(_drawing);

    private CommandResult Run(string input)
    {
        var result = _engine.Execute(input);
        Assert.True(result.Success, $"{input} — {result.Message}");
        return result;
    }

    private static CadDimension Geometry(DrawingEntity entity)
    {
        Assert.Equal(DimensionKind.Angular, entity.DimensionKind);
        Assert.True(DimensionGeometry.TryCreate(entity, out var dimension));
        Assert.NotNull(dimension.AngleArc);
        return dimension;
    }

    [Theory]
    [InlineData("20,10", "45")]
    [InlineData("-10,20", "135")]
    [InlineData("-20,-10", "45")]
    [InlineData("10,-20", "135")]
    public void PlacementChoosesSectorEvenWhenTheSegmentsDoNotTouch(string pick, string degrees)
    {
        Run("LINE 40,0 30,0");
        Run("LINE 30,30 60,60");
        var dimension = Run($"DIMANGULAR #001 #002 {pick}").CreatedEntity!;
        var angle = Geometry(dimension);
        Assert.Equal(new CadPoint(0, 0), angle.AngleArc!.Value.Center);
        Assert.Equal(Math.Sqrt(500), dimension.Radius, 9);
        Assert.Equal(degrees + "°", DimensionGeometry.Label(angle, DrawingUnits.Inches));
        Assert.Equal(degrees, Run("MEASURE ANGLE #003").Message);
        Assert.Contains(degrees + "°", Run("INSPECT #003").Message);
        Assert.Contains("0 invalid entities", Run("VALIDATE").Message);
        Assert.False(_engine.Execute("MEASURE DIAMETER #003").Success);
        Run("UNDO");
        Assert.Equal(2, _drawing.Entities.Count);
        Run("REDO");
        Assert.Equal(angle, Geometry(_drawing.Entities[2]));
    }

    [Theory]
    [InlineData("DAN 10,0 0,0 0,10 3,4", "90°", 5)]
    [InlineData("DAN3 0,10 0,0 10,0 3,4", "90°", 5)]
    [InlineData("DIMANGULAR3P 10,0 0,0 0,10 -3,-4", "270°", 5)]
    [InlineData("DAN3 0,10 0,0 10,0 @-3,-4", "270°", 5)]
    [InlineData("DAN3 10,0 0,0 -10,0 0,-12", "180°", 12)]
    [InlineData("DAN 10,0 0,0 0,-10", "90°", 6)]
    [InlineData("DAN3 10,0 0,0 0,-10 2*4", "90°", 8)]
    public void ThreePointsSupportClockwiseReflexStraightAndAutomaticPlacement(string command, string label, int radius)
    {
        var angle = Geometry(Run(command).CreatedEntity!);
        Assert.Equal(label, DimensionGeometry.Label(angle, DrawingUnits.Meters));
        Assert.Equal(radius, angle.AngleArc!.Value.Radius, 9);
        Assert.Equal(radius.ToString(), Run("MEASURE RADIUS #001").Message);
        if (label == "180°") Assert.Equal(-12, angle.Midpoint.Y, 9);
    }

    [Fact]
    public void InteractivePointEntryCanRetryAndTypeRadiusInThePreviewedSector()
    {
        Run("DAN3");
        Run("10,0");
        Assert.False(_engine.Execute("10,0").Success);
        Run("@-10,0");
        Assert.False(_engine.Execute("5,0").Success);
        Run("0,10");
        Assert.True(_engine.PlacingAngle);
        Assert.False(_engine.Execute("0,0").Success);
        Assert.False(_engine.Execute("-5").Success);
        Assert.True(_engine.TryPendingDimension(new(-3, -4), out var preview));
        Assert.Empty(_drawing.Entities);
        var context = new MeasurementContext(new(-10, -10));
        var target = _engine.ResolveMeasurement("5", context, out var error);
        Assert.Null(error);
        Assert.Equal(preview.Midpoint, target!.Value.Point);
        Assert.Equal(preview, Geometry(_engine.Execute("5", context).CreatedEntity!));
        Assert.False(_engine.PlacingAngle);
        Assert.Null(_engine.Anchor);
    }

    [Fact]
    public void LinePickingFiltersHiddenAndAlreadyPickedObjectsAndChecksSourcesOnCommit()
    {
        var first = Run("LINE 0,0 30,0").CreatedEntity!;
        var second = Run("LINE 0,0 0,30").CreatedEntity!;
        Run("LAYER CREATE Notes");
        Run("CIRCLE 10,10 10");
        _drawing.Layers[0].IsLocked = true;
        Run("DAN");
        var index = new DrawingSpatialIndex();
        Assert.Null(_engine.FindDimensionLine(new(10, -2), 1, index));
        Assert.Same(first, _engine.FindDimensionLine(new(10, 0), 1, index)!.Value.Source);
        Assert.True(_engine.SubmitAngleLine(first).Success);
        Assert.Null(_engine.FindDimensionLine(new(10, 0), 1, index));
        Assert.False(_engine.SubmitAngleLine(first).Success);
        Assert.True(_engine.SubmitAngleLine(second).Success);
        _drawing.Layers[0].IsVisible = false;
        Assert.False(_engine.SubmitPoint(new(3, 4)).Success);
        _engine.Cancel();
        Assert.Null(_engine.FirstAngleLine);
        Assert.Null(_engine.FindDimensionLine(new(10, 0), 1, index));
        Assert.False(_engine.Execute("DAN #001 #002").Success);
        _drawing.Layers[0].IsVisible = true;
        Run("#001");
        Run("#002");
        Assert.Equal(_drawing.Layers[1].Id, Run("").CreatedEntity!.LayerId);
    }

    [Fact]
    public void PreselectionSupportsOneOrTwoLinesAndRelativePlacementFromTheVertex()
    {
        Run("LINE 10,10 50,10");
        Run("LINE 10,10 40,40");
        Run("SELECT #001");
        Run("DAN");
        Assert.True(_engine.PickingAngleLine);
        Run("#002");
        Assert.Equal(new CadPoint(10, 10), _engine.Anchor);
        var dimension = Run("@-3,4").CreatedEntity!;
        Assert.Equal(5, dimension.Radius, 9);
        Assert.Equal("135", Run("MEASURE ANGLE #003").Message);
        _engine.SetSelection(_drawing.Entities.Take(2).Select(e => e.Id));
        Assert.Equal(12, Run("DAN 12").CreatedEntity!.Radius);
        _engine.SetSelection(_drawing.Entities.Take(2).Select(e => e.Id));
        Run("DAN");
        Assert.True(_engine.PlacingAngle);
        Assert.Equal(24, Run("").CreatedEntity!.Radius, 9);
    }

    [Theory]
    [InlineData("DAN #001 #002")]
    [InlineData("DAN #001 #001")]
    [InlineData("DAN #001 #003 0,0")]
    [InlineData("DAN #003 #001 5 6")]
    [InlineData("DAN #001 #004")]
    [InlineData("DAN #001")]
    [InlineData("DAN3 0,0 0,0 1,1")]
    [InlineData("DAN3 1,0 0,0 2,0")]
    [InlineData("DAN3 1,0 0,0 0,1 -1")]
    [InlineData("DAN3 1,0 0,0 0,1 5 10")]
    public void InvalidCommandsLeaveHistoryAndObjectsAlone(string command)
    {
        Assert.True(_engine.ExecuteScript("LINE 0,0 1,0\nLINE 0,1 1,1\nLINE 0,0 0,1\nCIRCLE 0,0 3").Success);
        Assert.False(_engine.Execute(command).Success);
        Assert.Equal(4, _drawing.Entities.Count);
        Run("UNDO");
        Assert.Empty(_drawing.Entities);
    }

    [Fact]
    public void NamedSourcesAndPlacementExpressionsParticipateInAtomicScripts()
    {
        var script = _engine.ExecuteScript("""
            LINE BaseEdge = 0,0 40,0
            LINE Slope = 0,0 30,30
            POINT Corner = (0,0)
            DAN Note = BaseEdge Slope OFFSET(Corner,10,5)
            DAN3 Reflex = 10,0 Corner 0,10 -3,-4
            INSPECT Note
            MEASURE ANGLE Reflex
            """);
        Assert.True(script.Success, script.Message);
        Assert.Contains("45°", script.Report);
        Assert.Contains("270", script.Report);
        Assert.True(_engine.ExecuteScript("DAN #001 #002\nDAN #001 #001").RolledBack);
        Assert.Equal(4, _drawing.Entities.Count);
        Run("UNDO");
        Assert.Empty(_drawing.Entities);
    }

    [Fact]
    public void LinkedAnglesKeepThePickedSectorAndFollowTheIntersection()
    {
        Run("LINE 0,0 20,0");
        Run("LINE 0,0 10,10");
        var angle = Run("DAN #001 #002 -3,4").CreatedEntity!;
        Assert.NotNull(angle.Attachment);
        Run("SELECT #002");
        Run("SET ENDX 0");
        Assert.Equal("90", Run("MEASURE ANGLE #003").Message);
        Run("UNDO");
        Assert.Equal("135", Run("MEASURE ANGLE #003").Message);
        Run("SELECT #002");
        Run("MOVE 0,0 5,0");
        Assert.Equal(new CadPoint(5, 0), angle.Points[1]);
        Assert.Equal(5, angle.Radius);
        Run("SELECT LAST");
        Run("DRAFT UNLINK");
        Assert.Null(angle.Attachment);
        Run("SELECT ALL");
        Run("DRAFT LINK");
        Run("MIRROR 0,0 1,0");
        Assert.NotNull(angle.Attachment);
        Assert.Equal("135", Run("MEASURE ANGLE #003").Message);
    }

    [Fact]
    public void EditingAndMirroringPreserveTheSweepAndLeaveSourcesAlone()
    {
        var source = Run("LINE 0,0 20,0").CreatedEntity!;
        Run("LINE 0,0 0,20");
        var dimension = Run("DAN #001 #002 3,4").CreatedEntity!;
        Run("SELECT #003");
        Assert.False(_engine.Execute("SET ANGLE 360").Success);
        Assert.False(_engine.Execute("SET RADIUS 0").Success);
        Run("SET ANGLE 270");
        Run("SET RADIUS 12");
        Run("SET VERTEXX 4");
        Run("SET STARTANGLE 90");
        var arc = Geometry(dimension).AngleArc!.Value;
        Assert.Equal(new CadPoint(4, 0), arc.Center);
        Assert.Equal(Math.PI / 2, arc.StartAngle, 9);
        Run("MIRROR 0,0 1,0");
        Assert.Equal("270", Run("MEASURE ANGLE #003").Message);
        Assert.Equal(-arc.PointAt(.5).Y, Geometry(dimension).Midpoint.Y, 9);
        Run("SELECT #003");
        Run("SCALE 2");
        Assert.Equal(24, dimension.Radius, 9);
        Assert.Equal("270", Run("MEASURE ANGLE #003").Message);
        Run("UNDO");
        Assert.Equal(12, dimension.Radius, 9);
        Assert.Equal(new CadPoint(20, 0), source.Points[1]);
    }

    [Fact]
    public void ShortTangentArrowsStopAtOneThirdOfTheArcLength()
    {
        _drawing.Units = DrawingUnits.Millimeters;
        var radius = 6 / Math.PI; // A quarter circle with a 3 mm arc.
        var entity = new DrawingEntity
        {
            LayerId = _drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            DimensionKind = DimensionKind.Angular,
            Points = [new(1, 0), new(0, 0), new(0, 1)],
            Radius = radius
        };
        _drawing.Entities.Add(entity);
        Assert.Same(entity, EntityHitTester.HitTest(_drawing, new(radius + .4, 1), .01));
        Assert.Null(EntityHitTester.HitTest(_drawing, new(radius + .8, 2), .01));
    }

    [Fact]
    public void SelectionIncludesExtendedArmsAndTangentArrowsWithoutAddingAChord()
    {
        _drawing.Units = DrawingUnits.Millimeters;
        var entity = Run("DAN3 15,0 0,0 0,5 6,8").CreatedEntity!;
        var index = new DrawingSpatialIndex();
        DrawingEntity? Pick(double x, double y) => EntityHitTester.HitTest(_drawing, new(x, y), .01, index);
        Assert.Same(entity, Pick(16.5, 0));
        Assert.Same(entity, Pick(0, 11.5));
        Assert.Null(Pick(16.6, 0));
        Assert.Null(Pick(0, 11.6));
        Assert.Same(entity, Pick(11, 2.5));
        Assert.Same(entity, Pick(2.5, 11));
        Assert.Same(entity, Pick(6, 8));
        Assert.Null(Pick(5, 5));
        Assert.Null(Pick(10.4, 2));
        Assert.Empty(EntityRectangleSelector.Select(_drawing, new(-1, -1), new(16, 12), false, index));
        Assert.Equal(entity.Id, Assert.Single(EntityRectangleSelector.Select(_drawing, new(-1, -1), new(17, 12), false, index)));
        Assert.Equal(entity.Id, Assert.Single(EntityRectangleSelector.Select(_drawing, new(-1, 11), new(1, 12), true, index)));
        _drawing.DimensionStyle = DimensionStyle.Technical;
        Assert.Same(entity, Pick(10.4, 2));
        Assert.Equal(entity.Id, Assert.Single(EntityRectangleSelector.Select(_drawing, new(10.3, 2), new(10.5, 2.1), true, index)));
    }

    [Fact]
    public void IndexedHitTestsSelectionAndSnapsIncludeTheArcAndExcludeItsChord()
    {
        var entity = Run("DAN3 1,0 0,0 0,1 -6,-8").CreatedEntity!;
        var index = new DrawingSpatialIndex();
        var midpoint = Geometry(entity).Midpoint;
        var bounds = EntityGeometry.VisibleBounds(_drawing)!.Value;
        Assert.Equal(-10, bounds.Left, 9);
        Assert.Equal(-10, bounds.Bottom, 9);
        Assert.Same(entity, EntityHitTester.HitTest(_drawing, new(-10, 0), .1, index));
        Assert.Null(EntityHitTester.HitTest(_drawing, new(5, 5), .1, index));
        Assert.Equal(entity.Id, Assert.Single(EntityRectangleSelector.Select(_drawing, new(-11, -1), new(-9, 1), true, index)));
        Assert.Empty(EntityRectangleSelector.Select(_drawing, new(-1, -1), new(11, 11), false, index));
        Assert.Equal(midpoint, ObjectSnapper.FindNearest(_drawing, midpoint, .1, ObjectSnapMode.Midpoint, index)!.Point);
        Assert.Equal(-10, ObjectSnapper.FindNearest(_drawing, new(-10, 0), .1, ObjectSnapMode.Nearest, index)!.Point.X, 9);
        Run("LINE -15,-8 15,-8");
        Assert.Equal(-6, ObjectSnapper.FindNearest(_drawing, new(-6, -8), .1, ObjectSnapMode.Intersection, index)!.Point.X, 9);
    }

    [Fact]
    public async Task DrawingRoundTripUpgradesVersionSixAndKeepsTheReflexAngle()
    {
        var directory = Directory.CreateTempSubdirectory("DatumForge.Angular.");
        try
        {
            var store = new ProjectStore();
            var path = Path.Combine(directory.FullName, "Angular.dfdraw");
            await File.WriteAllTextAsync(path, """
                {
                  "formatVersion": 6,
                  "layers": [{"id":"00000000-0000-0000-0000-000000000001","name":"Notes"}],
                  "entities": [{
                    "kind":"dimension", "dimensionKind":"diameter", "radius":2,
                    "layerId":"00000000-0000-0000-0000-000000000001",
                    "points":[{"x":5,"y":0},{"x":20,"y":0}]
                  }]
                }
                """);
            var legacy = await store.LoadDrawingAsync(path);
            _engine.SetDrawing(legacy);
            Assert.Equal("4", Run("MEASURE DIAMETER #001").Message);
            var angle = Geometry(Run("DAN3 10,0 0,0 0,10 -3,-4").CreatedEntity!);
            await store.SaveDrawingAsync(path, legacy);
            var saved = await store.LoadDrawingAsync(path);
            Assert.Equal(DrawingDocument.CurrentFormatVersion, saved.FormatVersion);
            Assert.Equal(DimensionKind.Diameter, saved.Entities[0].DimensionKind);
            Assert.True(DimensionGeometry.TryCreate(saved.Entities[0], out var diameter));
            Assert.Equal("Ø4 mm", DimensionGeometry.Label(diameter, saved.Units));
            Assert.Equal(angle, Geometry(saved.Entities[1]));
        }
        finally { directory.Delete(true); }
    }
}
