using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class ArrayTests
{
    private static DrawingCommandEngine Create(string input = "LINE 1,2 3,2\nSELECT ALL")
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript(input);
        Assert.True(result.Success, result.Message);
        engine.ClearHistory(engine.Drawing!.Id);
        return engine;
    }

    [Fact]
    public void LinearArrayCopiesWholeSelectionFromOriginalsAndReplaysAsOneStep()
    {
        var engine = Create("LINE 1,2 3,2\nLAYER CREATE Other\nCIRCLE 6,5 2\nSELECT ALL");
        var entities = engine.Drawing!.Entities;
        var line = entities[0];
        var circle = entities[1];
        var result = engine.Execute("AR LINEAR 4 @-5,3");
        Assert.True(result.Success, result.Message);
        Assert.Equal(8, entities.Count);
        Assert.NotEqual(line.LayerId, circle.LayerId);
        for (var i = 0; i < 4; i++)
        {
            var edge = entities[i * 2];
            var hole = entities[i * 2 + 1];
            Assert.Equal(new CadPoint(1 - 5 * i, 2 + 3 * i), edge.Points[0]);
            Assert.Equal(new CadPoint(6 - 5 * i, 5 + 3 * i), hole.Points[0]);
            Assert.Equal(line.LayerId, edge.LayerId);
            Assert.Equal(circle.LayerId, hole.LayerId);
            Assert.Equal(2, hole.Radius);
        }
        var ids = entities.Select(e => e.Id).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.Empty(engine.Selection);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(new[] { line, circle }, entities);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(ids, entities.Select(e => e.Id));
        entities[2].Points[0] = default;
        Assert.Equal(new CadPoint(1, 2), line.Points[0]);
    }

    [Theory]
    [InlineData("ARRAY RECTANGULAR 3 2 -10 8")]
    [InlineData("AR RECT 3 2 @-10,8")]
    public void GridUsesSignedColumnAndRowStepsInDrawingCoordinates(string command)
    {
        var engine = Create();
        var result = engine.Execute(command);
        Assert.True(result.Success, result.Message);
        CadPoint[] expected = [new(1, 2), new(-9, 2), new(-19, 2), new(1, 10), new(-9, 10), new(-19, 10)];
        Assert.Equal(expected, engine.Drawing!.Entities.Select(e => e.Points[0]));
    }

    [Fact]
    public void CircularCopiesRotateLabelsDimensionAxesAndLegacyRectanglesAroundTheChosenCenter()
    {
        var engine = Create("TEXT 12,5 Bolt\nDHO 12,5 16,5 -3\nRECT 10,5 12,6\nSELECT ALL");
        var entities = engine.Drawing!.Entities;
        entities[2].Points = [new(10, 5), new(12, 6)];
        Assert.True(engine.Execute("ARRAY CIRCULAR 4 10,5").Success);
        Assert.Equal(12, entities.Count);
        Assert.Equal("Bolt", entities[3].Text);
        Assert.Equal(90, entities[3].TextRotationDegrees, 8);
        Assert.Equal(10, entities[3].Points[0].X, 8);
        Assert.Equal(7, entities[3].Points[0].Y, 8);
        Assert.Equal(-90, entities[4].DimensionAxisDegrees!.Value, 8);
        Assert.Equal(3, entities[4].DimensionOffset);
        Assert.Equal(2, entities[2].Points.Count);
        Assert.Equal(4, entities[5].Points.Count);
        Assert.Equal(9, entities[5].Points[2].X, 8);
        Assert.Equal(7, entities[5].Points[2].Y, 8);
        Assert.Equal(270, entities[9].TextRotationDegrees, 8);
        Assert.Equal(3, entities[9].Points[0].Y, 8);
    }

    [Theory]
    [InlineData(180, 90, 180)]
    [InlineData(-180, -90, -180)]
    [InlineData(360, 120, 240)]
    [InlineData(-360, -120, -240)]
    public void CircularPreviewMatchesSignedSweepAndAvoidsRepeatingTheStart(int sweep, int first, int last)
    {
        var engine = Create("LINE 1,0 2,0\nSELECT ALL");
        engine.ConfigureArray(new(ArrayMode.Circular, 3, SweepDegrees: sweep));
        Assert.True(engine.Execute("ARRAY").Success);
        var preview = engine.PreviewArray(default, out var error);
        Assert.Null(error);
        Assert.NotNull(preview);
        Assert.Equal(2, preview.Count);
        Assert.False(engine.CanUndo);
        Assert.True(engine.SubmitPoint(default).Success);
        foreach (var (index, angle) in new[] { (1, first), (2, last) })
        {
            var copy = engine.Drawing!.Entities[index];
            Assert.Equal(Math.Cos(angle * Math.PI / 180), copy.Points[0].X, 9);
            Assert.Equal(Math.Sin(angle * Math.PI / 180), copy.Points[0].Y, 9);
            Assert.Equal(preview[index - 1].Points, copy.Points);
        }
    }

    [Fact]
    public void ToolFirstPreviewIsNonDestructiveAndChangingModeClearsTheBasePoint()
    {
        var engine = Create("PL 0,0 2,0 3,1");
        var entities = engine.Drawing!.Entities;
        engine.ConfigureArray(new(ArrayMode.Rectangular, 2, 3));
        engine.Execute("ARRAY");
        Assert.True(engine.IsSelectingTargets);
        Assert.True(engine.PickTargets([entities[0].Id]).Success);
        Assert.True(engine.Execute("").Success);
        Assert.True(engine.SubmitPoint(new(1, 2)).Success);
        Assert.Empty(engine.PreviewArray(new(1, 7), out var error)!);
        Assert.NotNull(error);
        Assert.False(engine.SubmitPoint(new(1, 7)).Success);
        var preview = engine.PreviewArray(new(-3, 7), out error)!;
        Assert.Null(error);
        Assert.Equal(5, preview.Count);
        Assert.Equal(new CadPoint(-4, 10), preview[^1].Points[0]);
        Assert.Single(entities);
        Assert.False(engine.CanUndo);
        engine.ConfigureArray(new(ArrayMode.Linear, 3));
        Assert.Null(engine.Anchor);
        engine.Execute("10,5");
        engine.Cancel();
        Assert.Null(engine.Anchor);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("10,5").Success);
        Assert.True(engine.Execute("5<90").Success);
        Assert.Equal(3, entities.Count);
        Assert.Equal(10, entities[^1].Points[0].Y, 9);
    }

    [Theory]
    [InlineData("ARRAY LINEAR 1 5,0")]
    [InlineData("ARRAY LINEAR 1.5 @5,0")]
    [InlineData("ARRAY LINEAR 3 0,0")]
    [InlineData("ARRAY LINEAR 3 1e308,0")]
    [InlineData("ARRAY RECTANGULAR 2 3 0 3")]
    [InlineData("ARRAY RECTANGULAR 3 3 10 0")]
    [InlineData("ARRAY RECTANGULAR 1 1 2 3")]
    [InlineData("ARRAY RECTANGULAR 2147483647 2147483647 5 5")]
    [InlineData("ARRAY CIRCULAR 6 0,0 0")]
    [InlineData("ARRAY CIRCULAR 6 0,0 -361")]
    [InlineData("ARRAY CIRCULAR 6 0,0 90 extra")]
    [InlineData("ARRAY CIRCULAR 10002 0,0")]
    [InlineData("ARRAY UNKNOWN 3 @5,0")]
    public void InvalidPatternsLeaveSelectionGeometryAndRedoIntact(string command)
    {
        var engine = Create();
        engine.Execute("CIRCLE 0,0 1");
        engine.Execute("UNDO");
        engine.Execute("SELECT ALL");
        var source = Assert.Single(engine.Drawing!.Entities);
        Assert.False(engine.Execute(command).Success);
        Assert.True(engine.CanRedo);
        Assert.False(engine.CanUndo);
        Assert.Equal(source.Id, Assert.Single(engine.Selection));
        Assert.Same(source, Assert.Single(engine.Drawing.Entities));
    }

    [Fact]
    public void ProtectedSourcesAreRejectedEvenIfTheLayerChangedDuringPlacement()
    {
        var engine = Create("LINE 0,0 3,0\nLAYER CREATE Other\nLINE 0,1 3,1\nSELECT ALL");
        var drawing = engine.Drawing!;
        Assert.True(engine.Execute("ARRAY").Success);
        engine.SubmitPoint(default);
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.SubmitPoint(new(10, 0)).Success);
        drawing.Layers[0].IsLocked = false;
        drawing.Layers[0].IsVisible = false;
        Assert.False(engine.Execute("AR LINEAR 4 0,3").Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(2, drawing.Entities.Count);
    }

    [Fact]
    public void ScriptsUseExpressionsAndRollBackACompleteArrayOnLaterFailure()
    {
        var engine = Create();
        const string script = "LET n = 2+1\nARRAY RECT 1 n 0 3\nSELECT ALL\nARRAY CIRCULAR 2 0,0 -90";
        var failure = engine.ExecuteScript(script + "\nSELECT ALL\nARRAY LINEAR 1 @2,0");
        Assert.True(failure.RolledBack);
        Assert.False(engine.CanUndo);
        var result = engine.ExecuteScript(script);
        Assert.True(result.Success, result.Message);
        var entities = engine.Drawing!.Entities;
        Assert.Equal(6, entities.Count);
        Assert.Equal(8, entities[^1].Points[0].X, 9);
        Assert.Equal(-1, entities[^1].Points[0].Y, 9);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Single(entities);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(6, entities.Count);
    }
}
