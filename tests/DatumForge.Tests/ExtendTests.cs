using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class ExtendTests
{
    private static DrawingCommandEngine Create(string input)
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript(input + "\nSELECT #001");
        Assert.True(result.Success, result.Message);
        return engine;
    }

    private const string Lines = "LINE 0,0 10,0\nLINE 30,-5 30,5\nLINE -4,0 -4,5\nLINE 15,-2 15,2";

    [Theory]
    [InlineData("EXTEND START", -4, 10)]
    [InlineData("EX 4,0", -4, 10)]
    [InlineData("EXTEND 5,0", 0, 15)]
    [InlineData("EXTEND END TO #002", 0, 30)]
    [InlineData("EXTEND 10,0 BY #002 #004", 0, 15)]
    public void NearestForwardBoundaryKeepsObjectIdentityAndOneUndoStep(string command, double start, double end)
    {
        var engine = Create(Lines);
        var entities = engine.Drawing!.Entities;
        var line = entities[0];
        var original = line.Clone();
        var result = engine.Execute(command);
        Assert.True(result.Success, result.Message);
        Assert.Equal(4, entities.Count);
        Assert.Same(line, entities[0]);
        Assert.Equal(original.Id, line.Id);
        Assert.Equal(original.LayerId, line.LayerId);
        Assert.Equal([new CadPoint(start, 0), new(end, 0)], line.Points);
        Assert.Equal(end - start, line.Radius);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Empty(engine.Selection);
        Assert.Contains("Extend Line", engine.Execute("UNDO").Message);
        Assert.Equal(original.Points, line.Points);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal([new CadPoint(start, 0), new(end, 0)], line.Points);
    }

    [Theory]
    [InlineData("CIRCLE 20,5 5", 20)]
    [InlineData("CIRCLE 20,0 5", 15)]
    [InlineData("ARC START 20,5 MID 25,0 END 20,-5", 25)]
    [InlineData("RECT 17,-2 20,2", 17)]
    [InlineData("PL 25,-1 25,2 16,0 16,-1", 16)]
    public void OnlyTheDrawnPartOfTheBoundaryCounts(string boundary, double expected)
    {
        var engine = Create("LINE 0,0 10,0\nLINE 10,-2 10,2\nLINE 11,1 11,4\n" + boundary);
        var result = engine.Execute("EXTEND END");
        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, engine.Drawing!.Entities[0].Points[^1].X, 9);
    }

    [Fact]
    public void PickOnFoldedPolylineUsesPathLengthAndExtendsOnlyTheTerminalSegment()
    {
        var engine = Create("PL 0,0 10,0 10,10 1,10 1,1\nRECT -3,-3 13,13");
        Assert.True(engine.Execute("EXTEND 4,0").Success);
        var path = engine.Drawing!.Entities[0];
        Assert.Equal([new CadPoint(-3, 0), new(10, 0), new(10, 10), new(1, 10), new(1, 1)], path.Points);
        Assert.True(engine.Execute("SELECT #001").Success);
        Assert.True(engine.Execute("EXTEND 1,4").Success);
        Assert.Equal([new CadPoint(-3, 0), new(10, 0), new(10, 10), new(1, 10), new(1, -3)], path.Points);
    }

    [Theory]
    [InlineData("0,5 CCW", true, 0, -5, 1)]
    [InlineData("0,5 CCW", false, -5, 0, 1)]
    [InlineData("0,-5 CW", true, 0, 5, -1)]
    [InlineData("0,-5 CW", false, -5, 0, -1)]
    public void ArcPreviewAndEditPreserveCenterRadiusAndSense(string end, bool start, double x, double y, int sign)
    {
        var engine = Create($"ARC CENTER 0,0 START 5,0 END {end}\nLINE -6,0 -4,0\nLINE 0,-6 0,6");
        var target = engine.Drawing!.Entities[0];
        var original = target.Clone();
        Assert.True(engine.Execute("EX").Success);
        var pick = start ? new CadPoint(4, 3 * sign) : new CadPoint(3, 4 * sign);
        var preview = engine.PreviewExtend(pick, out var error);
        Assert.True(preview is not null, error);
        Assert.Equal(start, preview.AtStart);
        Assert.Equal(x, preview.To.X, 9);
        Assert.Equal(y, preview.To.Y, 9);
        Assert.Equal((start ? -sign : sign) * Math.PI / 2, preview.AddedArc!.Value.SweepAngle, 9);
        Assert.Equal(original.Points, target.Points);
        Assert.True(engine.SubmitPoint(pick).Success);
        var points = target.Points;
        Assert.Equal(preview.To, start ? points[0] : points[^1]);
        Assert.Equal(start ? original.Points[^1] : original.Points[0], start ? points[^1] : points[0]);
        Assert.True(ArcGeometry.TryCreate(points[0], points[1], points[2], out var arc));
        Assert.Equal(sign * Math.PI, arc.SweepAngle, 9);
        Assert.Equal(5, arc.Radius, 9);
        Assert.Equal(0, arc.Center.X, 9);
        Assert.Equal(0, arc.Center.Y, 9);
    }

    [Fact]
    public void ArcContinuesPastHalfATurnToFirstCircleIntersection()
    {
        var engine = Create("ARC CENTER 0,0 START 5,0 END 0,5 CCW\nCIRCLE 0,-5 5");
        Assert.True(engine.Execute("EXTEND END").Success);
        var p = engine.Drawing!.Entities[0].Points;
        Assert.True(ArcGeometry.TryCreate(p[0], p[1], p[2], out var arc));
        Assert.Equal(7 * Math.PI / 6, arc.SweepAngle, 9);
    }

    [Theory]
    [InlineData("LINE 0,0 10,0\nLINE 7,-1 7,1\nLINE 10,0 10,2\nLINE 12,0 16,0")]
    [InlineData("LINE 0,0 10,0\nDIM 15,-2 15,2\nTEXT 12,0 note")]
    [InlineData("ARC CENTER 0,0 START 5,0 END 0,5 CCW\nLINE 4,0 6,0\nLINE 3,3 3,5")]
    public void MissingHitsOrFullTurnsLeaveGeometryAndHistoryAlone(string input)
    {
        var engine = Create(input);
        var original = engine.Drawing!.Entities[0].Clone();
        Assert.False(engine.Execute("EXTEND END").Success);
        Assert.Equal(original.Points, engine.Drawing.Entities[0].Points);
        Assert.Equal(original.Id, Assert.Single(engine.Selection));
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Empty(engine.Drawing.Entities);
    }

    [Theory]
    [InlineData("CIRCLE 0,0 5")]
    [InlineData("RECT 0,0 5,5")]
    [InlineData("PL 0,0 5,0 5,5 CLOSE")]
    [InlineData("DIM 0,0 5,0")]
    public void RequiresOneOpenPath(string input)
    {
        var engine = Create(input + "\nLINE 10,-2 10,2");
        Assert.False(engine.Execute("EXTEND").Success);
        engine.Execute("SELECT ALL");
        Assert.False(engine.Execute("EX").Success);
        engine.Execute("SELECT NONE");
        Assert.True(engine.Execute("EX").Success);
        Assert.True(engine.IsSelectingTargets);
        Assert.False(engine.Execute("SELECT #001").Success);
        Assert.True(engine.Execute("SELECT #002").Success);
        Assert.False(engine.IsSelectingTargets);
    }

    [Fact]
    public void PreviewTracksLayerVisibilityAndInvalidPicksCanBeRetried()
    {
        var engine = Create("LINE 0,0 10,0\nLAYER CREATE Fence\nLINE 12,-2 12,2");
        var drawing = engine.Drawing!;
        drawing.Layers[1].IsLocked = true;
        Assert.True(engine.Execute("EXTEND").Success);
        Assert.Null(engine.ProjectExtendPoint(new(10, 3), 2));
        Assert.Equal(new CadPoint(10, 0), engine.ProjectExtendPoint(new(11, 0), 2));
        Assert.False(engine.SubmitPoint(new(11, 0)).Success);
        Assert.Null(engine.PreviewExtend(new(1, 0), out _));
        Assert.Equal(new CadPoint(12, 0), engine.PreviewExtend(new(8, 0), out _)!.To);
        drawing.Layers[1].IsVisible = false;
        Assert.Null(engine.PreviewExtend(new(8, 0), out _));
        Assert.False(engine.SubmitPoint(new(8, 0)).Success);
        Assert.False(engine.Execute("EXTEND END TO #002").Success);
        drawing.Layers[1].IsVisible = true;
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.SubmitPoint(new(8, 0)).Success);
        drawing.Layers[0].IsLocked = false;
        Assert.Equal(DrawingCommand.Extend, engine.Tool);
        Assert.True(engine.Execute("end").Success);
        Assert.Equal(new CadPoint(12, 0), drawing.Entities[0].Points[^1]);
    }

    [Fact]
    public void TypedEndsWorkEvenWhenTheEndpointsAreWithinPickTolerance()
    {
        var engine = Create("LINE 0,0 0.000000005,0\nRECT -6,-2 20,2");
        var line = engine.Drawing!.Entities[0];
        Assert.True(engine.Execute("EX").Success);
        Assert.False(engine.PreviewExtend(line.Points[1], out _)!.AtStart);
        Assert.True(engine.Execute(" start ").Success);
        Assert.Equal([new CadPoint(-6, 0), new(5e-9, 0)], line.Points);
    }

    [Fact]
    public void NamedScriptExtendsToTheNearSideOfTheCircle()
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript("""
            LINE Arm = 0,0 10,0
            CIRCLE Rim = 20,0 5
            SELECT Arm
            EXTEND END TO Rim
            """);
        Assert.True(result.Success, result.Message);
        Assert.Equal(new CadPoint(15, 0), engine.Drawing!.Entities[0].Points[^1]);
    }

    [Fact]
    public void ScriptsResolveNamedBoundariesAndRollBackFailedEdits()
    {
        var engine = Create(Lines);
        Assert.False(engine.Execute("EXTEND END TO").Success);
        Assert.False(engine.Execute("EXTEND END TO Missing").Success);
        var failed = engine.ExecuteScript("EXTEND START\nSELECT #001\nEXTEND END TO #001");
        Assert.True(failed.RolledBack);
        Assert.Equal(new CadPoint(0, 0), engine.Drawing!.Entities[0].Points[0]);
        var result = engine.ExecuteScript("""
            LINE Fence = 21,-5 21,5
            SELECT #001
            EXTEND 4+5,0 TO Fence
            """);
        Assert.True(result.Success, result.Message);
        Assert.Equal(new CadPoint(21, 0), engine.Drawing.Entities[0].Points[^1]);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Equal(4, engine.Drawing.Entities.Count);
        Assert.Equal(new CadPoint(10, 0), engine.Drawing.Entities[0].Points[^1]);
    }
}
