using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class ScriptTransactionTests
{
    private static DrawingCommandEngine CreateEngine()
    {
        var layer = new DrawingLayer();
        return new(new DrawingDocument { Layers = [layer], ActiveLayerId = layer.Id }) { Layout = new() };
    }

    [Theory]
    [InlineData("BAD")]
    [InlineData("CIRCLE 0,0 R-1")]
    [InlineData("LAYER CREATE Compass")]
    [InlineData("LAYER CURRENT Missing")]
    [InlineData("TEXT 0,0 \"open")]
    [InlineData("UNDO")]
    [InlineData("u")]
    [InlineData("REDO")]
    public void FailureLeavesTheEntireSessionAndPreviousHistoryIntact(string invalid)
    {
        var engine = CreateEngine();
        var drawing = engine.Drawing!;
        var originalLayer = drawing.ActiveLayerId;
        var line = engine.Execute("LINE 0,0 1,1").CreatedEntity!;
        var circle = engine.Execute("CIRCLE 2,2 1").CreatedEntity!;
        engine.Execute("UNDO");
        engine.Execute("SELECT LAST");
        engine.Execute("ROTATE");
        var pivot = engine.Pivot;
        var events = new List<CommandResult>();
        engine.Executed += events.Add;

        const string prefix = "# transaction\r\nMOVE @3,4\nSELECT ALL\nERASE\nGRID OFF\nPOLAR ON\nLAYER CREATE Compass\nC 1,1 9\n";
        var result = engine.ExecuteScript(prefix + invalid + "\nLINE 0,0 5,0");

        Assert.False(result.Success);
        Assert.True(result.RolledBack);
        Assert.Equal(7, result.CommandsCompleted);
        Assert.Equal(9, result.Error!.LineNumber);
        Assert.Equal(prefix.Length, result.Error.Offset);
        Assert.Contains("No changes applied", result.Message);
        Assert.False(Assert.Single(events).Success);
        Assert.Same(line, Assert.Single(drawing.Entities));
        Assert.Equal(new CadPoint(0, 0), line.Points[0]);
        Assert.Equal(originalLayer, Assert.Single(drawing.Layers).Id);
        Assert.Equal(originalLayer, drawing.ActiveLayerId);
        Assert.True(engine.Layout!.ShowGrid);
        Assert.False(engine.Layout.PolarTracking);
        Assert.Equal(line.Id, Assert.Single(engine.Selection));
        Assert.Equal(DrawingCommand.Rotate, engine.Tool);
        Assert.Equal(pivot, engine.Pivot);
        Assert.True(engine.CanUndo);
        Assert.True(engine.CanRedo);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(circle.Id, drawing.Entities[1].Id);
    }

    [Fact]
    public void MixedEditsReplayInOrderBetweenIndependentInteractiveEdits()
    {
        var engine = CreateEngine();
        var drawing = engine.Drawing!;
        var first = engine.Execute("L 0,0 1,1").CreatedEntity!;
        var second = engine.Execute("C 2,3 4").CreatedEntity!;
        var initialLayer = drawing.ActiveLayerId;
        engine.Execute("SELECT LAST");
        var events = new List<CommandResult>();
        engine.Executed += events.Add;
        var result = engine.ExecuteScript("""
            ERASE
            LAYER CREATE "Paper" COLOR #abc123
            SELECT ALL
            LAYER MOVE "Paper"
            SELECT ALL
            MOVE @7,0
            SELECT LAST
            COPY @2,0
            SELECT LAST
            """);

        Assert.True(result.Success, result.Message);
        Assert.Equal(CommandEffect.Script, Assert.Single(events).Effect);
        var paper = drawing.GetActiveLayer()!;
        Assert.Equal("#ABC123", paper.Color);
        var copyId = Assert.Single(engine.Selection);
        Assert.Equal(copyId, drawing.Entities[1].Id);
        var last = engine.Execute("TEXT 0,0 label").CreatedEntity!;
        Assert.True(engine.Execute("UNDO").Success);

        for (var pass = 0; pass < 3; pass++)
        {
            Assert.Contains("Script", engine.Execute("UNDO").Message);
            Assert.Equal([first.Id, second.Id], drawing.Entities.Select(entity => entity.Id));
            Assert.Equal(new CadPoint(0, 0), drawing.Entities[0].Points[0]);
            Assert.Equal(initialLayer, drawing.Entities[0].LayerId);
            Assert.Equal(initialLayer, drawing.ActiveLayerId);
            Assert.Single(drawing.Layers);
            Assert.True(engine.CanUndo);
            Assert.Contains("Script", engine.Execute("REDO").Message);
            Assert.Equal([first.Id, copyId], drawing.Entities.Select(entity => entity.Id));
            Assert.Same(paper, drawing.GetActiveLayer());
            Assert.All(drawing.Entities, entity => Assert.Equal(paper.Id, entity.LayerId));
            Assert.Equal(new CadPoint(7, 0), drawing.Entities[0].Points[0]);
            Assert.Equal(new CadPoint(9, 0), drawing.Entities[1].Points[0]);
        }
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(last.Id, drawing.Entities.Last().Id);
    }

    [Fact]
    public void SelectionOnlyAndUnchangedSettingsPreserveRedoWithoutAddingHistory()
    {
        var engine = CreateEngine();
        engine.Execute("L 0,0 1,0");
        engine.Execute("C 1,1 4");
        engine.Execute("U");
        Assert.True(engine.ExecuteScript("SELECT ALL\nGRID ON\nSNAP OFF\nSNAP ON").Success);
        Assert.Single(engine.Selection);
        Assert.True(engine.CanRedo);
        Assert.True(engine.Execute("U").Success);
        Assert.Empty(engine.Drawing!.Entities);
        Assert.False(engine.CanUndo);
        Assert.True(engine.ExecuteScript("GRID OFF").Success);
        Assert.False(engine.CanRedo);
        Assert.True(engine.CanUndo);
    }

    [Fact]
    public void TemporaryConstructionAndInverseMovesDoNotReplaceRedo()
    {
        var engine = CreateEngine();
        var line = engine.Execute("L 0,0 1,0").CreatedEntity!;
        var circle = engine.Execute("C 1,1 4").CreatedEntity!;
        engine.Execute("U");
        var result = engine.ExecuteScript("""
            CIRCLE 1,1 10
            SELECT LAST
            ERASE
            SELECT LAST
            MOVE @7,0
            SELECT LAST
            MOVE @-7,0
            """);
        Assert.True(result.Success);
        Assert.Same(line, Assert.Single(engine.Drawing!.Entities));
        Assert.True(engine.CanRedo);
        Assert.True(engine.Execute("redo").Success);
        Assert.Equal(circle.Id, engine.Drawing.Entities.Last().Id);
    }

    [Fact]
    public void LockedTargetRejectsTheWholeScriptWithoutChangingExistingSelection()
    {
        var engine = CreateEngine();
        var entity = engine.Execute("C 1,1 4").CreatedEntity!;
        engine.Drawing!.Layers[0].IsLocked = true;
        engine.Execute("SELECT LAST");
        var result = engine.ExecuteScript("LAYER CREATE New\nGRID OFF\nERASE");
        Assert.True(result.RolledBack);
        Assert.Equal(3, result.Error!.LineNumber);
        Assert.True(engine.Layout!.ShowGrid);
        Assert.Single(engine.Drawing.Layers);
        Assert.Same(entity, Assert.Single(engine.Drawing.Entities));
        Assert.Equal(entity.Id, Assert.Single(engine.Selection));
    }

    [Fact]
    public void LayoutOnlyTransactionTargetsOriginalLayoutAndPreservesUnrelatedChanges()
    {
        var engine = CreateEngine();
        var original = engine.Layout!;
        original.OrthographicTracking = true;
        Assert.True(engine.ExecuteScript("GRID OFF\nOSNAP OFF\nPOLAR ON").Success);
        Assert.False(original.ShowGrid);
        Assert.False(original.SnapToObjects);
        Assert.False(original.OrthographicTracking);
        Assert.True(original.PolarTracking);
        original.SnapToGrid = false;
        original.Zoom = 3;
        var other = new LayoutDefinition { ShowGrid = false };
        engine.Layout = other;
        Assert.True(engine.Execute("U").Success);
        Assert.True(original.ShowGrid);
        Assert.True(original.SnapToObjects);
        Assert.True(original.OrthographicTracking);
        Assert.False(original.PolarTracking);
        Assert.False(other.ShowGrid);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("REDO").Success);
        Assert.False(original.ShowGrid);
        Assert.False(original.SnapToObjects);
        Assert.False(original.SnapToGrid);
        Assert.Equal(3, original.Zoom);
        Assert.True(original.PolarTracking);
        Assert.False(other.PolarTracking);
    }

    [Fact]
    public void LayerOnlyTransactionHandlesReusedNamesAndCurrentLayerWithoutGeometry()
    {
        var engine = CreateEngine();
        var drawing = engine.Drawing!;
        var initial = drawing.ActiveLayerId;
        Assert.True(engine.ExecuteScript("LAYER CREATE Guides").Success);
        var guides = drawing.GetActiveLayer()!;
        Assert.True(engine.ExecuteScript("LAYER CURRENT \"Layer 0\"").Success);
        Assert.Equal(initial, drawing.ActiveLayerId);
        Assert.True(engine.Execute("U").Success);
        Assert.Same(guides, drawing.GetActiveLayer());
        Assert.True(engine.Execute("U").Success);
        Assert.Single(drawing.Layers);
        Assert.Equal(initial, drawing.ActiveLayerId);
        // Simulate an out-of-band name collision. Interactive creation now clears redo.
        drawing.Layers.Add(new DrawingLayer { Name = "Guides" });
        Assert.True(engine.Execute("REDO").Success);
        Assert.Same(guides, drawing.GetActiveLayer());
        Assert.Equal("Guides (2)", guides.Name);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(initial, drawing.ActiveLayerId);
    }

    [Fact]
    public void InteractiveLayerEditsInterleaveWithAtomicScriptHistory()
    {
        var engine = CreateEngine();
        var drawing = engine.Drawing!;
        Assert.True(engine.Execute("LAYER CREATE Guides").Success);
        Assert.True(engine.ExecuteScript("LAYER CREATE Notes\nLINE 0,0 1,1").Success);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Empty(drawing.Entities);
        Assert.Equal(2, drawing.Layers.Count);
        Assert.Equal("Guides", drawing.GetActiveLayer()!.Name);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Single(drawing.Layers);
        Assert.True(engine.Execute("LAYER CREATE Replacement").Success);
        Assert.False(engine.CanRedo);
    }

    [Fact]
    public void TransactionsStayWithTheirDrawingAndRespectClearHistory()
    {
        var engine = CreateEngine();
        var first = engine.Drawing!;
        var second = CreateEngine().Drawing!;
        Assert.True(engine.ExecuteScript("L 0,0 1,0\nC 2,2 3").Success);
        engine.SetDrawing(second);
        Assert.False(engine.CanUndo);
        Assert.True(engine.ExecuteScript("L 0,0 1,1\nL 0,0 2,2").Success);
        Assert.True(engine.Execute("U").Success);
        Assert.Empty(second.Entities);
        Assert.Equal(2, first.Entities.Count);
        engine.ClearHistory(second.Id);
        engine.SetDrawing(first);
        Assert.True(engine.Execute("U").Success);
        Assert.Empty(first.Entities);
        engine.SetDrawing(second);
        Assert.False(engine.CanRedo);
    }

    [Fact]
    public void FailedScriptDoesNotInvalidateAnExistingSpatialQueryAndCommittedEditsReplay()
    {
        var engine = CreateEngine();
        engine.Execute("L 0,0 5,0");
        var index = new DrawingSpatialIndex();
        var origin = new CadSelectionBounds(-1, -1, 6, 1);
        Assert.Single(index.Query(engine.Drawing!, origin));
        const string script = "SELECT ALL\nMOVE @20,0";
        Assert.False(engine.ExecuteScript(script + "\nBAD").Success);
        Assert.Single(index.Query(engine.Drawing!, origin));
        Assert.True(engine.ExecuteScript(script).Success);
        Assert.Empty(index.Query(engine.Drawing!, origin));
        engine.Execute("undo");
        Assert.Single(index.Query(engine.Drawing!, origin));
        engine.Execute("redo");
        Assert.Empty(index.Query(engine.Drawing!, origin));
    }
}
