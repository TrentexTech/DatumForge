using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class LinearDimensionTests
{
    private readonly DrawingDocument _drawing = new() { Layers = [new DrawingLayer()] };
    private readonly DrawingCommandEngine _engine;

    public LinearDimensionTests() => _engine = new DrawingCommandEngine(_drawing);

    [Theory]
    [InlineData("DHO", 80, 20)]
    [InlineData("DVE", 20, 80)]
    [InlineData("DAL", 60, 60)]
    public void ChainPreviewsAndAddsOneSpanPerPoint(string command, double x, double y)
    {
        _engine.ChainDimensions = true;
        Run(command);
        Run("0,0");
        Run("40,40");
        var first = Geometry(Run("10").CreatedEntity!);
        Assert.True(_engine.ContinuingDimension);
        Assert.False(_engine.SubmitPoint(new(40, 40)).Success);
        var target = new CadPoint(x, y);
        Assert.True(_engine.TryPendingDimension(target, out var preview));
        var next = _engine.SubmitPoint(target).CreatedEntity!;
        Assert.Equal(new CadPoint(40, 40), next.Points[0]);
        Assert.Equal(preview, Geometry(next));
        Assert.Equal(first.End.X, preview.Start.X, 8);
        Assert.Equal(first.End.Y, preview.Start.Y, 8);
        Run("");
        Assert.False(_engine.HasPendingInput);
        Run("UNDO");
        Assert.Single(_drawing.Entities);
        Run("DHO 0,0 100,0 5");
        Assert.False(_engine.HasPendingInput);
    }

    private CommandResult Run(string command)
    {
        var result = _engine.Execute(command);
        Assert.True(result.Success, $"{command} — {result.Message}");
        return result;
    }

    private static CadDimension Geometry(DrawingEntity entity)
    {
        Assert.True(DimensionGeometry.TryCreate(entity, out var line));
        return line;
    }

    [Theory]
    [InlineData("DIM 0,0 40,30", 50, 0, 0, 40, 30)]
    [InlineData("DIMALIGNED 0,0 40,30 10", 50, -6, 8, 34, 38)]
    [InlineData("DAL 0,0 40,30 26,7", 50, 6, -8, 46, 22)]
    [InlineData("DIMHORIZONTAL 0,0 40,30 -10", 40, 0, -10, 40, -10)]
    [InlineData("DHO 40,30 0,0 500,45", 40, 40, 45, 0, 45)]
    [InlineData("DIMVERTICAL 0,0 40,30 55,0", 30, 55, 0, 55, 30)]
    [InlineData("DVE 40,30 0,0 -45", 30, -5, 30, -5, 0)]
    public void ProjectsTheMeasuredSpanAndKeepsTheOriginalReferencePoints(string command, double length,
        double x1, double y1, double x2, double y2)
    {
        var entity = Run(command).CreatedEntity!;
        var line = Geometry(entity);
        Assert.Equal(EntityKind.Dimension, entity.Kind);
        Assert.Equal(2, entity.Points.Count);
        Assert.Contains(new CadPoint(0, 0), entity.Points);
        Assert.Contains(new CadPoint(40, 30), entity.Points);
        Assert.Equal(x1, line.Start.X, 9);
        Assert.Equal(y1, line.Start.Y, 9);
        Assert.Equal(x2, line.End.X, 9);
        Assert.Equal(y2, line.End.Y, 9);
        Assert.Equal(length, line.Length, 9);
        Assert.Equal(length.ToString(), Run("MEASURE LENGTH #001").Message);
        Assert.Contains("0 invalid entities", Run("VALIDATE").Message);
    }

    [Theory]
    [InlineData("DAL", "0,0")]
    [InlineData("DHO", "0,30")]
    [InlineData("DVE", "40,0")]
    public void RejectsZeroSpansAndRetriesPlacementWithoutAnExtraEdit(string tool, string invalid)
    {
        Run(tool);
        Run("0,0");
        Assert.False(_engine.Execute(invalid).Success);
        Assert.Null(_engine.DimensionEnd);
        Assert.False(Run("40,30").Completed);
        Assert.False(_engine.Execute("badPoint").Success);
        Assert.Equal(new CadPoint(40, 30), _engine.DimensionEnd);
        Assert.True(_engine.TryPendingDimension(new(65, -20), out var preview));
        Assert.False(_engine.CanUndo);
        Assert.Empty(_drawing.Entities);
        Assert.True(_engine.SubmitPoint(new(65, -20)).Completed);
        Assert.Null(_engine.DimensionEnd);
        Assert.Equal(preview, Geometry(Assert.Single(_drawing.Entities)));
        Run("UNDO");
        Assert.Empty(_drawing.Entities);
        Assert.False(_engine.CanUndo);
        Run("REDO");
        Assert.Equal(preview, Geometry(Assert.Single(_drawing.Entities)));
    }

    [Fact]
    public void SmallOffsetsSurviveLongExtensionLines()
    {
        var horizontal = Geometry(Run("DHO 0,0 40,1000000000 0.01").CreatedEntity!);
        Assert.Equal(0.01, horizontal.Start.Y);
        Assert.Equal(horizontal.Start.Y, horizontal.End.Y);
        var vertical = Geometry(Run("DVE 0,0 1000000000,30 -0.01").CreatedEntity!);
        Assert.Equal(-0.01, vertical.Start.X);
        Assert.Equal(vertical.Start.X, vertical.End.X);
    }

    [Fact]
    public void CancelAndToolSwitchDiscardThePlacement()
    {
        Run("DHO");
        Run("1,2");
        Run("3,4");
        _engine.Cancel();
        Assert.Null(_engine.Anchor);
        Assert.Null(_engine.DimensionEnd);
        Run("1,2");
        Run("3,4");
        Run("DVE");
        Assert.Null(_engine.DimensionEnd);
        Assert.Null(_engine.Anchor);
        Assert.Empty(_drawing.Entities);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void OffsetAndProjectedLengthAreEditableAndUndoable()
    {
        var dim = Run("DVE 4,30 9,0 -10").CreatedEntity!;
        Run("SELECT #001");
        Assert.True(_engine.PreviewProperty("OFFSET", "3*5", out var preview).Success);
        Assert.Equal(19, Geometry(Assert.Single(preview)).Start.X);
        Assert.Equal(-6, Geometry(dim).Start.X);
        Run("SET OFFSET 3*5");
        Assert.Equal(19, Geometry(dim).End.X);
        Run("UNDO");
        Assert.Equal(-6, Geometry(dim).End.X);
        Run("REDO");
        Run("SELECT #001");
        Run("SET LENGTH 40");
        Assert.Equal(new CadPoint(9, -10), dim.Points[1]);
        Assert.Equal(40, Geometry(dim).Length);
        Assert.Contains("Vertical", Run("INSPECT #001").Message);
        Run("SELECT #001");
        Assert.False(_engine.Execute("SET ENDY 30").Success);
        Assert.Equal(40, Geometry(dim).Length);
    }

    [Fact]
    public void ShortAlignedArrowsStopAtOneThirdOfTheSpan()
    {
        _drawing.Units = DrawingUnits.Millimeters;
        var entity = new DrawingEntity
        {
            LayerId = _drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            Points = [new(0, 0), new(1.8, 2.4)]
        };
        _drawing.Entities.Add(entity);
        // Along (0.6, 0.8), the first wing ends 1 mm forward and 0.4 mm to the left.
        Assert.Same(entity, EntityHitTester.HitTest(_drawing, new(.28, 1.04), .01));
        Assert.Null(EntityHitTester.HitTest(_drawing, new(.56, 2.08), .01));
    }

    [Fact]
    public void SelectionFollowsTheExtensionGapShortMarkAndOverhang()
    {
        _drawing.Units = DrawingUnits.Millimeters;
        var entity = Run("DHO 0,0 40,12 0,2").CreatedEntity!;
        foreach (var index in new DrawingSpatialIndex?[] { null, new() })
        {
            void Check(CadPoint point, bool hit)
            {
                Assert.Equal(hit, EntityHitTester.HitTest(_drawing, point, .01, index) == entity);
                var box = CadSelectionBounds.Around(point, .01);
                var selection = EntityRectangleSelector.Select(_drawing, new(box.Left, box.Bottom), new(box.Right, box.Top), true, index);
                Assert.Equal(hit, selection.Contains(entity.Id));
            }
            Check(new(0, .2), false);
            Check(new(0, .5), true);
            Check(new(0, 3.5), true);
            Check(new(0, 3.6), false);
            Check(new(40, 11.5), false);
            Check(new(40, 11), true);
            Check(new(40, .5), true);
            Check(new(2.5, 3), true);
            Check(new(37.5, 1), true);
            Check(new(2, 2.4), false);
            Assert.Empty(EntityRectangleSelector.Select(_drawing, new(-1, 1), new(41, 12), false, index));
            Assert.Equal(entity.Id, Assert.Single(EntityRectangleSelector.Select(_drawing, new(-1, .5), new(41, 11), false, index)));
        }
    }

    [Fact]
    public void HitTestingBoundsSnapsAndSelectionFollowVisibleGeometry()
    {
        var entity = Run("DHO 0,0 40,30 0,-20").CreatedEntity!;
        var index = new DrawingSpatialIndex();
        Assert.Equal(new CadSelectionBounds(0, -20, 40, 30), EntityGeometry.VisibleBounds(_drawing));
        Assert.Same(entity, EntityHitTester.HitTest(_drawing, new(20, -20), .1, index));
        Assert.Same(entity, EntityHitTester.HitTest(_drawing, new(40, 10), .1, index));
        Assert.Null(EntityHitTester.HitTest(_drawing, new(20, 15), .1, index));
        Assert.Empty(EntityRectangleSelector.Select(_drawing, new(-1, -1), new(41, 31), false, index));
        Assert.Empty(EntityRectangleSelector.Select(_drawing, new(19, 14), new(21, 16), true, index));
        Assert.Equal(entity.Id, Assert.Single(EntityRectangleSelector.Select(_drawing, new(19, -21), new(21, -19), true, index)));
        Assert.Equal(new CadPoint(20, -20), ObjectSnapper.FindNearest(_drawing, new(20, -19), 2, ObjectSnapMode.Midpoint, index)!.Point);
        Assert.Null(ObjectSnapper.FindNearest(_drawing, new(20, 15), 2, ObjectSnapMode.Nearest, index));
        Run("SELECT #001");
        Run("SET OFFSET -40");
        Assert.Same(entity, EntityHitTester.HitTest(_drawing, new(20, -40), .1, index));
    }

    [Fact]
    public void TransformsCarryTheAxisAndSignedOffsetWithTheDimension()
    {
        var dim = Run("DHO 0,0 40,30 -10").CreatedEntity!;
        Run("SELECT #001");
        Run("ROTATE 90");
        Assert.Equal(-90, dim.DimensionAxisDegrees!.Value, 9);
        Assert.Equal(10, dim.DimensionOffset);
        Assert.Equal(40, Geometry(dim).Length, 9);
        Assert.Equal(40, Geometry(dim).Start.X, 9);
        Run("UNDO");
        Assert.Equal(0, dim.DimensionAxisDegrees);
        Assert.Equal(-10, dim.DimensionOffset);
        Run("SELECT #001");
        Run("MIRROR 0,0 1,0");
        Assert.Equal(10, Geometry(dim).Start.Y, 9);
        Run("SELECT #001");
        Run("SCALE 2");
        Assert.Equal(20, dim.DimensionOffset, 9);
        Assert.Equal(80, Geometry(dim).Length, 9);
        Run("SELECT #001");
        Run("ROTATE 30");
        Assert.Equal(80, Geometry(dim).Length, 9);
        Run("SELECT #001");
        Run("COPY 10,20");
        Assert.Equal(Geometry(dim).Start.X + 10, Geometry(_drawing.Entities[1]).Start.X, 9);
    }

    [Fact]
    public void ScriptAcceptsNamesAndExpressionsAndRollsBackInvalidDimensions()
    {
        var result = _engine.ExecuteScript("""
            POINT A = 0,0
            POINT B = 40,30
            LET gap = 5
            DHO WidthDim = A B (-2 * gap)
            DVE HeightDim = A B 40+gap,0
            DAL A B 10
            INSPECT WidthDim
            """);
        Assert.True(result.Success, result.Message);
        Assert.Equal(-10, _drawing.Entities[0].DimensionOffset);
        Assert.Equal(45, _drawing.Entities[1].DimensionOffset);
        Assert.Equal(10, _drawing.Entities[2].DimensionOffset);
        Assert.True(_engine.ExecuteScript("DHO 0,0 5,2\nDVE 0,0 1,0").RolledBack);
        Assert.Equal(3, _drawing.Entities.Count);
        Run("UNDO");
        Assert.Empty(_drawing.Entities);
    }

    [Fact]
    public async Task DrawingRoundTripPreservesPlacementAndLegacyAlignedDefaults()
    {
        Run("DIM 0,0 3,4");
        Run("DAL 0,0 3,4 -3");
        Run("DHO 0,0 3,4 7");
        Run("DVE 0,0 3,4 8");
        var directory = Directory.CreateTempSubdirectory("DatumForge.Dimensions.");
        try
        {
            var store = new ProjectStore();
            var path = Path.Combine(directory.FullName, "Dimensions.dfdraw");
            await store.SaveDrawingAsync(path, _drawing);
            var saved = await store.LoadDrawingAsync(path);
            Assert.Equal(_drawing.Entities.Select(Geometry), saved.Entities.Select(Geometry));
            Assert.Null(saved.Entities[0].DimensionAxisDegrees);
            Assert.Equal(0, saved.Entities[0].DimensionOffset);
        }
        finally { directory.Delete(true); }
    }
}
