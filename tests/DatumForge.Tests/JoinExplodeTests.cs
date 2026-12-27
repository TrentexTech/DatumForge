using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class JoinExplodeTests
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
    public void JoinOrdersReversedPathsAndPreservesTheEarliestSourceAndInterveningObjects()
    {
        var engine = Create("LINE 1,0 2,0\nCIRCLE 4,4 1\nPL 3,1 3,0 2,0\nLINE 1,0 0,0");
        var drawing = engine.Drawing!;
        var entities = drawing.Entities;
        var layer = new DrawingLayer();
        drawing.Layers.Add(layer);
        entities[3].LayerId = layer.Id;
        var ids = entities.Select(e => e.Id).ToArray();
        var original = entities[0];
        var circle = entities[1];

        var result = engine.Execute("J #004 #001 #003");
        Assert.True(result.Success, result.Message);
        Assert.Equal(2, entities.Count);
        Assert.Same(original, entities[0]);
        Assert.Same(circle, entities[1]);
        Assert.Equal(ids[0], original.Id);
        Assert.Equal(drawing.Layers[0].Id, original.LayerId);
        Assert.Equal(EntityKind.Polyline, original.Kind);
        Assert.Equal(0, original.Radius);
        CadPoint[] path = [new(0, 0), new(1, 0), new(2, 0), new(3, 0), new(3, 1)];
        Assert.Equal(path, original.Points);

        Assert.True(engine.Execute("UNDO").Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(ids, entities.Select(e => e.Id));
        Assert.Equal(EntityKind.Line, original.Kind);
        Assert.Equal(1, original.Radius);
        Assert.Equal(layer.Id, entities[3].LayerId);
        Assert.Equal(new CadPoint(3, 1), entities[2].Points[0]);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(path, original.Points);
        Assert.Same(circle, entities[1]);
    }

    [Fact]
    public void JoinSnapsNearEndpointsAcrossCellBoundariesAndClosesExactly()
    {
        var engine = Create("LINE 0,0 2,0\nLINE 0,2 2,-0.000000001\nLINE 0,2 -0.000000001,0\nSELECT ALL");
        Assert.True(engine.Execute("JOIN").Success);
        var path = Assert.Single(engine.Drawing!.Entities);
        Assert.Equal(new CadPoint[] { new(0, 0), new(2, 0), new(0, 2), new(0, 0) }, path.Points);
        Assert.False(engine.Execute("JOIN #001").Success);
        Assert.Empty(engine.Selection);
    }

    [Fact]
    public void ExplodeRestoresLegacyAndRotatedRectanglesAndClosedPolylinesInPlace()
    {
        var engine = Create("RECT 0,0 4,3\nCIRCLE 0,0 5\nRECT 0,0 2,2\nPL 0,0 1,0 0,1 CLOSE");
        var drawing = engine.Drawing!;
        var entities = drawing.Entities;
        entities[0].Points = [new(0, 0), new(4, 3)];
        var rotated = entities[2];
        rotated.Points = [new(0, 0), new(2, 2), new(1, 3), new(-1, 1)];
        var layer = new DrawingLayer();
        drawing.Layers.Add(layer);
        rotated.LayerId = layer.Id;
        var ids = entities.Select(e => e.Id).ToArray();
        var circle = entities[1];
        var corners = rotated.Points.ToArray();

        Assert.True(engine.Execute("X #004 #003 #001").Success);
        Assert.Equal(12, entities.Count);
        Assert.Same(circle, entities[4]);
        Assert.Equal(ids[0], entities[0].Id);
        Assert.Equal(ids[2], entities[5].Id);
        Assert.Equal(ids[3], entities[9].Id);
        Assert.Equal(4, entities[0].Radius);
        Assert.Equal(3, entities[3].Radius);
        Assert.Equal(entities[0].Points[0], entities[3].Points[1]);
        Assert.Equal(entities[9].Points[0], entities[11].Points[1]);
        for (var i = 0; i < 4; i++)
        {
            var edge = entities[i + 5];
            Assert.Equal(layer.Id, edge.LayerId);
            Assert.Equal(new[] { corners[i], corners[(i + 1) % 4] }, edge.Points);
        }
        Assert.All(entities.Where(e => e != circle), e => Assert.Equal(EntityKind.Line, e.Kind));
        var after = entities.Select(e => e.Id).ToArray();
        Assert.Equal(after.Length, after.Distinct().Count());
        Assert.True(engine.Execute("UNDO").Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(ids, entities.Select(e => e.Id));
        Assert.Equal(2, entities[0].Points.Count);
        Assert.Equal(corners, rotated.Points);
        Assert.Equal(EntityKind.Rectangle, rotated.Kind);
        Assert.Equal(EntityKind.Polyline, entities[3].Kind);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(after, entities.Select(e => e.Id));
    }

    [Theory]
    [InlineData("LINE 0,0 1,0\nLINE 1.001,0 2,0")]
    [InlineData("LINE 0,0 1,0\nLINE 1,0 2,0\nLINE 1,0 1,1")]
    [InlineData("LINE 0,0 1,0\nLINE 1,0 0,0")]
    [InlineData("LINE 0,0 1,0\nPL 1,0 2,0 1,1 CLOSE")]
    [InlineData("LINE 0,0 1,0\nRECT 1,0 2,1")]
    [InlineData("LINE 0,0 1,0\nPL 1,0 2,0 1,1\nLINE 1,1 0,0\nLINE 5,0 6,0")]
    [InlineData("PL 0,0 1,0 1,1\nLINE 1,1 0,0\nPL 3,0 4,0 4,1\nLINE 4,1 3,0")]
    public void InvalidJoinPreservesGeometrySelectionAndRedo(string input)
    {
        var engine = Create(input);
        engine.Execute("CIRCLE 0,0 1");
        engine.Execute("UNDO");
        engine.Execute("SELECT ALL");
        var ids = engine.Selection.ToArray();
        Assert.False(engine.Execute("JOIN").Success);
        Assert.True(engine.Selection.SetEquals(ids));
        Assert.Equal(ids.Length, engine.Drawing!.Entities.Count);
        Assert.True(engine.CanRedo);
        Assert.False(engine.CanUndo);
    }

    [Fact]
    public void UnsupportedDuplicateAndProtectedTargetsFailAsAUnit()
    {
        var engine = Create("PL 0,0 1,0\nPL 1,0 2,0\nLINE 2,0 3,0");
        var drawing = engine.Drawing!;
        Assert.False(engine.Execute("EXPLODE #001 #003").Success);
        Assert.False(engine.Execute("EXPLODE #001 #001").Success);
        Assert.False(engine.Execute("JOIN #001 #002 #001").Success);
        var layer = new DrawingLayer { IsLocked = true };
        drawing.Layers.Add(layer);
        drawing.Entities[1].LayerId = layer.Id;
        Assert.False(engine.Execute("JOIN #001 #002").Success);
        Assert.False(engine.Execute("EXPLODE #001 #002").Success);
        layer.IsLocked = false;
        layer.IsVisible = false;
        Assert.False(engine.Execute("JOIN #001 #002").Success);
        Assert.False(engine.Execute("EXPLODE #001 #002").Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(EntityKind.Polyline, drawing.Entities[0].Kind);
    }

    [Fact]
    public void PendingSelectionsFilterTargetsAndAllowToggleCancelAndRetry()
    {
        var engine = Create("LINE 0,0 1,0\nLINE 1,0 2,0\nRECT 3,0 4,1\nSELECT #001");
        var entities = engine.Drawing!.Entities;
        Assert.True(engine.Execute("JOIN").Success);
        Assert.True(engine.IsSelectingTargets);
        Assert.False(engine.CanPickTarget(entities[2]));
        Assert.True(engine.PickTargets([entities[1].Id]).Success);
        Assert.True(engine.PickTargets([entities[1].Id], toggle: true).Success);
        Assert.False(engine.Execute("").Success);
        Assert.True(engine.IsSelectingTargets);
        engine.PickTargets([entities[1].Id]);
        Assert.True(engine.Execute("").Success);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Empty(engine.Selection);
        Assert.Equal(2, entities.Count);
        Assert.True(engine.Execute("EXPLODE").Success);
        Assert.True(engine.PickTargets(entities.Select(e => e.Id)).Success);
        Assert.True(engine.CancelTargetSelection().Success);
        Assert.Empty(engine.Selection);
        Assert.Equal(2, entities.Count);
        engine.Execute("SELECT ALL");
        Assert.True(engine.Execute("EXPLODE").Success);
        Assert.Equal(6, entities.Count);
    }

    [Fact]
    public void NamedScriptEditsReplayTogetherAndPartialFailuresRollBack()
    {
        var engine = Create("RECT 0,0 6,5");
        var entities = engine.Drawing!.Entities;
        var source = Assert.Single(entities);
        var failure = engine.ExecuteScript("SELECT ALL\nEXPLODE\nJOIN #001 #003");
        Assert.True(failure.RolledBack);
        Assert.False(engine.CanUndo);
        Assert.Equal(EntityKind.Rectangle, Assert.Single(entities).Kind);
        var result = engine.ExecuteScript("EXPLODE #001\nJOIN Frame = #003 #001 #002 #004\nEXPLODE Frame\nSELECT ALL\nJOIN");
        Assert.True(result.Success, result.Message);
        Assert.Equal(EntityKind.Polyline, Assert.Single(entities).Kind);
        Assert.Equal(5, source.Points.Count);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(EntityKind.Rectangle, source.Kind);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(EntityKind.Polyline, source.Kind);
    }
}
