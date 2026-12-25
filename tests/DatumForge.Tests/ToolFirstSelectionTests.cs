using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class ToolFirstSelectionTests
{
    private static DrawingCommandEngine Create()
    {
        var layer = new DrawingLayer();
        return new DrawingCommandEngine(new DrawingDocument
        {
            Layers = [layer],
            Entities =
            [
                new() { LayerId = layer.Id, Points = [new(0, 0), new(10, 0)] },
                new() { LayerId = layer.Id, Points = [new(5, -5), new(5, 5)] }
            ]
        });
    }

    [Theory]
    [InlineData("m", "0,0", "@4,0")]
    [InlineData("co", "0,0", "@4,0")]
    [InlineData("ro", "10,0", "90")]
    [InlineData("sc", "10,0", "15,0")]
    [InlineData("mi", "0,0", "0,10")]
    public void ConfirmedTargetsFollowTheSameTransformAsPreselection(string command, string start, string end)
    {
        var engine = Create();
        var line = engine.Drawing!.Entities[0];
        var begin = engine.Execute(command);
        Assert.True(begin.Success);
        Assert.False(begin.Completed);
        Assert.False(engine.Execute("").Success);
        Assert.True(engine.Execute("SELECT #001").Success);
        Assert.False(engine.SubmitPoint(new(3, 0)).Success);
        Assert.Null(engine.Anchor);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("").Success);
        Assert.False(engine.IsSelectingTargets);
        Assert.True(engine.Execute(start).Success);
        var result = engine.Execute(end);
        Assert.True(result.Success, result.Message);
        Assert.Equal(line.Id, Assert.Single(result.Transform!.EntityIds));
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.True(engine.Execute("undo").Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(2, engine.Drawing.Entities.Count);
        Assert.Equal([new(0, 0), new(10, 0)], line.Points);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CustomPivotSurvivesTargetSelection(bool rotate)
    {
        var engine = Create();
        var result = rotate ? engine.BeginRotationAroundPoint() : engine.BeginScaleAroundPoint();
        Assert.True(result.Success);
        Assert.True(engine.Execute("SELECT ALL").Success);
        Assert.True(engine.Execute("").Success);
        Assert.True(engine.UsesPickedPivot);
        Assert.True(engine.Execute("0,10").Success);
        Assert.True(engine.PickingPivotReference);
        Assert.True(engine.Execute("10,10").Success);
        Assert.Equal(new CadPoint(0, 10), engine.Execute(rotate ? "90" : "2").Transform!.Pivot);
    }

    [Fact]
    public void EraseMustConfirmAndRejectsChangedLayers()
    {
        var engine = Create();
        var drawing = engine.Drawing!;
        engine.Execute("E");
        engine.Execute("SELECT ALL");
        Assert.Equal(2, drawing.Entities.Count);
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.Execute("").Success);
        Assert.False(engine.CanUndo);
        drawing.Layers[0].IsLocked = false;
        Assert.True(engine.Execute("").Success);
        Assert.Empty(drawing.Entities);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Equal(2, drawing.Entities.Count);
    }

    [Theory]
    [InlineData(ScriptExecutionMode.Atomic)]
    [InlineData(ScriptExecutionMode.LineByLine)]
    public void ScriptsAndFullCommandsNeverWaitForTargets(ScriptExecutionMode mode)
    {
        var engine = Create();
        foreach (var input in new[] { "MOVE", "ERASE", "SPLIT 5,0", "TRIM 1,0", "COPY @5,0" })
        {
            Assert.False(engine.ExecuteScript(input, mode: mode).Success);
            Assert.False(engine.IsSelectingTargets);
        }
        Assert.True(engine.Execute("MOVE").Success);
        Assert.True(engine.Execute("SELECT ALL").Success);
        Assert.False(engine.ExecuteScript("ERASE", mode: mode).Success);
        Assert.True(engine.IsSelectingTargets);
        Assert.Equal(2, engine.Selection.Count);
        Assert.False(engine.CanUndo);
    }
}
