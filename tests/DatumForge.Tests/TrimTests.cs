using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class TrimTests
{
    private static DrawingCommandEngine Create(string input)
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript(input + "\nSELECT #001");
        Assert.True(result.Success, result.Message);
        return engine;
    }

    private const string Crossings = "LINE 0,0 20,0\nLINE 15,-2 15,2\nLINE 5,-2 5,2";

    [Theory]
    [InlineData("TRIM 1,0", 5, 20)]
    [InlineData("TR 19,0", 0, 15)]
    [InlineData("TRIM 1,0 BY #002", 15, 20)]
    [InlineData("TRIM 19,0 BY #003", 0, 5)]
    public void EndsStopAtTheNearestPermittedCutter(string command, double start, double end)
    {
        var engine = Create(Crossings);
        var entities = engine.Drawing!.Entities;
        var id = entities[0].Id;
        var result = engine.Execute(command);
        Assert.True(result.Success, result.Message);
        Assert.Equal(3, entities.Count);
        Assert.Equal(id, entities[0].Id);
        Assert.Equal([new CadPoint(start, 0), new(end, 0)], entities[0].Points);
        Assert.Equal(end - start, entities[0].Radius);
        Assert.Empty(engine.Selection);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Contains("Trim Line", engine.Execute("UNDO").Message);
        Assert.Equal([new CadPoint(0, 0), new(20, 0)], entities[0].Points);
        engine.Execute("REDO");
        Assert.Equal([new CadPoint(start, 0), new(end, 0)], entities[0].Points);
    }

    [Fact]
    public void InteriorPreviewAndCommitKeepBothSidesAndStableIds()
    {
        var engine = Create("LINE 0,0 20,0\nLAYER CREATE Other\nCIRCLE 10,0 5");
        var entities = engine.Drawing!.Entities;
        var original = entities[0].Clone();
        var cutter = entities[1];
        Assert.True(engine.Execute("TRIM").Success);
        var preview = engine.PreviewTrim(new(9, 0), out var error);
        Assert.True(preview is not null, error);
        Assert.Equal([new CadPoint(5, 0), new(15, 0)], preview.Removed.Points);
        Assert.Equal(original.Points, entities[0].Points);
        Assert.False(engine.SubmitPoint(new(5, 0)).Success);
        Assert.False(engine.SubmitPoint(new(10, 2)).Success);
        Assert.Equal(DrawingCommand.Trim, engine.Tool);
        Assert.True(engine.SubmitPoint(new(9, 0)).Success);
        Assert.Equal(3, entities.Count);
        Assert.Equal(original.Id, entities[0].Id);
        Assert.Equal(original.LayerId, entities[1].LayerId);
        Assert.Equal(preview.First.Points, entities[0].Points);
        Assert.Equal(preview.Second!.Points, entities[1].Points);
        Assert.Same(cutter, entities[2]);
        var secondId = entities[1].Id;
        Assert.NotEqual(original.Id, secondId);
        engine.Execute("UNDO");
        Assert.Equal(original.Points, entities[0].Points);
        Assert.Same(cutter, entities[1]);
        engine.Execute("REDO");
        Assert.Equal(secondId, entities[1].Id);
    }

    [Theory]
    [InlineData("TRIM 5,0", Math.PI / 2)]
    [InlineData("TRIM -5,0", 3 * Math.PI / 2)]
    public void CircleUsesBothIntersectionsAcrossAngularSeam(string command, double expectedStart)
    {
        var engine = Create("CIRCLE 0,0 5\nLINE 0,-10 0,10");
        Assert.True(engine.Execute(command).Success);
        var first = engine.Drawing!.Entities[0];
        Assert.Equal(EntityKind.Arc, first.Kind);
        var arc = Arc(first);
        Assert.Equal(Math.PI, arc.SweepAngle, 9);
        Assert.Equal(expectedStart, (arc.StartAngle + Math.Tau) % Math.Tau, 9);
        engine.Execute("UNDO");
        Assert.Equal(EntityKind.Circle, first.Kind);
    }

    private static CadArc Arc(DrawingEntity e)
    {
        Assert.True(ArcGeometry.TryCreate(e.Points[0], e.Points[1], e.Points[2], out var arc));
        Assert.Equal(5, arc.Radius, 9);
        return arc;
    }

    [Fact]
    public void CircleCutterOnClockwiseArcPreservesSenseAndEndpoints()
    {
        var engine = Create("ARC START -5,0 MID 0,5 END 5,0\nCIRCLE 0,5 5");
        Assert.True(engine.Execute("TRIM 0,5").Success);
        var entities = engine.Drawing!.Entities;
        Assert.Equal(3, entities.Count);
        Assert.Equal(-Math.PI / 6, Arc(entities[0]).SweepAngle, 9);
        Assert.Equal(-Math.PI / 6, Arc(entities[1]).SweepAngle, 9);
        Assert.Equal(new CadPoint(-5, 0), entities[0].Points[0]);
        Assert.Equal(new CadPoint(5, 0), entities[1].Points[^1]);
    }

    [Fact]
    public void OpenPolylineTrimsAcrossVerticesUsingRectangleEdges()
    {
        var engine = Create("PL 0,0 3,0 3,4 7,4 7,0 10,0\nRECT 2,-2 8,6");
        Assert.True(engine.Execute("TRIM 4,4").Success);
        var objects = engine.Drawing!.Entities;
        Assert.Equal([new CadPoint(0, 0), new(2, 0)], objects[0].Points);
        Assert.Equal([new CadPoint(8, 0), new(10, 0)], objects[1].Points);
        Assert.Equal(EntityKind.Rectangle, objects[2].Kind);
    }

    [Theory]
    [InlineData("RECT 0,0 10,10")]
    [InlineData("PL 0,0 10,0 10,10 0,10 CLOSE")]
    public void ClosedPathsTrimAtCornersAndIgnoreDuplicateCutterHits(string command)
    {
        var engine = Create(command + "\nPL -1,-1 0,0 10,10 11,11\nLINE -2,-2 12,12");
        Assert.True(engine.Execute("TRIM 0,5").Success);
        var path = engine.Drawing!.Entities[0];
        Assert.Equal(EntityKind.Polyline, path.Kind);
        Assert.Equal([new CadPoint(0, 0), new(10, 0), new(10, 10)], path.Points);
    }

    [Theory]
    [InlineData("LINE 0,0 10,0\nLINE 5,1 5,4")]
    [InlineData("LINE 0,0 10,0\nLINE 0,-1 0,1")]
    [InlineData("LINE 0,0 10,0\nLINE 2,0 6,0")]
    [InlineData("LINE 0,0 10,0\nARC START 3,1 MID 5,3 END 7,1")]
    [InlineData("LINE 0,0 10,0\nDIM 5,-1 5,1\nTEXT 2,0 note")]
    [InlineData("CIRCLE 0,0 5\nLINE -9,5 9,5")]
    public void NoUsableBoundaryCannotEraseTheTarget(string input)
    {
        var engine = Create(input);
        var target = engine.Drawing!.Entities[0].Clone();
        Assert.False(engine.Execute("TRIM 5,0").Success);
        Assert.Equal(target.Points, engine.Drawing.Entities[0].Points);
        Assert.Equal(target.Id, Assert.Single(engine.Selection));
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Empty(engine.Drawing.Entities);
    }

    [Fact]
    public void ArcCutterUsesOnlyItsDrawnSweep()
    {
        var engine = Create("LINE -10,0 10,0\nARC START 0,5 MID 5,0 END 0,-5");
        Assert.True(engine.Execute("TRIM 0,0").Success);
        Assert.Equal(2, engine.Drawing!.Entities.Count);
        Assert.Equal([new CadPoint(5, 0), new(10, 0)], engine.Drawing.Entities[0].Points);
    }

    [Fact]
    public void SameEdgeCutsKeepTheRestOfTheRectangleAcrossTheSeam()
    {
        var engine = Create("RECT 0,0 10,10\nLINE 3,-1 3,1\nLINE 7,-1 7,1");
        Assert.True(engine.Execute("TRIM 5,0").Success);
        var piece = engine.Drawing!.Entities[0];
        Assert.Equal(EntityKind.Polyline, piece.Kind);
        Assert.Equal([new CadPoint(7, 0), new(10, 0), new(10, 10), new(0, 10), new(0, 0), new(3, 0)], piece.Points);
        engine.Execute("UNDO");
        Assert.Equal(EntityKind.Rectangle, piece.Kind);
    }

    [Fact]
    public void VisibleLockedCuttersWorkAndHiddenOrLockedTargetsStayProtected()
    {
        var engine = Create("LINE 0,0 20,0\nLAYER CREATE Boundary\nLINE 5,-5 5,5");
        var drawing = engine.Drawing!;
        drawing.Layers[1].IsLocked = true;
        Assert.True(engine.Execute("TRIM").Success);
        Assert.NotNull(engine.PreviewTrim(new(3, 0), out _));
        drawing.Layers[1].IsVisible = false;
        Assert.Null(engine.PreviewTrim(new(3, 0), out _));
        Assert.False(engine.SubmitPoint(new(3, 0)).Success);
        Assert.False(engine.Execute("TRIM 3,0 BY #002").Success);
        drawing.Layers[1].IsVisible = true;
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.SubmitPoint(new(3, 0)).Success);
        drawing.Layers[0].IsLocked = false;
        Assert.True(engine.SubmitPoint(new(3, 0)).Success);
        Assert.Equal(new CadPoint(5, 0), drawing.Entities[0].Points[0]);
        engine.Execute("SELECT ALL");
        Assert.False(engine.Execute("TRIM").Success);
        engine.Execute("SELECT NONE");
        Assert.True(engine.Execute("TRIM").Success);
        Assert.True(engine.IsSelectingTargets);
        Assert.False(engine.Execute("TRIM 1,0").Success);
    }

    [Fact]
    public void ScriptsUseNamesExpressionsAndRollBackAfterInvalidCut()
    {
        var engine = Create(Crossings);
        var failed = engine.ExecuteScript("TRIM 9,0\nSELECT #001\nTRIM 2,0 BY #001");
        Assert.True(failed.RolledBack);
        Assert.Equal(3, engine.Drawing!.Entities.Count);
        Assert.False(engine.Execute("TRIM 9,0 BY").Success);
        Assert.False(engine.Execute("TRIM 9,0 BY Missing").Success);
        var result = engine.ExecuteScript("""
            LINE Fence = 10,-5 10,5
            SELECT #001
            TRIM 2+3,0 BY Fence
            """);
        Assert.True(result.Success, result.Message);
        Assert.Equal(new CadPoint(10, 0), engine.Drawing.Entities[0].Points[0]);
        engine.Execute("UNDO");
        Assert.Equal(3, engine.Drawing.Entities.Count);
        Assert.Equal(new CadPoint(0, 0), engine.Drawing.Entities[0].Points[0]);
    }
}
