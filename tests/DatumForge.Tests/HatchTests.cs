using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class HatchTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;
    private DrawingEntity Hatch => Assert.Single(Drawing.Entities, e => e.Kind == EntityKind.Hatch);

    private void Run(params string[] commands)
    {
        foreach (var command in commands)
        {
            var result = _engine.Execute(command);
            Assert.True(result.Success, $"{command} — {result.Message}");
        }
    }

    [Theory]
    [InlineData(HatchPattern.Parallel, 5)]
    [InlineData(HatchPattern.Crosshatch, 10)]
    [InlineData(HatchPattern.Steel, 10)]
    [InlineData(HatchPattern.Brass, 15)]
    [InlineData(HatchPattern.Solid, 0)]
    public void PatternsAreOneUndoableEntity(HatchPattern pattern, int count)
    {
        Run("RECT 0,0 10,10", "SELECT ALL", $"HATCH 2 0 {pattern} 1 1 Off");
        Assert.Equal(2, Drawing.Entities.Count);
        Assert.Equal(count, HatchGeometry.Strokes(Hatch).Count);
        Assert.False(Hatch.Hatch!.Associative);
        Assert.Equal(Hatch.Id, Assert.Single(_engine.Selection));
        Run("UNDO");
        Assert.Single(Drawing.Entities);
        Run("REDO");
        Assert.Equal(pattern, Hatch.Hatch!.Pattern);
    }

    [Fact]
    public async Task NativeFileKeepsHolesIslandsAndIndependentOrigin()
    {
        Run("RECT 0,0 40,40", "C 20,20 10", "C 20,20 3", "SELECT ALL", "HATCH 4 25 Steel -25 6");
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "hatch.dfdraw");
            var store = new ProjectStore();
            await store.SaveNewDrawingAsync(path, Drawing);
            _engine.SetDrawing(await store.LoadDrawingAsync(path));
            Assert.Equal(15, Drawing.FormatVersion);
            Assert.Equal(new CadPoint(-25, 6), Hatch.Points[0]);
            Assert.Equal(Drawing.Entities[1].Id, Hatch.Hatch!.Loops[1].SourceId);
            Assert.True(HatchGeometry.Contains(Hatch, new(20, 20)));
            Assert.False(HatchGeometry.Contains(Hatch, new(25, 20)));
            Assert.Equal(0, EntityGeometry.VisibleBounds(Drawing)!.Value.Left);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void OpenOrDegenerateBoundariesFailWithoutPartialChanges()
    {
        Run("PL 0,0 1,0 2,0 CLOSE", "SELECT ALL");
        Assert.False(_engine.Execute("HATCH").Success);
        Assert.Single(Drawing.Entities);
    }
}
