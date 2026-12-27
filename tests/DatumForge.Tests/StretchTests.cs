using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class StretchTests
{
    private static DrawingCommandEngine Create(string input)
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript(input);
        Assert.True(result.Success, result.Message);
        engine.ClearHistory(engine.Drawing!.Id);
        return engine;
    }

    [Fact]
    public void CrossingWindowMovesSharedEndpointsAndWholeObjectsButIgnoresThroughSegments()
    {
        var engine = Create("LINE 0,0 10,0\nLINE 10,0 10,10\nLINE 10,10 0,10\nLINE 0,5 20,5\nPL 10,10 7,12 0,12");
        var entities = engine.Drawing!.Entities;
        var ids = entities.Select(e => e.Id).ToArray();
        var original = entities.Select(e => e.Clone()).ToArray();
        var result = engine.Execute("STRETCH 11,11 9,-1 @5,0");
        Assert.True(result.Success, result.Message);
        Assert.Equal(new CadPoint(0, 0), entities[0].Points[0]);
        Assert.Equal(new CadPoint(15, 0), entities[0].Points[1]);
        Assert.Equal(entities[0].Points[1], entities[1].Points[0]);
        Assert.Equal(entities[1].Points[1], entities[2].Points[0]);
        Assert.Equal(new CadPoint(15, 10), entities[4].Points[0]);
        Assert.Equal(entities[4].Points[0], entities[2].Points[0]);
        Assert.Equal(15, entities[0].Radius);
        Assert.Equal(10, entities[1].Radius);
        Assert.Equal(original[3].Points, entities[3].Points);
        Assert.Equal(original[4].Points.Skip(1), entities[4].Points.Skip(1));
        Assert.Equal(ids, entities.Select(e => e.Id));
        Assert.True(engine.Execute("UNDO").Success);
        Assert.False(engine.CanUndo);
        for (var i = 0; i < entities.Count; i++) Assert.Equal(original[i].Points, entities[i].Points);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(15, entities[0].Radius);
        Assert.Equal(ids, entities.Select(e => e.Id));
    }

    [Fact]
    public void ClosingVertexAndSkewedRectangleKeepTheUnselectedCornersFixed()
    {
        var engine = Create("RECT 0,0 10,6\nPL 0,0 -10,0 -10,6 CLOSE");
        var entities = engine.Drawing!.Entities;
        entities[0].Points = [new(0, 0), new(10, 6)];
        Assert.False(engine.Execute("STRETCH -1,-1 1,1 @10,6").Success);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("S -1,-1 1,1 0,0 3,2").Success);
        Assert.All(entities, e =>
        {
            Assert.Equal(EntityKind.Polyline, e.Kind);
            Assert.Equal(new CadPoint(3, 2), e.Points[0]);
            Assert.Equal(e.Points[0], e.Points[^1]);
        });
        Assert.Equal(new CadPoint[] { new(10, 0), new(10, 6), new(0, 6) }, entities[0].Points.Skip(1).Take(3));
        Assert.Equal(new CadPoint(-10, 0), entities[1].Points[1]);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Equal(EntityKind.Rectangle, entities[0].Kind);
        Assert.Equal(2, entities[0].Points.Count);
        Assert.True(engine.Execute("STR 9,-1 11,7 @5,0").Success);
        Assert.Equal(EntityKind.Rectangle, entities[0].Kind);
        Assert.Equal(new CadPoint(15, 6), entities[0].Points[2]);
    }

    [Fact]
    public void RotatedRectangleRetainsItsKindWhenAnEdgeMovesAlongItsNormal()
    {
        var engine = Create("RECT 0,0 1,1");
        var rectangle = Assert.Single(engine.Drawing!.Entities);
        rectangle.Points = [new(0, 0), new(4, 4), new(3, 5), new(-1, 1)];
        Assert.True(engine.Execute("STRETCH 3,4 4,5 @2,2").Success);
        Assert.Equal(EntityKind.Rectangle, rectangle.Kind);
        Assert.Equal(new CadPoint(6, 6), rectangle.Points[1]);
        Assert.Equal(new CadPoint(5, 7), rectangle.Points[2]);
        Assert.Equal(new CadPoint(-1, 1), rectangle.Points[3]);
    }

    [Fact]
    public void ArcDimensionCircleAndTextUseTheirDefiningPoints()
    {
        var engine = Create("ARC 0,0 5,5 10,0\nDHO 0,0 10,0 -3\nCIRCLE 10,0 3\nTEXT 10,0 Bolt");
        var entities = engine.Drawing!.Entities;
        var circlePoints = entities[2].Points.ToArray();
        Assert.True(engine.Execute("STRETCH 9,-1 11,1 @2,0").Success);
        Assert.True(ArcGeometry.TryCreate(entities[0].Points[0], entities[0].Points[1], entities[0].Points[2], out var arc));
        Assert.Equal(arc.Radius, entities[0].Radius, 9);
        Assert.Contains(new CadPoint(12, 0), entities[0].Points);
        Assert.Equal(12, entities[1].Radius);
        Assert.Equal(-3, entities[1].DimensionOffset);
        Assert.Equal(3, entities[2].Radius);
        Assert.Equal(circlePoints.Select(p => new CadPoint(p.X + 2, p.Y)), entities[2].Points);
        Assert.Equal(new CadPoint(12, 0), entities[3].Points[0]);
        Assert.Equal("Bolt", entities[3].Text);
        Assert.False(engine.Execute("STRETCH 15,0 15,0 @5,0").Success);
    }

    [Fact]
    public void PendingPicksToggleIndividualVerticesAndPreviewMatchesCommit()
    {
        var engine = Create("PL 0,0 5,2 10,0\nLINE 5,2 5,10");
        var entities = engine.Drawing!.Entities;
        Assert.True(engine.Execute("STRETCH").Success);
        Assert.True(engine.IsSelectingTargets);
        var points = engine.StretchPointsIn(new(0, 0, 5, 2));
        Assert.Equal(3, points.Length);
        Assert.True(engine.PickStretchPoints(points).Success);
        Assert.True(engine.PickStretchPoints([points[0]], toggle: true).Success);
        Assert.Equal(2, engine.StretchGrips.Count);
        Assert.True(engine.Execute("").Success);
        Assert.False(engine.IsSelectingTargets);
        Assert.True(engine.SubmitPoint(new(1, 2)).Success);
        var preview = engine.PreviewStretch(new(4, 6), out var error);
        Assert.Null(error);
        Assert.NotNull(preview);
        Assert.Equal(new CadPoint(8, 6), preview[0].Points[1]);
        Assert.Equal(preview[0].Points[1], preview[1].Points[0]);
        Assert.Equal(new CadPoint(5, 2), entities[0].Points[1]);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("@3,4").Success);
        Assert.Equal(preview[0].Points, entities[0].Points);
        Assert.Equal(preview[1].Points, entities[1].Points);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Empty(engine.Selection);
        Assert.Empty(engine.StretchGrips);
    }

    [Fact]
    public void DegeneratePreviewPreservesWholeSelectionAndAllowsRetryOrCancel()
    {
        var engine = Create("LINE 0,0 10,0\nLINE 10,0 10,5");
        var entities = engine.Drawing!.Entities;
        engine.SetViewportSelection(entities.Select(e => e.Id), new(9, -1, 11, 1));
        Assert.True(engine.Execute("STRETCH").Success);
        engine.Execute("0,0");
        Assert.Empty(engine.PreviewStretch(new(-10, 0), out var error)!);
        Assert.NotNull(error);
        Assert.False(engine.Execute("@-10,0").Success);
        Assert.True(engine.HasPendingInput);
        Assert.False(engine.CanUndo);
        Assert.Equal(new CadPoint(10, 0), entities[1].Points[0]);
        engine.Cancel();
        Assert.False(engine.HasPendingInput);
        engine.SubmitPoint(default);
        Assert.True(engine.Execute("4<90").Success);
        Assert.Equal(new CadPoint(10, 4), entities[0].Points[1]);
    }

    [Fact]
    public void StaleSelectionAndNewlyLockedLayersCannotCommitAPreview()
    {
        var engine = Create("LINE 0,0 10,0\nSELECT ALL");
        var drawing = engine.Drawing!;
        engine.Execute("STRETCH");
        engine.SubmitPoint(default);
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.SubmitPoint(new(1, 1)).Success);
        drawing.Layers[0].IsLocked = false;
        drawing.Entities[0].Points[0] = new(0, 4);
        Assert.False(engine.SubmitPoint(new(1, 1)).Success);
        Assert.Equal(new CadPoint(0, 4), drawing.Entities[0].Points[0]);
        Assert.False(engine.CanUndo);
    }

    [Fact]
    public void ScriptsHonorSelectionLayerVisibilityExpressionsAndAtomicRollback()
    {
        var engine = Create("LINE 0,0 10,0\nLINE 0,1 10,1\nLAYER CREATE Other\nLINE 0,2 10,2");
        var drawing = engine.Drawing!;
        drawing.Layers[1].IsVisible = false;
        const string input = "LET d = 3\nSELECT #001\nSTRETCH 9,-1 11,3 @d,0";
        Assert.True(engine.ExecuteScript(input + "\nSTRETCH 0,0 1,1 @0,0").RolledBack);
        Assert.False(engine.CanUndo);
        Assert.Equal(10, drawing.Entities[0].Points[1].X);
        Assert.True(engine.ExecuteScript(input).Success);
        Assert.Equal(13, drawing.Entities[0].Points[1].X);
        Assert.Equal(10, drawing.Entities[1].Points[1].X);
        Assert.True(engine.Execute("STRETCH 9,-1 11,3 @2,0").Success);
        Assert.Equal(12, drawing.Entities[1].Points[1].X);
        Assert.Equal(10, drawing.Entities[2].Points[1].X);
    }

    [Theory]
    [InlineData("STRETCH 1,1 9,3 @5,0")]
    [InlineData("STRETCH 0,0 1,1 @0,0")]
    [InlineData("STRETCH 0,0 1,1 @10,0")]
    [InlineData("STRETCH 0,0 1,1 @1e999,0")]
    [InlineData("STRETCH 0,0 1,1")]
    public void InvalidCommandsLeaveRedoAndGeometryIntact(string command)
    {
        var engine = Create("LINE 0,0 10,0");
        engine.Execute("CIRCLE 1,2 2");
        engine.Execute("UNDO");
        Assert.False(engine.Execute(command).Success);
        Assert.True(engine.CanRedo);
        Assert.False(engine.CanUndo);
        Assert.Equal(new CadPoint(0, 0), Assert.Single(engine.Drawing!.Entities).Points[0]);
    }
}
