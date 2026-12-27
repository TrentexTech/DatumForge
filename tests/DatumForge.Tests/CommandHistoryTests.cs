using DatumForge.App.Views;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class CommandHistoryTests
{
    [Fact]
    public void RecallKeepsTwentyDistinctEntriesAndRestoresEditedDraft()
    {
        var history = new CommandHistory();
        for (var i = 0; i < 21; i++) history.Remember($"calc {i}");
        history.Remember("calc 1");
        history.Remember("  ");
        history.Remember("line\ncircle");
        Assert.Equal(20, history.Entries.Count);
        Assert.DoesNotContain("calc 0", history.Entries);
        Assert.Equal("calc 1", history.Recall("draft", true));
        Assert.Equal("calc 20", history.Recall("calc 1", true));
        Assert.Equal("calc 1", history.Recall("calc 20", false));
        Assert.Equal("draft", history.Recall("calc 1", false));
        Assert.Null(history.Recall("draft", false));
        Assert.Equal("calc 2", history.Pick("draft", 19));
        Assert.Equal("calc 2", history.Recall("calc 2", true));
        Assert.Equal("calc 1", history.Recall("edited", true));
        Assert.Equal("edited", history.Recall("calc 1", false));
    }

    [Fact]
    public void RepeatToolKeepsPivotModeAndUsesTheCurrentSelection()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var engine = new DrawingCommandEngine(drawing);
        Assert.False(engine.RepeatLastTool().Success);
        Assert.True(engine.BeginRotationAroundPoint().Success);
        Assert.True(engine.CancelTargetSelection().Success);
        Assert.True(engine.Execute("LINE 0,0 10,0").Success);
        var edge = Assert.Single(drawing.Entities);
        engine.SetSelection([edge.Id]);
        Assert.True(engine.RepeatLastTool().Success);
        Assert.True(engine.UsesPickedPivot);
        Assert.False(engine.IsSelectingTargets);
        Assert.Equal(DrawingCommand.Rotate, engine.Tool);
        Assert.True(engine.SubmitPoint(new(3, 5)).Success);
        Assert.False(engine.RepeatLastTool().Success);
        Assert.Equal(new CadPoint(3, 5), engine.Pivot);
        engine.SetDrawing(new DrawingDocument());
        Assert.Null(engine.LastTool);
    }

    [Fact]
    public void RepeatToolSkipsImmediateEditsAndFailedActivations()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var engine = new DrawingCommandEngine(drawing);
        Assert.True(engine.Execute("circle").Success);
        Assert.True(engine.Execute("LINE 0,0 10,0").Success);
        engine.SetSelection([drawing.Entities.Single().Id]);
        Assert.False(engine.Execute("explode").Success);
        Assert.True(engine.Execute("erase").Success);
        Assert.True(engine.Execute("undo").Success);
        engine.SetSelection([drawing.Entities.Single().Id]);
        Assert.True(engine.RepeatLastTool().Success);
        Assert.Equal(DrawingCommand.Circle, engine.Tool);
        Assert.Single(drawing.Entities);
    }

    [Fact]
    public void PolylineBackRestoresRelativeOriginAndCloseMakesOneUndoableEntity()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var engine = new DrawingCommandEngine(drawing);
        Assert.True(engine.Execute("pl").Success);
        Assert.True(engine.Execute("0,0").Success);
        Assert.True(engine.Execute("back").Success);
        Assert.Null(engine.Anchor);
        Assert.False(engine.HasPendingInput);
        Assert.False(engine.RemoveLastPolylineVertex().Success);
        Assert.True(engine.Execute("1,2").Success);
        Assert.True(engine.Execute("@3,0").Success);
        Assert.True(engine.Execute("10,50").Success);
        Assert.True(engine.Execute("BACK").Success);
        Assert.Equal(new CadPoint(4, 2), engine.Anchor);
        Assert.False(engine.Execute("close").Success);
        Assert.Equal(2, engine.Vertices.Count);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("@0,4").Success);
        Assert.True(engine.Execute("1,2").Success);
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.ClosePolyline().Success);
        Assert.Equal(4, engine.Vertices.Count);
        drawing.Layers[0].IsLocked = false;
        Assert.True(engine.Execute("CLOSE").Success);
        Assert.Equal([new CadPoint(1, 2), new(4, 2), new(4, 6), new(1, 2)], Assert.Single(drawing.Entities).Points);
        Assert.Empty(engine.Vertices);
        Assert.True(engine.Execute("undo").Success);
        Assert.Empty(drawing.Entities);
        Assert.False(engine.CanUndo);
    }
}
