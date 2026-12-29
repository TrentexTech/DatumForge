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

    [Fact]
    public void HatchExcludesTrueCircleAndRejectsExcessiveRows()
    {
        Run("RECT 0,0 20,10", "C 10,5 3", "SELECT ALL");
        Assert.False(_engine.Execute("DRAFT HATCH 1e-10 45").Success);
        Run("DRAFT HATCH 2 0");
        var middle = Drawing.Entities.Skip(2).Where(e => e.Points[0].Y == 5).ToArray();
        Assert.Equal(2, middle.Length);
        Assert.Equal(7, middle[0].Points[1].X);
        Assert.Equal(13, middle[1].Points[0].X);
        Run("UNDO");
        Assert.Equal(2, Drawing.Entities.Count);
    }

    [Fact]
    public void SectionCutsThroughMaterialAtSpecifiedOrdinate()
    {
        Run("PL 0,0 40,0 40,20 0,20 CLOSE", "C 12,10 5", "SELECT ALL");
        Assert.False(_engine.Execute("DRAFT SECTION 25 8 10 2 B").Success);
        Run("DRAFT SECTION 13 8 10 2 B");
        Assert.Equal(new CadPoint(8, -10), Drawing.Entities[2].Points[2]);
        Assert.Equal(new CadPoint(16, -18), Drawing.Entities[3].Points[0]);
        Assert.Contains(Drawing.Entities, e => e.Text == "SECTION B–B");
        Run("UNDO");
        Assert.Equal(2, Drawing.Entities.Count);
    }
}
