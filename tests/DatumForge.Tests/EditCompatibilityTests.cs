using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class EditCompatibilityTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;
    private List<DrawingEntity> Entities => Drawing.Entities;

    private void Create(string script)
    {
        var result = _engine.ExecuteScript(script);
        Assert.True(result.Success, result.Message);
        _engine.ClearHistory(Drawing.Id);
    }

    private void Run(string command)
    {
        var result = _engine.Execute(command);
        Assert.True(result.Success, result.Message);
    }

    private static CadEllipse Arc(DrawingEntity entity)
    {
        Assert.Equal(EntityKind.EllipticalArc, entity.Kind);
        Assert.True(CadEllipse.TryCreate(entity, out var arc));
        return arc;
    }

    private static void Near(CadPoint expected, CadPoint actual) =>
        Assert.True(EntityGeometry.Distance(expected, actual) < 1e-8, $"Expected {expected}, found {actual}");

    [Fact]
    public void RotatedEllipseSplitProjectsPicksAndUndoRestoresNativeGeometry()
    {
        Create("EL 1,2 10 5 90");
        var source = Entities[0];
        var original = source.Clone();
        Run("SPLIT");
        Assert.True(_engine.CanPickTarget(source));
        Assert.True(_engine.PickTargets([source.Id]).Success);
        Assert.Null(_engine.ProjectSplitPoint(new(1, 7), .1));
        var first = _engine.ProjectSplitPoint(new(6.1, 2), .2)!.Value;
        Assert.False(_engine.SubmitPoint(first).Completed);
        Assert.False(_engine.SubmitPoint(first).Success);
        var second = new CadPoint(-4, 2);
        var preview = _engine.PreviewSplit(second)!.Value;
        Assert.Equal(EntityKind.Ellipse, source.Kind);
        Assert.True(_engine.SubmitPoint(second).Completed);
        Assert.Equal(2, Entities.Count);
        Assert.Equal(preview.First.Points, source.Points);
        Assert.Equal(preview.Second.Points, Entities[1].Points);
        var left = Arc(source);
        var right = Arc(Entities[1]);
        Assert.Equal(Arc(preview.First), left);
        Assert.Equal(Arc(preview.Second), right);
        Near(new(6, 2), left.Start);
        Near(new(1, 12), left.Midpoint);
        Near(left.End, right.Start);
        Near(left.Start, right.End);
        Assert.All(Entities, e =>
        {
            Assert.Equal(EntityKind.EllipticalArc, e.Kind);
            Assert.Equal(original.LayerId, e.LayerId);
            Assert.Null(EntityGeometry.ValidationProblem(e));
        });
        var ids = Entities.Select(e => e.Id).ToArray();
        Run("UNDO");
        Assert.False(_engine.CanUndo);
        Assert.Equal(EntityKind.Ellipse, Assert.Single(Entities).Kind);
        Assert.Equal(original.Points, source.Points);
        Assert.Equal(original.Radius, source.Radius);
        Run("REDO");
        Assert.Equal(ids, Entities.Select(e => e.Id));
    }

    [Fact]
    public void TrimEllipseWithLineUsesThePickedHalfAndExactCutLocations()
    {
        Create("EL 0,0 5 3\nLINE -10,2.4 10,2.4\nSELECT #001");
        Run("TRIM");
        var preview = _engine.PreviewTrim(new(0, 3), out var error);
        Assert.NotNull(preview);
        Assert.Empty(error);
        Assert.True(Arc(preview.Removed).Bounds.Bottom >= 2.4 - 1e-9);
        Assert.True(_engine.SubmitPoint(new(0, 3)).Completed);
        Assert.Equal(preview.First.Points, Entities[0].Points);
        Near(new(-3, 2.4), Arc(Entities[0]).Start);
        Near(new(3, 2.4), Arc(Entities[0]).End);
        Assert.Equal(EntityKind.Line, Entities[1].Kind);
    }

    [Fact]
    public void VisibleLockedEllipseCutsAndBoundsWithoutActingAsItsConstructionAxis()
    {
        Create("LINE -10,0 10,0\nLAYER CREATE Other\nEL 0,0 5 3 90\nSELECT #001");
        var layer = Drawing.Layers[^1];
        layer.IsLocked = true;
        layer.IsVisible = false;
        Assert.False(_engine.Execute("TRIM 0,0 BY #002").Success);
        layer.IsVisible = true;
        Run("TRIM 0,0 BY #002");
        Near(new(-3, 0), Entities[0].Points[^1]);
        Near(new(3, 0), Entities[1].Points[0]);
        Assert.Equal(EntityKind.Ellipse, Entities[2].Kind);
        Run("SELECT #001");
        Run("EXTEND END TO #003");
        Near(new(3, 0), Entities[0].Points[^1]);
        Run("SPLIT");
        Assert.False(_engine.CanPickTarget(Entities[2]));
    }

    [Fact]
    public void EllipseAndCircleHaveFourSnapAndTrimIntersections()
    {
        Create("CIRCLE 0,0 4\nEL 0,0 5 3");
        var x = 5 * Math.Sqrt(7) / 4;
        var y = 9d / 4;
        foreach (var point in new CadPoint[] { new(x, y), new(-x, y), new(x, -y), new(-x, -y) })
        {
            var snap = ObjectSnapper.FindNearest(Drawing, point, .01, ObjectSnapMode.Intersection);
            Assert.NotNull(snap);
            Near(point, snap.Point);
        }
        Run("SELECT #001");
        Run("TRIM 4,0 BY #002");
        Assert.Equal(EntityKind.Arc, Entities[0].Kind);
        Near(new(x, y), Entities[0].Points[0]);
        Near(new(x, -y), Entities[0].Points[^1]);
        Run("UNDO");
        Run("SELECT #002");
        Run("TRIM 0,3 BY #001");
        Near(new(-x, y), Arc(Entities[1]).Start);
        Near(new(x, y), Arc(Entities[1]).End);
    }

    [Fact]
    public void CrossingEllipsesTrimButTangenciesAndCoincidenceDoNotMakeTwoCuts()
    {
        Create("EL 0,0 5 3\nEL 0,0 5 3 90\nEL 0,0 3 5 90\nEL 10,0 5 3\nSELECT #001");
        Assert.False(_engine.Execute("TRIM 0,3 BY #003").Success);
        Assert.False(_engine.Execute("TRIM 0,3 BY #004").Success);
        Assert.False(_engine.CanUndo);
        Run("TRIM 5,0 BY #002");
        var xy = 15 / Math.Sqrt(34);
        Near(new(xy, xy), Arc(Entities[0]).Start);
        Near(new(xy, -xy), Arc(Entities[0]).End);
    }

    [Fact]
    public void ArcExtendsToNearestEllipseIntersectionAndTrimHonorsTheArcSweep()
    {
        Create("ARC CENTER 0,0 START 0,-4 END 4,0 CCW\nEL 0,0 5 3\nSELECT #002");
        Assert.False(_engine.Execute("TRIM 0,3 BY #001").Success);
        Run("SELECT #001");
        Run("EXTEND END TO #002");
        Near(new(5 * Math.Sqrt(7) / 4, 2.25), Entities[0].Points[^1]);
        Assert.Equal(EntityKind.Arc, Entities[0].Kind);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void EllipseOffsetFollowsTheUnitNormalAndRejectsCusps(int side)
    {
        Create("EL 0,0 5 3\nSELECT #001");
        Assert.False(_engine.Execute("OFFSET 1.8 0,0").Success);
        Assert.False(_engine.Execute("OFFSET 1 5,0").Success);
        Assert.False(_engine.CanUndo);
        Run("OFFSET");
        var pick = side > 0 ? new CadPoint(10, 0) : default;
        var preview = _engine.PreviewOffset(pick, out _, 1);
        Assert.NotNull(preview);
        Run("1");
        Assert.True(_engine.SubmitPoint(pick).Completed);
        var path = Entities[1];
        Assert.Equal(EntityKind.Polyline, path.Kind);
        Assert.Equal(preview.Points, path.Points);
        Assert.Equal(path.Points[0], path.Points[^1]);
        Near(new(5 + side, 0), path.Points[0]);
        Assert.True(CadEllipse.TryCreate(Entities[0], out var ellipse));
        foreach (var point in path.Points)
            Assert.Equal(1, EntityGeometry.Distance(point, ellipse.Nearest(point)), 8);
        Run("UNDO");
        Assert.Equal(EntityKind.Ellipse, Assert.Single(Entities).Kind);
    }

    [Fact]
    public void ExplodeSamplesArcsAndEllipsesWithoutGapsAndReplaysAsOneEdit()
    {
        Create("EL 5,7 6 2 45\nARC CENTER 0,0 START 10,0 END 0,10 CCW");
        var firstId = Entities[0].Id;
        var secondId = Entities[1].Id;
        Run("EXPLODE #001 #002");
        var arcStart = Entities.FindIndex(e => e.Id == secondId);
        Assert.Equal(720, arcStart);
        Assert.Equal(firstId, Entities[0].Id);
        Assert.Equal(Entities[0].Points[0], Entities[arcStart - 1].Points[1]);
        Assert.Equal(new CadPoint(10, 0), Entities[arcStart].Points[0]);
        Assert.Equal(new CadPoint(0, 10), Entities[^1].Points[^1]);
        for (var i = 0; i < Entities.Count; i++)
        {
            Assert.Equal(EntityKind.Line, Entities[i].Kind);
            Assert.Null(EntityGeometry.ValidationProblem(Entities[i]));
            if (i > 0 && i != arcStart) Assert.Equal(Entities[i - 1].Points[1], Entities[i].Points[0]);
        }
        var ids = Entities.Select(e => e.Id).ToArray();
        Run("UNDO");
        Assert.False(_engine.CanUndo);
        Assert.Equal(EntityKind.Ellipse, Entities[0].Kind);
        Assert.Equal(EntityKind.Arc, Entities[1].Kind);
        Run("REDO");
        Assert.Equal(ids, Entities.Select(e => e.Id));
    }

    [Fact]
    public void DuplicateArcsCannotBecomeACircleOrDiscardHistory()
    {
        Create("ARC CENTER 0,0 START 5,0 END 0,5 CCW\nARC CENTER 0,0 START 0,5 END 5,0 CW");
        Assert.False(_engine.Execute("JOIN #001 #002").Success);
        Assert.False(_engine.CanUndo);
        Assert.Equal(2, Entities.Count);
    }

    [Fact]
    public void ARepeatedRootAtAnObliqueTangentProducesOnlyOneSnapAndNoTrim()
    {
        // On this translated circle the radius to (3, 2.4) is parallel to the ellipse normal (9, 20).
        Create("EL 0,0 5 3\nCIRCLE 3.9,4.4 3,2.4\nSELECT #001");
        var point = new CadPoint(3, 2.4);
        var hit = ObjectSnapper.FindNearest(Drawing, point, .01, ObjectSnapMode.Intersection);
        Assert.NotNull(hit);
        Near(point, hit.Point);
        Assert.False(_engine.Execute("TRIM 5,0 BY #002").Success);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void ExplodingAndRejoiningACircleIsExactAndUndoable()
    {
        Create("CIRCLE 5,7 4");
        var source = Entities[0];
        Run("EXPLODE #001");
        Assert.Equal(2, Entities.Count);
        Assert.All(Entities, e => Assert.Equal(EntityKind.Arc, e.Kind));
        var otherId = Entities[1].Id;
        Run("JOIN #002 #001");
        Assert.Same(source, Assert.Single(Entities));
        Assert.Equal(EntityKind.Circle, source.Kind);
        Near(new(5, 7), source.Points[0]);
        Assert.Equal(4, source.Radius, 9);
        Run("UNDO");
        Assert.Equal(otherId, Entities[1].Id);
        Run("UNDO");
        Assert.Equal(EntityKind.Circle, Assert.Single(Entities).Kind);
        Run("REDO");
        Run("REDO");
        Assert.Equal(EntityKind.Circle, Assert.Single(Entities).Kind);
    }

    [Fact]
    public void ReversedArcsOnOneCircleJoinAsAnArcAndKeepTheFirstDirection()
    {
        Create("ARC CENTER 0,0 START 0,5 END 5,0 CW\nARC CENTER 0,0 START 0,5 END -5,0 CCW");
        Run("JOIN");
        Assert.True(_engine.PickTargets(Entities.Select(e => e.Id)).Success);
        Run("");
        var joined = Assert.Single(Entities);
        Assert.Equal(EntityKind.Arc, joined.Kind);
        Near(new(-5, 0), joined.Points[0]);
        Near(new(0, 5), joined.Points[1]);
        Near(new(5, 0), joined.Points[2]);
    }

    [Fact]
    public void MixedJoinFollowsAFilletAndKeepsTheClosedLoop()
    {
        Create("POL 4 EDGE 0,0 20,0\nFILLET #001 2 0,0");
        var arc = Entities[1].Clone();
        Run("JOIN #001 #002");
        var joined = Assert.Single(Entities);
        Assert.Equal(EntityKind.Polyline, joined.Kind);
        Assert.Equal(joined.Points[0], joined.Points[^1]);
        Assert.Contains(joined.Points, point => EntityGeometry.Distance(point, arc.Points[1]) < 1e-8);
        Run("UNDO");
        Assert.Equal(arc.Points, Entities[1].Points);
    }

    [Theory]
    [InlineData("FILLET", "2", EntityKind.Arc)]
    [InlineData("CHAMFER", "2x3", EntityKind.Line)]
    public void TwoVertexPolylinesWorkAsCornerSegmentsWithoutLosingTheirIds(string tool, string size, EntityKind kind)
    {
        Create("PL 0,0 10,0\nPL 0,0 0,10");
        var original = Entities.Select(e => e.Clone()).ToArray();
        Run(tool);
        Assert.True(_engine.PickTargets([Entities[1].Id]).Success);
        Assert.True(_engine.IsSelectingTargets);
        Assert.True(_engine.PickTargets([Entities[0].Id]).Success);
        Run(size);
        Run("1,1");
        Assert.Equal(3, Entities.Count);
        Assert.Equal(kind, Entities[2].Kind);
        Near(new(kind == EntityKind.Line ? 3 : 2, 0), Entities[0].Points[0]);
        Near(new(0, 2), Entities[1].Points[0]);
        Run("UNDO");
        Assert.Equal(2, Entities.Count);
        for (var i = 0; i < original.Length; i++)
        {
            Assert.Equal(original[i].Id, Entities[i].Id);
            Assert.Equal(original[i].Points, Entities[i].Points);
        }
    }
}
