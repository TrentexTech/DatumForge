using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class ChamferTests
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
    [InlineData(1, 1)]
    [InlineData(-1, 1)]
    [InlineData(-1, -1)]
    [InlineData(1, -1)]
    public void CrossingKeepsPickedRaysAndReplaysAllThreeLinesTogether(int x, int y)
    {
        var engine = Create("LINE -10,0 10,0\nLINE 0,-10 0,10\nSELECT #001");
        var drawing = engine.Drawing!;
        var lines = drawing.Entities;
        var layer = new DrawingLayer();
        drawing.Layers.Add(layer);
        lines[1].LayerId = layer.Id;
        var before = lines.Select(e => e.Clone()).ToArray();
        Assert.True(engine.Execute("CHA").Success);
        Assert.True(engine.IsSelectingTargets);
        Assert.True(engine.PickTargets([lines[1].Id]).Success);
        Assert.False(engine.IsSelectingTargets);
        Assert.True(engine.Execute("3x4").Success);
        var pick = new CadPoint(x, y);
        var preview = engine.PreviewChamfer(pick, out var error);
        Assert.Equal("", error);
        Assert.NotNull(preview);
        Assert.NotNull(preview.Second);
        Assert.False(engine.CanUndo);
        Assert.Equal(before[0].Points, lines[0].Points);
        Assert.Equal(before[1].Points, lines[1].Points);
        var result = engine.SubmitPoint(pick);
        Assert.True(result.Success, result.Message);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Empty(engine.Selection);
        Assert.False(engine.HasPendingInput);
        Assert.Equal(3, lines.Count);
        var bevel = lines[2];
        Assert.Same(bevel, result.CreatedEntity);
        Assert.Equal(EntityKind.Line, bevel.Kind);
        Assert.Equal(before[0].LayerId, bevel.LayerId);
        Assert.Equal(layer.Id, lines[1].LayerId);
        Assert.Equal([new CadPoint(3 * x, 0), new(0, 4 * y)], bevel.Points);
        Assert.Equal(bevel.Points[0], lines[0].Points[x > 0 ? 0 : 1]);
        Assert.Equal(bevel.Points[1], lines[1].Points[y > 0 ? 0 : 1]);
        Assert.Equal(5, bevel.Radius);
        Assert.Equal(7, lines[0].Radius);
        Assert.Equal(6, lines[1].Radius);
        Assert.Equal(preview.Bevel.Points, bevel.Points);
        Assert.Equal(preview.First.Points, lines[0].Points);
        Assert.Equal(preview.Second.Points, lines[1].Points);
        Assert.Contains("Chamfer", engine.Execute("UNDO").Message);
        Assert.Equal(2, lines.Count);
        Assert.Equal(before[0].Points, lines[0].Points);
        Assert.Equal(before[1].Points, lines[1].Points);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(bevel.Id, lines[2].Id);
        Assert.Equal(before[0].Id, lines[0].Id);
        Assert.Equal(before[1].Id, lines[1].Id);
    }

    [Fact]
    public void EqualDistanceExtendsReversedObliqueLinesAcrossAGap()
    {
        var engine = Create("LINE 12,0 8,0\nLINE 6,8 9,12\nSELECT ALL");
        var result = engine.Execute("CHAMFER 2+3 2,1");
        Assert.True(result.Success, result.Message);
        Assert.Equal([new CadPoint(12, 0), new(5, 0)], engine.Drawing!.Entities[0].Points);
        Assert.Equal([new CadPoint(3, 4), new(9, 12)], engine.Drawing.Entities[1].Points);
        Assert.Equal([new CadPoint(5, 0), new(3, 4)], result.CreatedEntity!.Points);
    }

    [Theory]
    [InlineData("RECT 0,0 10,8")]
    [InlineData("PL 0,0 10,0 10,8 0,8 CLOSE")]
    public void ClosedPathSeamStaysClosedAndKeepsItsIdentity(string command)
    {
        var engine = Create(command + "\nSELECT LAST");
        var source = Assert.Single(engine.Drawing!.Entities);
        var original = source.Clone();
        Assert.True(engine.Execute("CHAMFER").Success);
        Assert.True(engine.Execute("2×3").Success);
        var preview = engine.PreviewChamfer(new(0, 0), out _);
        Assert.NotNull(preview);
        Assert.Null(preview.Second);
        Assert.Equal(original.Points, source.Points);
        Assert.False(engine.CanUndo);
        var result = engine.SubmitPoint(new(0.1, 0.1));
        Assert.True(result.Success, result.Message);
        Assert.Null(result.CreatedEntity);
        Assert.Same(source, Assert.Single(engine.Drawing.Entities));
        Assert.Equal(original.Id, source.Id);
        Assert.Equal(original.LayerId, source.LayerId);
        Assert.Equal(EntityKind.Polyline, source.Kind);
        Assert.Equal([new CadPoint(0, 2), new(3, 0), new(10, 0), new(10, 8), new(0, 8), new(0, 2)], source.Points);
        Assert.Equal(preview.First.Points, source.Points);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Equal(original.Kind, source.Kind);
        Assert.Equal(original.Points, source.Points);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(preview.First.Points, source.Points);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" CLOSE")]
    public void ConcaveCornerReplacesOnlyThePickedVertex(string close)
    {
        var engine = Create("PL 0,0 12,0 12,5 5,5 5,12 0,12" + close);
        var source = engine.Drawing!.Entities[0];
        var expected = source.Points.ToList();
        expected[3] = new(7, 5);
        expected.Insert(4, new(5, 8));
        Assert.True(engine.Execute("CHAMFER #001 2X3 5,5").Success);
        Assert.Equal(expected, Assert.Single(engine.Drawing.Entities).Points);
    }

    [Fact]
    public void RotatedAndLegacyRectanglesFollowTheirEdges()
    {
        var engine = Create("RECT 0,0 10,8\nSELECT LAST\nROTATE 37\nSELECT LAST");
        var source = engine.Drawing!.Entities[0];
        var original = source.Clone();
        Assert.True(engine.Execute("CHA").Success);
        Assert.True(engine.Execute("2x3").Success);
        Assert.True(engine.SubmitPoint(original.Points[2]).Success);
        Assert.Equal(2, EntityGeometry.Distance(original.Points[2], source.Points[2]), 8);
        Assert.Equal(3, EntityGeometry.Distance(original.Points[2], source.Points[3]), 8);
        Assert.Equal(original.Points[3], source.Points[4]);
        Assert.True(engine.Execute("UNDO").Success);
        source.Points = [new(10, 8), new(0, 0)];
        Assert.True(engine.Execute("CHAMFER #001 2 10,8").Success);
        Assert.Equal([new CadPoint(0, 0), new(10, 0), new(10, 6), new(8, 8), new(0, 8), new(0, 0)], source.Points);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Equal([new CadPoint(10, 8), new(0, 0)], source.Points);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DistancesFollowExplicitLineOrder(bool interactive)
    {
        var engine = Create("LINE 0,0 10,0\nLINE 0,0 0,10");
        var lines = engine.Drawing!.Entities;
        if (interactive)
        {
            Assert.True(engine.Execute("CHA").Success);
            Assert.True(engine.PickTargets([lines[1].Id]).Success);
            Assert.True(engine.PickTargets([lines[0].Id]).Success);
            Assert.True(engine.Execute("2x4").Success);
            engine.Cancel();
            Assert.True(engine.Execute("3x5").Success);
            Assert.True(engine.Execute("1,1").Success);
        }
        else Assert.True(engine.Execute("CHAMFER #002 #001 3x5 1,1").Success);
        Assert.Equal([new CadPoint(0, 3), new(5, 0)], lines[2].Points);
        Assert.Equal(new CadPoint(5, 0), lines[0].Points[0]);
        Assert.Equal(new CadPoint(0, 3), lines[1].Points[0]);
    }

    [Theory]
    [InlineData("PL 0,0 10,0", "1 0,0")]
    [InlineData("PL 0,0 10,0 20,0", "1 10,0")]
    [InlineData("PL 0,0 10,0 10,8", "1 0,0")]
    [InlineData("PL 0,0 10,0 10,10 9,10 9,1", "3 10,0")]
    [InlineData("RECT 0,0 10,8", "1 5,4")]
    [InlineData("RECT 0,0 10,8", "8x1 0,0")]
    [InlineData("RECT 0,0 10,8", "2x10 0,0")]
    [InlineData("RECT 0,0 10,8", "1x 0,0")]
    [InlineData("RECT 0,0 10,8", "-1 0,0")]
    [InlineData("RECT 0,0 10,8", "1x0 0,0")]
    [InlineData("RECT 0,0 10,8", "1e309 0,0")]
    [InlineData("LINE 0,0 10,0\nLINE 0,0 0,10", "#002 10 1,1")]
    [InlineData("LINE 0,0 10,0\nLINE 0,0 0,10", "#002 1 1,0")]
    [InlineData("LINE 0,0 10,0\nLINE 0,5 10,5", "#002 1 1,1")]
    public void InvalidChamfersLeaveDrawingAndHistoryAlone(string command, string args)
    {
        var engine = Create(command);
        var entities = engine.Drawing!.Entities;
        var originals = entities.Select(e => e.Clone()).ToArray();
        var result = engine.Execute("CHAMFER #001 " + args);
        Assert.False(result.Success, result.Message);
        Assert.False(engine.CanUndo);
        Assert.Equal(originals.Length, entities.Count);
        for (var i = 0; i < entities.Count; i++)
        {
            Assert.Equal(originals[i].Kind, entities[i].Kind);
            Assert.Equal(originals[i].Points, entities[i].Points);
        }
    }

    [Fact]
    public void LayerChangesAndBadMeasurementsDoNotCommitAStalePreview()
    {
        var engine = Create("RECT 0,0 10,8");
        var drawing = engine.Drawing!;
        var source = drawing.Entities[0];
        Assert.True(engine.Execute("CHA").Success);
        Assert.True(engine.PickTargets([source.Id]).Success);
        Assert.True(engine.Execute("2").Success);
        Assert.NotNull(engine.PreviewChamfer(new(0, 0), out _));
        Assert.False(engine.Execute("2x-1").Success);
        Assert.Equal(new ChamferDistances(2, 2), engine.ChamferSize);
        drawing.Layers[0].IsLocked = true;
        Assert.Null(engine.PreviewChamfer(new(0, 0), out _));
        Assert.False(engine.SubmitPoint(new(0, 0)).Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(EntityKind.Rectangle, source.Kind);
    }

    [Fact]
    public void NamedResultsAndRepeatedChamfersShareOneScriptTransaction()
    {
        var engine = Create("LINE 0,0 1,1");
        const string script = """
            RECT Frame = 0,0 12,8
            CHAMFER Outline = Frame 2 0,0
            CHAMFER Outline 3x2 12,8
            LINE Base = 20,0 40,0
            LINE Upright = 20,0 20,20
            CHAMFER Join = Base Upright 2 21,1
            SELECT Join
            """;
        Assert.True(engine.ExecuteScript(script + "\nCHAMFER Frame 100 0,8").RolledBack);
        Assert.Single(engine.Drawing!.Entities);
        Assert.False(engine.CanUndo);
        var result = engine.ExecuteScript(script);
        Assert.True(result.Success, result.Message);
        Assert.Equal(5, engine.Drawing.Entities.Count);
        Assert.Equal(7, engine.Drawing.Entities[1].Points.Count);
        Assert.Equal(engine.Drawing.Entities[4].Id, Assert.Single(engine.Selection));
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Single(engine.Drawing.Entities);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(5, engine.Drawing.Entities.Count);
    }
}
