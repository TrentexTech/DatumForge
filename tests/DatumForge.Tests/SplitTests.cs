using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class SplitTests
{
    private static DrawingCommandEngine Create(string input)
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript(input + "\nSELECT #001");
        Assert.True(result.Success, result.Message);
        return engine;
    }

    [Fact]
    public void OnePointKeepsOriginalIdAndLayerAndRestoresDrawingOrder()
    {
        var engine = Create("LINE 0,0 30,40\nLAYER CREATE Other\nCIRCLE 100,0 5");
        var drawing = engine.Drawing!;
        var source = drawing.Entities[0];
        var id = source.Id;
        var last = drawing.Entities[1];
        Assert.True(engine.Execute("spl").Success);
        Assert.False(engine.SubmitPoint(new(3, 5)).Success);
        Assert.False(engine.SubmitPoint(default).Success);
        Assert.True(engine.SubmitPoint(new(9, 12)).Success);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Empty(engine.Selection);
        Assert.Equal(3, drawing.Entities.Count);
        var second = drawing.Entities[1];
        Assert.Equal(id, drawing.Entities[0].Id);
        Assert.NotEqual(id, second.Id);
        Assert.Equal(source.LayerId, second.LayerId);
        Assert.Equal([new CadPoint(0, 0), new(9, 12)], source.Points);
        Assert.Equal([new CadPoint(9, 12), new(30, 40)], second.Points);
        Assert.Equal(15, source.Radius);
        Assert.Equal(35, second.Radius);
        engine.Execute("UNDO");
        Assert.Equal([source, last], drawing.Entities);
        Assert.Equal(new CadPoint(30, 40), source.Points[1]);
        engine.Execute("SELECT #001");
        Assert.False(engine.Execute("SPLIT 9,12 15,20").Success);
        Assert.False(engine.Execute("SPLIT 30,40").Success);
        Assert.False(engine.Execute("SPLIT 60,80").Success);
        Assert.True(engine.CanRedo);
        engine.Execute("REDO");
        Assert.Equal([id, second.Id, last.Id], drawing.Entities.Select(e => e.Id));
    }

    [Theory]
    [InlineData("PL 0,0 10,0 10,10 20,10", "10,0", 2, 3)]
    [InlineData("PL 0,0 10,0 10,10 20,10", "10,4", 3, 3)]
    public void OpenPolylinesKeepIntermediateVertices(string input, string cut, int firstCount, int secondCount)
    {
        var engine = Create(input);
        Assert.True(engine.Execute($"SPLIT {cut}").Success);
        var pieces = engine.Drawing!.Entities;
        Assert.All(pieces, p => Assert.Equal(EntityKind.Polyline, p.Kind));
        Assert.Equal(firstCount, pieces[0].Points.Count);
        Assert.Equal(secondCount, pieces[1].Points.Count);
        Assert.Equal(pieces[0].Points[^1], pieces[1].Points[0]);
        Assert.Contains("0 invalid entities", engine.Execute("VALIDATE").Report);
    }

    [Theory]
    [InlineData("RECT 0,0 10,10", "8,0 2,0", 6, 2)]
    [InlineData("PL 0,0 10,0 10,10 0,10 CLOSE", "0,0 10,10", 3, 3)]
    [InlineData("PL 0,0 10,0 10,10 0,10 CLOSE", "10,5 0,0", 4, 3)]
    public void ClosedPathsFollowBothSidesAcrossSeam(string input, string cuts, int firstCount, int secondCount)
    {
        var engine = Create(input);
        var pieces = engine.Drawing!.Entities;
        var original = pieces[0].Clone();
        Assert.True(engine.Execute($"SPLIT {cuts}").Success);
        Assert.Equal(2, pieces.Count);
        Assert.All(pieces, p => Assert.Equal(EntityKind.Polyline, p.Kind));
        Assert.Equal(firstCount, pieces[0].Points.Count);
        Assert.Equal(secondCount, pieces[1].Points.Count);
        Assert.Equal(pieces[0].Points[^1], pieces[1].Points[0]);
        Assert.Equal(pieces[1].Points[^1], pieces[0].Points[0]);
        Assert.Equal(40, pieces.Sum(p => p.Points.Zip(p.Points.Skip(1), EntityGeometry.Distance).Sum()), 9);
        engine.Execute("UNDO");
        Assert.Equal(original.Kind, Assert.Single(pieces).Kind);
        Assert.Equal(original.Points, pieces[0].Points);
    }

    [Fact]
    public void CircleWaitsForSecondCutAndSupportsCancelAndRetry()
    {
        var engine = Create("CIRCLE 0,0 5");
        var pieces = engine.Drawing!.Entities;
        Assert.False(engine.Execute("SPLIT 5,0").Success);
        Assert.True(engine.Execute("SPLIT").Success);
        Assert.False(engine.SubmitPoint(default).Success);
        Assert.False(engine.SubmitPoint(new(5, 0)).Completed);
        engine.Cancel();
        Assert.Null(engine.Anchor);
        Assert.False(engine.Execute("0,5").Completed);
        var preview = engine.PreviewSplit(new(5, 0));
        Assert.NotNull(preview);
        Assert.Equal(1.5 * Math.PI, Arc(preview.Value.First).SweepAngle, 9);
        Assert.Equal(0.5 * Math.PI, Arc(preview.Value.Second).SweepAngle, 9);
        Assert.Null(engine.PreviewSplit(new(0, 5)));
        Assert.False(engine.Execute("0,5").Success);
        Assert.False(engine.Execute("0,7").Success);
        Assert.Equal(new CadPoint(0, 5), engine.Anchor);
        Assert.Equal(EntityKind.Circle, Assert.Single(pieces).Kind);
        Assert.True(engine.Execute("@5,-5").Success);
        Assert.Equal(2, pieces.Count);
        Assert.Equal(1.5 * Math.PI, Arc(pieces[0]).SweepAngle, 9);
        Assert.Equal(0.5 * Math.PI, Arc(pieces[1]).SweepAngle, 9);
        Assert.Equal(pieces[0].Points[0], pieces[1].Points[^1]);
        Assert.Equal(pieces[0].Points[^1], pieces[1].Points[0]);
        engine.Execute("UNDO");
        Assert.Equal(EntityKind.Circle, Assert.Single(pieces).Kind);
    }

    private static CadArc Arc(DrawingEntity entity)
    {
        Assert.Equal(EntityKind.Arc, entity.Kind);
        Assert.True(ArcGeometry.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], out var arc));
        Assert.Equal(5, entity.Radius, 9);
        return arc;
    }

    [Theory]
    [InlineData("ARC CENTER 0,0 START 5,0 END 0,5 CW", "0,-5", -1)]
    [InlineData("ARC CENTER 0,0 START 5,0 END 0,-5 CCW", "0,5", 1)]
    public void ArcSplitKeepsSignedSweep(string input, string cut, int direction)
    {
        var engine = Create(input);
        Assert.False(engine.Execute("SPLIT 5,0").Success);
        Assert.False(engine.Execute("SPLIT 0,0").Success);
        Assert.True(engine.Execute($"SPLIT {cut}").Success);
        var pieces = engine.Drawing!.Entities;
        Assert.Equal(direction * Math.PI / 2, Arc(pieces[0]).SweepAngle, 9);
        Assert.Equal(direction * Math.PI, Arc(pieces[1]).SweepAngle, 9);
        Assert.Equal(pieces[0].Points[^1], pieces[1].Points[0]);
    }

    [Fact]
    public void UnsupportedOrProtectedSelectionsNeverStart()
    {
        var engine = Create("LINE 0,0 10,0\nTEXT 1,1 note\nDIM 0,0 1,0");
        var drawing = engine.Drawing!;
        engine.Execute("SELECT NONE");
        Assert.True(engine.Execute("SPLIT").Success);
        Assert.True(engine.IsSelectingTargets);
        Assert.False(engine.Execute("SPLIT 5,0").Success);
        engine.CancelTargetSelection();
        foreach (var selection in new[] { "ALL", "#002", "#003" })
        {
            engine.Execute("SELECT " + selection);
            Assert.False(engine.Execute("SPLIT").Success);
            Assert.False(engine.Execute("SPLIT 5,0").Success);
        }
        engine.Execute("SELECT #001");
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.Execute("SPLIT 5,0").Success);
        drawing.Layers[0].IsLocked = false;
        drawing.Layers[0].IsVisible = false;
        Assert.False(engine.Execute("SPLIT").Success);
        Assert.Equal(3, drawing.Entities.Count);
    }

    [Fact]
    public void NamedCircleTracksFirstArcAcrossHistory()
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var id = engine.Execute("CIRCLE Rim = 0,0 5").CreatedEntity!.Id;
        engine.Execute("SELECT Rim");
        Assert.True(engine.Execute("SPLIT 5,0 -5,0").Success);
        Assert.Contains("Rim = Arc", engine.Execute("VARS").Message);
        Assert.True(engine.Execute("SELECT Rim").Success);
        Assert.Equal(id, Assert.Single(engine.Selection));
        engine.Execute("UNDO");
        Assert.Contains("Rim = Circle", engine.Execute("VARS").Message);
        engine.Execute("REDO");
        Assert.Contains("Rim = Arc", engine.Execute("VARS").Message);
    }

    [Fact]
    public void ScriptsUseNamesAndExpressionsAndRollBackAllPieces()
    {
        var engine = Create("LINE 0,0 10,0");
        var entities = engine.Drawing!.Entities;
        var failed = engine.ExecuteScript("SPLIT 5,0\nSELECT #002\nSPLIT 5,0");
        Assert.True(failed.RolledBack);
        Assert.Equal(3, failed.Error!.LineNumber);
        Assert.Equal(new CadPoint(10, 0), Assert.Single(entities).Points[1]);
        var result = engine.ExecuteScript("""
            LINE Edge = 0,1 30,1
            SELECT Edge
            SPLIT MIDPOINT(Edge)
            SELECT Edge
            SPLIT 15/3,1
            """);
        Assert.True(result.Success, result.Message);
        Assert.Equal(4, entities.Count);
        Assert.Equal(new CadPoint(5, 1), entities[1].Points[1]);
        Assert.Equal(new CadPoint(15, 1), entities[2].Points[1]);
        engine.Execute("UNDO");
        Assert.Single(entities);
        engine.Execute("REDO");
        Assert.Equal(4, entities.Count);
    }
}
