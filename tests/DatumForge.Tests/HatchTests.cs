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

    [Fact]
    public void HitTestingRespectsHolesOriginAndBoundaryPriority()
    {
        Run("RECT 0,0 20,20", "C 10,10 4", "SELECT ALL", "HATCH 3 0 Solid -200 -200");
        Assert.Same(Hatch, EntityHitTester.HitTest(Drawing, new(5, 5), .1));
        Assert.Null(EntityHitTester.HitTest(Drawing, new(10, 10), .1));
        Assert.Same(Drawing.Entities[0], EntityHitTester.HitTest(Drawing, new(0, 7), .1));
        Assert.Contains(Hatch.Id, EntityRectangleSelector.Select(Drawing, new(3, 3), new(5, 5), true));
        Assert.DoesNotContain(Hatch.Id, EntityRectangleSelector.Select(Drawing, new(9, 9), new(11, 11), true));
        Assert.Contains(Hatch.Id, EntityRectangleSelector.Select(Drawing, new(-1, -1), new(21, 21), false));
        Run("EXPLODE");
        Assert.Equal(4, Drawing.Entities.Select(e => e.Id).Distinct().Count());
        Run("UNDO");
        Assert.Equal(HatchPattern.Solid, Hatch.Hatch!.Pattern);
    }

    [Fact]
    public void PatternCanBeSelectedExplodedAndRestored()
    {
        Run("RECT 0,0 10,10", "SELECT ALL", "HATCH 2 0");
        var id = Hatch.Id;
        Assert.Same(Hatch, EntityHitTester.HitTest(Drawing, new(4, 5), .1));
        Assert.Null(EntityHitTester.HitTest(Drawing, new(4, 6), .1));
        Run("EXPLODE");
        Assert.Equal(6, Drawing.Entities.Count);
        Assert.All(Drawing.Entities.Skip(1), e => Assert.Equal(EntityKind.Line, e.Kind));
        Run("UNDO");
        Assert.Equal(id, Hatch.Id);
        Run("SELECT LAST", "ERASE");
        Assert.Single(Drawing.Entities);
        Run("UNDO");
        Assert.Equal(id, Hatch.Id);
    }
}
