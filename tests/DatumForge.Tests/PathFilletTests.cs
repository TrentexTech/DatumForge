using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class PathFilletTests
{
    private static DrawingCommandEngine Create(string input)
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript(input);
        Assert.True(result.Success, result.Message);
        engine.ClearHistory(engine.Drawing!.Id);
        return engine;
    }

    [Theory]
    [InlineData("RECT 0,0 10,8")]
    [InlineData("PL 0,0 10,0 10,8 0,8 CLOSE")]
    public void ClosedPathSeamLeavesOneContinuousRunAndAnExactArc(string input)
    {
        var engine = Create(input + "\nLINE 30,30 50,50\nSELECT #001");
        var entities = engine.Drawing!.Entities;
        var source = entities[0];
        var original = source.Clone();
        var other = entities[1];
        Assert.True(engine.Execute("F").Success);
        Assert.False(engine.IsSelectingTargets);
        Assert.True(engine.Execute("1+1").Success);
        var preview = engine.PreviewFillet(new(0, 0), out var error);
        Assert.Equal("", error);
        Assert.NotNull(preview);
        Assert.Null(preview.Second);
        Assert.Equal(original.Points, source.Points);
        Assert.False(engine.CanUndo);
        var result = engine.SubmitPoint(new(0.5, 0.5));
        Assert.True(result.Success, result.Message);
        Assert.Same(source, entities[0]);
        Assert.Same(other, entities[1]);
        Assert.Equal(original.Id, source.Id);
        Assert.Equal(EntityKind.Polyline, source.Kind);
        Assert.Equal(0, source.Radius);
        Assert.Equal([new CadPoint(2, 0), new(10, 0), new(10, 8), new(0, 8), new(0, 2)], source.Points);
        Assert.Equal(preview.First.Points, source.Points);
        Assert.Equal(3, entities.Count);
        var arc = entities[2];
        Assert.Same(arc, result.CreatedEntity);
        Assert.Equal(preview.Arc.Points, arc.Points);
        Assert.Equal(source.Points[^1], arc.Points[0]);
        Assert.Equal(source.Points[0], arc.Points[2]);
        Assert.Equal(source.LayerId, arc.LayerId);
        Assert.Equal(EntityKind.Arc, arc.Kind);
        Assert.Equal(2, arc.Radius, 9);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(2, entities.Count);
        Assert.Equal(original.Kind, source.Kind);
        Assert.Equal(original.Points, source.Points);
        Assert.Equal(original.Radius, source.Radius);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(arc.Id, entities[2].Id);
        Assert.Equal(preview.First.Points, source.Points);
    }

    [Fact]
    public void OpenPolylineKeepsBothEndsAndAllUnrelatedVertices()
    {
        var engine = Create("PL -6,-2 0,0 10,0 10,12 20,16");
        var drawing = engine.Drawing!;
        var source = drawing.Entities[0];
        var before = source.Clone();
        Assert.True(engine.Execute("FILLET").Success);
        Assert.True(engine.PickTargets([source.Id]).Success);
        Assert.False(engine.IsSelectingTargets);
        Assert.True(engine.Execute("3").Success);
        var preview = engine.PreviewFillet(new(10, 0), out _)!;
        Assert.NotNull(preview.Second);
        Assert.False(engine.Execute("-6,-2").Success);
        Assert.Equal(3, engine.FilletRadius);
        var result = engine.Execute("10,0");
        Assert.True(result.Success, result.Message);
        Assert.Equal(3, drawing.Entities.Count);
        var tail = drawing.Entities[1];
        var arc = drawing.Entities[2];
        Assert.Equal(before.Id, source.Id);
        Assert.Equal(3, drawing.Entities.Select(e => e.Id).Distinct().Count());
        Assert.All(drawing.Entities, e => Assert.Equal(before.LayerId, e.LayerId));
        Assert.Equal([new CadPoint(-6, -2), new(0, 0), new(7, 0)], source.Points);
        Assert.Equal([new CadPoint(10, 3), new(10, 12), new(20, 16)], tail.Points);
        Assert.Equal(preview.Second.Points, tail.Points);
        Assert.Equal(source.Points[^1], arc.Points[0]);
        Assert.Equal(tail.Points[0], arc.Points[^1]);
        Assert.Equal(preview.Arc.Points, arc.Points);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Equal(before.Points, Assert.Single(drawing.Entities).Points);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(tail.Id, drawing.Entities[1].Id);
        Assert.Equal(arc.Id, drawing.Entities[2].Id);
    }

    [Theory]
    [InlineData("PL 0,0 12,0 12,5 5,5 5,12 0,12 CLOSE", -1)]
    [InlineData("PL 0,0 0,12 5,12 5,5 12,5 12,0 CLOSE", 1)]
    public void ConcaveCornerFollowsTraversalInEitherDirection(string command, int sign)
    {
        var engine = Create(command);
        var result = engine.Execute("FILLET #001 2 5,5");
        Assert.True(result.Success, result.Message);
        var p = result.CreatedEntity!.Points;
        Assert.True(ArcGeometry.TryCreate(p[0], p[1], p[2], out var arc));
        Assert.Equal(7, arc.Center.X, 9);
        Assert.Equal(7, arc.Center.Y, 9);
        Assert.Equal(sign * Math.PI / 2, arc.SweepAngle, 9);
        Assert.Equal(7, engine.Drawing!.Entities[0].Points.Count);
    }

    [Fact]
    public void RotatedAndLegacyRectanglesUseTheirActualCorners()
    {
        var engine = Create("RECT 0,0 10,8\nSELECT LAST\nROTATE 37\nSELECT LAST");
        var rectangle = engine.Drawing!.Entities[0];
        var original = rectangle.Clone();
        Assert.True(engine.Execute("FILLET").Success);
        var result = engine.SubmitPoint(original.Points[2]);
        Assert.False(result.Success);
        Assert.True(engine.Execute("2").Success);
        result = engine.SubmitPoint(original.Points[2]);
        Assert.True(result.Success, result.Message);
        Assert.Equal(2, EntityGeometry.Distance(original.Points[2], rectangle.Points[0]), 8);
        Assert.Equal(2, EntityGeometry.Distance(original.Points[2], rectangle.Points[^1]), 8);
        Assert.Equal(original.Points[3], rectangle.Points[1]);
        Assert.True(engine.Execute("UNDO").Success);
        rectangle.Points = [new(10, 8), new(0, 0)];
        Assert.True(engine.Execute("FILLET #001 2 10,8").Success);
        Assert.Equal([new CadPoint(8, 8), new(0, 8), new(0, 0), new(10, 0), new(10, 6)], rectangle.Points);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Equal([new CadPoint(10, 8), new(0, 0)], rectangle.Points);
    }

    [Theory]
    [InlineData("PL 0,0 10,0", "1 0,0")]
    [InlineData("PL 0,0 10,0 20,0", "1 10,0")]
    [InlineData("PL 0,0 10,0 10,8", "1 0,0")]
    [InlineData("PL 0,0 10,0 10,8", "1 10,8")]
    [InlineData("RECT 0,0 10,8", "1 5,4")]
    [InlineData("RECT 0,0 10,8", "8 0,0")]
    [InlineData("RECT 0,0 10,8", "#001 1 0,0")]
    [InlineData("PL 0,0 10,0 10,10 9,10 9,-1", "3 10,0")]
    public void InvalidCornersLeaveSourceAndHistoryUntouched(string command, string args)
    {
        var engine = Create(command);
        var original = engine.Drawing!.Entities[0].Clone();
        var result = engine.Execute("FILLET #001 " + args);
        Assert.False(result.Success, result.Message);
        Assert.False(engine.CanUndo);
        var source = Assert.Single(engine.Drawing.Entities);
        Assert.Equal(original.Kind, source.Kind);
        Assert.Equal(original.Points, source.Points);
    }

    [Fact]
    public void ToolFirstChecksEligibilityAndRevalidatesBothPreviewAndCommit()
    {
        var engine = Create("RECT 0,0 12,8\nLINE 0,0 10,0");
        var drawing = engine.Drawing!;
        var path = drawing.Entities[0];
        Assert.True(engine.Execute("F").Success);
        Assert.False(engine.PickTargets(drawing.Entities.Select(e => e.Id)).Success);
        Assert.Empty(engine.Selection);
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.CanPickTarget(path));
        drawing.Layers[0].IsLocked = false;
        Assert.True(engine.PickTargets([path.Id]).Success);
        Assert.True(engine.Execute("2").Success);
        Assert.NotNull(engine.PreviewFillet(new(0, 0), out _));
        drawing.Layers[0].IsVisible = false;
        Assert.Null(engine.PreviewFillet(new(0, 0), out _));
        Assert.False(engine.SubmitPoint(new(0, 0)).Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(EntityKind.Rectangle, path.Kind);
    }

    [Fact]
    public void NamedPathAndArcSurviveSuccessAndFailedScriptsRollBack()
    {
        var engine = Create("LINE 0,0 1,1");
        const string script = """
            RECT Frame = 0,0 12,8
            FILLET Bend = Frame 2 0,0
            FILLET Frame 2 12,8
            SELECT Bend
            """;
        Assert.True(engine.ExecuteScript(script + "\nOFFSET 5 2,2").RolledBack);
        Assert.Single(engine.Drawing!.Entities);
        Assert.False(engine.CanUndo);
        var result = engine.ExecuteScript(script);
        Assert.True(result.Success, result.Message);
        Assert.Equal(5, engine.Drawing.Entities.Count);
        Assert.Equal(engine.Drawing.Entities[2].Id, Assert.Single(engine.Selection));
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Single(engine.Drawing.Entities);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(5, engine.Drawing.Entities.Count);
    }
}
