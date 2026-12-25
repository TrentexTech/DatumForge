using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class GripEditTests
{
    private static (DrawingCommandEngine Engine, DrawingEntity Entity) Selected(EntityKind kind, params CadPoint[] points)
    {
        var layer = new DrawingLayer();
        var entity = new DrawingEntity { Kind = kind, LayerId = layer.Id, Points = [.. points] };
        var drawing = new DrawingDocument { Layers = [layer], Entities = [entity] };
        var engine = new DrawingCommandEngine(drawing);
        engine.SetSelection([entity.Id]);
        return (engine, entity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RotatedCornerKeepsOppositeAndEdgeDirections(int index)
    {
        var (engine, box) = Selected(EntityKind.Rectangle, new(0, 0), new(6, 8), new(2, 11), new(-4, 3));
        var before = box.Points.ToArray();
        var handle = EntityGrip.Handles(box).ElementAt(index);
        var edit = engine.BeginGrip(handle)!;
        var target = new CadPoint(handle.Position.X + 3, handle.Position.Y + 1);
        var result = engine.ApplyGrip(edit, target);
        Assert.True(result.Success, result.Message);
        Assert.Equal(target, box.Points[index]);
        Assert.Equal(before[(index + 2) % 4], box.Points[(index + 2) % 4]);
        for (var i = 0; i < 4; i++)
        {
            var j = (i + 1) % 4;
            var cross = (before[j].X - before[i].X) * (box.Points[j].Y - box.Points[i].Y) -
                        (before[j].Y - before[i].Y) * (box.Points[j].X - box.Points[i].X);
            Assert.Equal(0, cross, 10);
        }
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Equal(before, box.Points);
    }

    [Fact]
    public void LegacyRectangleCanBeResizedAcrossTheOppositeCorner()
    {
        var (engine, box) = Selected(EntityKind.Rectangle, new(0, 0), new(5, 6));
        var edit = engine.BeginGrip(EntityGrip.Handles(box).ElementAt(1))!;
        Assert.False(engine.ApplyGrip(edit, new(0, -1)).Success);
        Assert.False(engine.CanUndo);
        Assert.True(engine.ApplyGrip(edit, new(-2, 9)).Success);
        Assert.Equal([new(0, 9), new(-2, 9), new(-2, 6), new(0, 6)], box.Points);
        engine.Execute("UNDO");
        Assert.Equal([new(0, 0), new(5, 6)], box.Points);
    }

    [Fact]
    public void ClosedPolylineHasOneGripAtSeamAndMovesBothEnds()
    {
        var (engine, path) = Selected(EntityKind.Polyline, new(0, 0), new(10, 0), new(10, 5), new(0, 0));
        var handles = EntityGrip.Handles(path).ToArray();
        Assert.Equal(3, handles.Length);
        var edit = engine.BeginGrip(handles[0])!;
        Assert.False(engine.ApplyGrip(edit, new(10, 0)).Success);
        Assert.True(engine.ApplyGrip(edit, new(-1, 2)).Success);
        Assert.Equal(new CadPoint(-1, 2), path.Points[0]);
        Assert.Equal(path.Points[0], path.Points[^1]);
        Assert.True(engine.ApplyGrip(engine.BeginGrip(handles[1])!, new(13, 3)).Success);
        Assert.Equal(new CadPoint(13, 3), path.Points[1]);
    }

    [Fact]
    public void InvalidOrStaleGripDoesNotOverwriteGeometryOrHistory()
    {
        var (engine, arc) = Selected(EntityKind.Arc, new(-5, 0), new(0, 5), new(5, 0));
        var edit = engine.BeginGrip(EntityGrip.Handles(arc).ElementAt(1))!;
        Assert.False(engine.ApplyGrip(edit, new(0, 0)).Success);
        Assert.False(engine.ApplyGrip(edit, new(double.NaN, 2)).Success);
        Assert.False(engine.CanUndo);
        Assert.True(engine.ApplyGrip(edit, new(0, 10)).Success);
        Assert.Equal(6.25, arc.Radius, 10);
        Assert.False(engine.ApplyGrip(edit, new(0, 8)).Success);
        engine.Execute("UNDO");
        Assert.Equal(CommandEffect.None, engine.ApplyGrip(edit, edit.Grip.Position).Effect);
        engine.Drawing!.Layers[0].IsLocked = true;
        Assert.False(engine.ApplyGrip(edit, new(0, 10)).Success);
        Assert.Null(engine.BeginGrip(edit.Grip));
        Assert.True(engine.CanRedo);
    }

    [Fact]
    public void EditingOneOfSeveralSelectedObjectsKeepsTheRestIntact()
    {
        var (engine, dimension) = Selected(EntityKind.Dimension, new(0, 0), new(3, 4));
        var text = new DrawingEntity { Kind = EntityKind.Text, Text = "A", LayerId = dimension.LayerId, Points = [new(1, 2)] };
        engine.Drawing!.Entities.Add(text);
        engine.SetSelection([dimension.Id, text.Id]);
        Assert.True(engine.ApplyGrip(engine.BeginGrip(EntityGrip.Handles(dimension).Last())!, new(6, 8)).Success);
        Assert.Equal(10, dimension.Radius);
        Assert.Equal(new CadPoint(1, 2), text.Points[0]);
        Assert.True(engine.ApplyGrip(engine.BeginGrip(EntityGrip.Handles(text).Single())!, new(2, 3)).Success);
        Assert.Equal("A", text.Text);
        Assert.Equal(new CadPoint(2, 3), text.Points[0]);
        Assert.Equal(2, engine.Selection.Count);
    }
}
