using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class FilletTests
{
    private const string Cross = "LINE -10,0 10,0\nLINE 0,-10 0,10";

    private static DrawingCommandEngine Create(string input = Cross)
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript(input);
        Assert.True(result.Success, result.Message);
        engine.ClearHistory(engine.Drawing!.Id);
        return engine;
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(-1, 1)]
    [InlineData(-1, -1)]
    [InlineData(1, -1)]
    public void CrossingKeepsPickedRaysAndReplaysBothLinesAndArcTogether(int x, int y)
    {
        var engine = Create();
        var drawing = engine.Drawing!;
        var lines = drawing.Entities;
        var first = lines[0];
        var second = lines[1];
        var layer = new DrawingLayer();
        drawing.Layers.Add(layer);
        second.LayerId = layer.Id;
        var before = lines.Select(e => e.Clone()).ToArray();
        engine.SetSelection([first.Id, second.Id]);
        Assert.True(engine.Execute("F").Success);
        Assert.False(engine.Execute("1+2").Completed);
        var pick = new CadPoint(x, y);
        var preview = engine.PreviewFillet(pick, out var error);
        Assert.Equal("", error);
        Assert.NotNull(preview);
        Assert.NotNull(preview.Second);
        Assert.False(engine.CanUndo);
        Assert.Equal(2, lines.Count);
        Assert.Equal(before[0].Points, first.Points);
        Assert.Equal(before[1].Points, second.Points);
        Assert.Equal(new CadPoint(3 * x, 0), preview.First.Points[x > 0 ? 0 : 1]);
        Assert.Equal(new CadPoint(0, 3 * y), preview.Second.Points[y > 0 ? 0 : 1]);
        var result = engine.SubmitPoint(pick);
        Assert.True(result.Success, result.Message);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Empty(engine.Selection);
        Assert.False(engine.HasPendingInput);
        Assert.Same(first, lines[0]);
        Assert.Same(second, lines[1]);
        Assert.Equal(preview.First.Points, first.Points);
        Assert.Equal(preview.Second.Points, second.Points);
        Assert.Equal(7, first.Radius);
        Assert.Equal(7, second.Radius);
        var arc = lines[2];
        Assert.Same(arc, result.CreatedEntity);
        Assert.Equal(EntityKind.Arc, arc.Kind);
        Assert.Equal(3, lines.Select(e => e.Id).Distinct().Count());
        Assert.Equal(first.LayerId, arc.LayerId);
        Assert.Equal(layer.Id, second.LayerId);
        Assert.Equal(preview.Arc.Points, arc.Points);
        var curve = Curve(arc);
        Assert.Equal(x * 3, curve.Center.X, 9);
        Assert.Equal(y * 3, curve.Center.Y, 9);
        Assert.Equal(3, curve.Radius, 9);
        Assert.Equal(-x * y * Math.PI / 2, curve.SweepAngle, 9);
        Assert.Contains("Fillet", engine.Execute("UNDO").Message);
        Assert.Equal(2, lines.Count);
        Assert.Equal(before[0].Points, first.Points);
        Assert.Equal(before[1].Points, second.Points);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(arc.Id, lines[2].Id);
        Assert.Equal(preview.First.Points, first.Points);
        Assert.Equal(preview.Second.Points, second.Points);
        Assert.Equal(arc.Points, lines[2].Points);
    }

    private static CadArc Curve(DrawingEntity entity)
    {
        var p = entity.Points;
        Assert.True(ArcGeometry.TryCreate(p[0], p[1], p[2], out var arc));
        return arc;
    }

    [Theory]
    [InlineData("LINE 12,12 0,0", "2,1")]
    [InlineData("LINE 0,0 -12,12", "2,1")]
    [InlineData("LINE 0,0 0,-12", "2,-1")]
    public void ObliqueAndReversedLinesMeetArcTangentially(string line, string pick)
    {
        var engine = Create($"LINE 15,0 0,0\n{line}");
        var result = engine.Execute($"FILLET #001 #002 2 {pick}");
        Assert.True(result.Success, result.Message);
        var arc = Curve(result.CreatedEntity!);
        Assert.Equal(2, arc.Radius, 9);
        Assert.InRange(Math.Abs(arc.SweepAngle), 0.01, Math.PI);
        for (var i = 0; i < 2; i++)
        {
            var p = engine.Drawing!.Entities[i].Points;
            var tangent = result.CreatedEntity!.Points[i * 2];
            Assert.Contains(tangent, p);
            var dot = (p[1].X - p[0].X) * (tangent.X - arc.Center.X) +
                (p[1].Y - p[0].Y) * (tangent.Y - arc.Center.Y);
            Assert.Equal(0, dot, 9);
        }
    }

    [Fact]
    public void SeparatedLinesExtendToTheTangencies()
    {
        var engine = Create("LINE 8,0 15,0\nLINE 0,18 0,6");
        Assert.True(engine.Execute("SELECT ALL").Success);
        var result = engine.Execute("FILLET 2 4,4");
        Assert.True(result.Success, result.Message);
        Assert.Equal([new CadPoint(2, 0), new(15, 0)], engine.Drawing!.Entities[0].Points);
        Assert.Equal([new CadPoint(0, 18), new(0, 2)], engine.Drawing.Entities[1].Points);
    }

    [Theory]
    [InlineData("FILLET #001 #001 2 1,1")]
    [InlineData("FILLET #001 #002 0 1,1")]
    [InlineData("FILLET #001 #002 -1 1,1")]
    [InlineData("FILLET #001 #002 1 1,0")]
    [InlineData("FILLET #001 #002 1 0,0")]
    [InlineData("FILLET #001 #002 10 1,1")]
    [InlineData("FILLET #001 #002 11 1,1")]
    [InlineData("FILLET #001 #002 1e309 1,1")]
    [InlineData("FILLET #001 #002 2 1,1 extra")]
    [InlineData("FILLET #001 #003 2 1,1")]
    [InlineData("FILLET #001 #004 2 1,1")]
    public void InvalidCommandsLeaveSelectionGeometryAndHistoryIntact(string command)
    {
        var engine = Create(Cross + "\nLINE 0,1 9,1\nCIRCLE 0,0 2");
        var entities = engine.Drawing!.Entities;
        engine.SetSelection([entities[0].Id]);
        Assert.False(engine.Execute(command).Success);
        Assert.Equal(entities[0].Id, Assert.Single(engine.Selection));
        Assert.Equal(4, entities.Count);
        Assert.Equal(new CadPoint(-10, 0), entities[0].Points[0]);
        Assert.False(engine.CanUndo);
    }

    [Fact]
    public void ToolFirstRejectsParallelSecondPickAndRechecksLiveLayer()
    {
        var engine = Create(Cross + "\nLINE 1,1 8,1");
        var drawing = engine.Drawing!;
        var entities = drawing.Entities;
        Assert.True(engine.Execute("FILLET").Success);
        Assert.False(engine.PickTargets(entities.Select(e => e.Id)).Success);
        Assert.True(engine.PickTargets([entities[0].Id]).Success);
        Assert.False(engine.PickTargets([entities[2].Id]).Success);
        Assert.Equal(entities[0].Id, Assert.Single(engine.Selection));
        Assert.True(engine.IsSelectingTargets);
        Assert.True(engine.PickTargets([entities[1].Id]).Success);
        Assert.False(engine.IsSelectingTargets);
        Assert.True(engine.Execute("2").Success);
        Assert.NotNull(engine.PreviewFillet(new(1, 1), out _));
        drawing.Layers[0].IsLocked = true;
        Assert.Null(engine.PreviewFillet(new(1, 1), out _));
        Assert.False(engine.Execute("1,1").Success);
        drawing.Layers[0].IsLocked = false;
        drawing.Layers[0].IsVisible = false;
        Assert.False(engine.Execute("1,1").Success);
        drawing.Layers[0].IsVisible = true;
        entities.RemoveAt(0);
        Assert.False(engine.SubmitPoint(new(1, 1)).Success);
        Assert.False(engine.CanUndo);
    }

    [Fact]
    public void OnePreselectedLineAcceptsASecondAndBadInputKeepsThePendingRadius()
    {
        var engine = Create(Cross + "\nCIRCLE 0,0 5");
        var entities = engine.Drawing!.Entities;
        engine.SetSelection([entities[0].Id]);
        Assert.True(engine.Execute("FILLET").Success);
        Assert.True(engine.IsSelectingTargets);
        Assert.False(engine.CanPickTarget(entities[2]));
        Assert.True(engine.PickTargets([entities[1].Id]).Success);
        Assert.False(engine.Execute("2").Completed);
        Assert.False(engine.Execute("FILLET 12 1,1").Success);
        Assert.False(engine.ExecuteScript("ERASE").Success);
        Assert.Equal(2, engine.FilletRadius);
        Assert.True(engine.Execute("-1,1").Success);
        Assert.Equal(new CadPoint(-2, 0), entities[0].Points[1]);
        Assert.Equal(new CadPoint(0, 2), entities[1].Points[0]);
    }

    [Fact]
    public void NamedFilletScriptsUndoAndRollbackAtomically()
    {
        var engine = Create();
        const string script = """
            LINE Base = 20,0 40,0
            LINE Upright = 20,0 20,20
            LET r = 2
            POINT Corner = (21,1)
            FILLET Join = Base Upright r*2 Corner
            SELECT Join
            """;
        var failed = engine.ExecuteScript(script + "\nOFFSET 10 24,4");
        Assert.True(failed.RolledBack);
        Assert.Equal(2, engine.Drawing!.Entities.Count);
        Assert.False(engine.CanUndo);
        var result = engine.ExecuteScript(script);
        Assert.True(result.Success, result.Message);
        Assert.Equal(engine.Drawing.Entities[4].Id, Assert.Single(engine.Selection));
        Assert.Equal(4, engine.Drawing.Entities[4].Radius, 9);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Equal(2, engine.Drawing.Entities.Count);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(5, engine.Drawing.Entities.Count);
    }
}
