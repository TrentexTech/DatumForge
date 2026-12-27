using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class OffsetTests
{
    private static DrawingCommandEngine Create(string command)
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript(command + "\nSELECT #001");
        Assert.True(result.Success, result.Message);
        return engine;
    }

    [Fact]
    public void DiagonalOffsetPreservesOriginalAndSourceLayerAndReplaysOneCopy()
    {
        var engine = Create("LINE 1,2 4,6");
        var drawing = engine.Drawing!;
        var source = drawing.Entities[0];
        var layer = new DrawingLayer();
        drawing.Layers.Add(layer);
        drawing.ActiveLayerId = layer.Id;
        var result = engine.Execute("O 5 0,10");
        Assert.True(result.Success, result.Message);
        var copy = Assert.IsType<DrawingEntity>(result.CreatedEntity);
        Assert.Same(copy, drawing.Entities[1]);
        Assert.NotEqual(source.Id, copy.Id);
        Assert.Equal(source.LayerId, copy.LayerId);
        Assert.Equal([new CadPoint(-3, 5), new(0, 9)], copy.Points);
        Assert.Equal(5, copy.Radius);
        Assert.Equal([new CadPoint(1, 2), new(4, 6)], source.Points);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Empty(engine.Selection);
        Assert.Contains("Offset Line", engine.Execute("UNDO").Message);
        Assert.Same(source, Assert.Single(drawing.Entities));
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(copy.Id, drawing.Entities[1].Id);
        Assert.Equal(copy.Points, drawing.Entities[1].Points);
    }

    [Theory]
    [InlineData("0,0", 3)]
    [InlineData("8,0", 7)]
    public void ConcentricCircleUpdatesRadiusAndRimPoint(string pick, double radius)
    {
        var engine = Create("CIRCLE 0,0 0,5");
        var result = engine.Execute($"OFFSET 2 {pick}");
        Assert.True(result.Success, result.Message);
        var copy = result.CreatedEntity!;
        Assert.Equal(radius, copy.Radius);
        Assert.Equal([new CadPoint(0, 0), new(0, radius)], copy.Points);
        Assert.Equal(5, engine.Drawing!.Entities[0].Radius);
    }

    [Theory]
    [InlineData("CW", "0,0", 3)]
    [InlineData("CCW", "10,0", 7)]
    public void ArcKeepsItsCenterAndDirectedSweep(string direction, string pick, double radius)
    {
        var engine = Create($"ARC CENTER 0,0 START 5,0 END 0,5 {direction}");
        var result = engine.Execute($"OFFSET 2 {pick}");
        Assert.True(result.Success, result.Message);
        var p = result.CreatedEntity!.Points;
        Assert.True(ArcGeometry.TryCreate(p[0], p[1], p[2], out var arc));
        Assert.Equal(0, arc.Center.X, 9);
        Assert.Equal(0, arc.Center.Y, 9);
        Assert.Equal(radius, arc.Radius, 9);
        Assert.Equal(direction == "CW" ? -1.5 * Math.PI : Math.PI / 2, arc.SweepAngle, 9);
    }

    [Fact]
    public void NearestSegmentChoosesSideAndJoinsCollinearAndPerpendicularEdges()
    {
        var engine = Create("PL 0,0 5,0 10,0 10,10");
        Assert.True(engine.Execute("OFFSET").Success);
        Assert.False(engine.Execute("1+1").Completed);
        var preview = engine.PreviewOffset(new(12, 8), out var error);
        Assert.Equal("", error);
        Assert.Equal([new CadPoint(0, -2), new(5, -2), new(12, -2), new(12, 10)], preview!.Points);
        Assert.Single(engine.Drawing!.Entities);
        Assert.Equal(new CadPoint(8, 2), engine.PreviewOffset(new(7, 8), out _)!.Points[2]);
        Assert.False(engine.SubmitPoint(new(10, 5)).Success);
        Assert.False(engine.ExecuteScript("ERASE").Success);
        var result = engine.SubmitPoint(new(12, 8));
        Assert.Equal(preview.Points, result.CreatedEntity!.Points);
        Assert.Null(engine.OffsetDistance);
    }

    [Theory]
    [InlineData("RECT 0,0 10,8")]
    [InlineData("PL 0,0 10,0 10,8 0,8 CLOSE")]
    [InlineData("PL 0,0 0,8 10,8 10,0 CLOSE")]
    public void ClosedPathsUseInsideOutsideRegardlessOfWinding(string command)
    {
        var engine = Create(command);
        var source = engine.Drawing!.Entities[0];
        Assert.True(engine.Execute("OFFSET").Success);
        Assert.True(engine.Execute("2").Success);
        var inside = engine.PreviewOffset(new(5, 4), out _)!;
        Assert.Equal(new CadPoint(2, 2), inside.Points[0]);
        Assert.Equal(new CadPoint(8, 6), inside.Points[2]);
        Assert.Equal(source.Kind, inside.Kind);
        Assert.Equal(source.Points.Count, inside.Points.Count);
        if (source.Kind == EntityKind.Polyline) Assert.Equal(inside.Points[0], inside.Points[^1]);
        var outside = engine.Execute("-1,0").CreatedEntity!;
        Assert.Equal(new CadPoint(-2, -2), outside.Points[0]);
        Assert.Equal(new CadPoint(12, 10), outside.Points[2]);
    }

    [Theory]
    [InlineData("LINE 0,0 10,0", "0 0,1")]
    [InlineData("LINE 0,0 10,0", "-1 0,1")]
    [InlineData("LINE 0,0 10,0", "2 4,0")]
    [InlineData("LINE 0,0 10,0", "2 4,1 extra")]
    [InlineData("LINE 0,0 10,0", "2")]
    [InlineData("CIRCLE 0,0 5", "5 0,0")]
    [InlineData("CIRCLE 0,0 5", "1 3,4")]
    [InlineData("RECT 0,0 10,6", "4 5,3")]
    [InlineData("PL 0,0 10,0 1,0", "1 3,1")]
    [InlineData("PL 0,0 10,10 0,10 10,0", "1 4,1")]
    [InlineData("PL 0,0 10,0 10,10 0,10 0,1", "2 4,1")]
    [InlineData("TEXT 0,0 label", "2 0,1")]
    public void RejectedInputNeverAppendsOrRecordsHistory(string command, string args)
    {
        var engine = Create(command);
        var result = engine.Execute("OFFSET " + args);
        Assert.False(result.Success, result.Message);
        Assert.Single(engine.Drawing!.Entities);
        Assert.Single(engine.Selection);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Empty(engine.Drawing.Entities);
    }

    [Fact]
    public void PickInConcaveNotchExpandsTheWholePolyline()
    {
        var engine = Create("PL 0,0 12,0 12,4 4,4 4,12 0,12 CLOSE");
        var result = engine.Execute("OFFSET 1 7,7");
        Assert.True(result.Success, result.Message);
        Assert.Equal([new CadPoint(-1, -1), new(13, -1), new(13, 5), new(5, 5), new(5, 13),
            new(-1, 13), new(-1, -1)], result.CreatedEntity!.Points);
    }

    [Fact]
    public void RotatedRectangleRetainsItsOrientationAndFourCorners()
    {
        var engine = Create("RECT 0,0 10,8\nSELECT LAST\nROTATE 35");
        var result = engine.Execute("OFFSET 2 5,4");
        Assert.True(result.Success, result.Message);
        var corners = result.CreatedEntity!.Points;
        Assert.Equal(4, corners.Count);
        Assert.Equal(6, EntityGeometry.Distance(corners[0], corners[1]), 9);
        Assert.Equal(4, EntityGeometry.Distance(corners[1], corners[2]), 9);
        Assert.Equal(35, Math.Atan2(corners[1].Y - corners[0].Y, corners[1].X - corners[0].X) * 180 / Math.PI, 9);
    }

    [Fact]
    public void SelectionAndCommitCheckLayerAndCancelClearsDistance()
    {
        var engine = Create("LINE 0,0 10,0\nLINE 0,5 10,5");
        var drawing = engine.Drawing!;
        Assert.True(engine.Execute("SELECT ALL").Success);
        Assert.False(engine.Execute("OFFSET").Success);
        engine.SetSelection([]);
        Assert.True(engine.Execute("OFFSET").Success);
        Assert.True(engine.IsSelectingSingleTarget);
        var layer = drawing.Layers[0];
        layer.IsVisible = false;
        Assert.False(engine.PickTargets([drawing.Entities[0].Id]).Success);
        layer.IsVisible = true;
        Assert.True(engine.PickTargets([drawing.Entities[0].Id]).Success);
        Assert.True(engine.Execute("2").Success);
        Assert.NotNull(engine.PreviewOffset(new(0, 1), out _));
        layer.IsLocked = true;
        Assert.Null(engine.PreviewOffset(new(0, 1), out _));
        Assert.False(engine.SubmitPoint(new(0, 1)).Success);
        engine.Cancel();
        Assert.False(engine.HasPendingInput);
        Assert.Equal(2, drawing.Entities.Count);
    }

    [Fact]
    public void NamedCopiesAndExpressionsParticipateInAtomicScripts()
    {
        var engine = Create("LINE 0,0 10,0");
        var result = engine.ExecuteScript("""
            LET gap = 2
            POINT side = OFFSET((0,0),0,1)
            OFFSET Rail = gap*2 side
            SELECT Rail
            OFFSET gap 0,8
            """);
        Assert.True(result.Success, result.Message);
        Assert.Equal(6, engine.Drawing!.Entities[2].Points[0].Y);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Single(engine.Drawing.Entities);
        Assert.True(engine.ExecuteScript("SELECT #001\nOFFSET 2 0,1\nSELECT LAST\nOFFSET 0 0,4").RolledBack);
        Assert.Single(engine.Drawing.Entities);
    }
}
