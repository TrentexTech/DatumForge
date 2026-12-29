using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class MechanicalDrawingTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;

    private void Run(params string[] commands)
    {
        foreach (var command in commands)
        {
            var result = _engine.Execute(command);
            Assert.True(result.Success, $"{command} — {result.Message}");
        }
    }

    [Fact]
    public void GuideLayerAndStationsUndoTogether()
    {
        Run("RECT 0,0 40,20", "C 10,10 3", "SELECT ALL", "DRAFT GUIDES Down 8 15");
        Assert.False(Drawing.Layers.Last().IsPrintable);
        Assert.Equal([0d, 7, 10, 13, 40], Drawing.Entities.Skip(2).Select(e => e.Points[0].X));
        Assert.All(Drawing.Entities.Skip(2), e => Assert.Equal(-23, e.Points[1].Y));
        Run("UNDO");
        Assert.Single(Drawing.Layers);
        Assert.Equal(2, Drawing.Entities.Count);
        Run("REDO");
        Assert.Equal(7, Drawing.Entities.Count);
    }

    [Fact]
    public void ProjectionTracksSourceThroughUndoAndCopiesAreIndependent()
    {
        Run("C 5,10 3", "SELECT ALL", "DRAFT PROJECT right 2 12", "SELECT #001", "MOVE 0,0 2,4");
        Assert.Equal(new CadPoint(10, 11), Drawing.Entities[1].Points[0]);
        Run("UNDO");
        Assert.Equal(7, Drawing.Entities[1].Points[0].Y);
        Run("REDO", "SELECT #002", "COPY 0,0 0,15");
        Assert.Null(Drawing.Entities.Last().Attachment);
        Assert.NotNull(Drawing.Entities[1].Attachment);
    }
}
