using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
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
            Assert.Equal(DrawingDocument.CurrentFormatVersion, Drawing.FormatVersion);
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

    [Fact]
    public void BoundaryEditsReclipTheHatchInTheSameUndoStep()
    {
        Run("RECT 0,0 30,30", "C 15,15 2", "SELECT ALL", "HATCH 3 0", "SELECT #002", "SET RADIUS 6");
        Assert.False(HatchGeometry.Contains(Hatch, new(19, 15)));
        Run("UNDO");
        Assert.True(HatchGeometry.Contains(Hatch, new(19, 15)));
        Run("REDO", "SELECT #002", "MOVE 0,0 8,0");
        Assert.True(HatchGeometry.Contains(Hatch, new(15, 15)));
        Run("SELECT #002", "ERASE");
        Assert.False(Hatch.Hatch!.Associative);
        Assert.False(HatchGeometry.Contains(Hatch, new(23, 15)));
        Run("UNDO");
        Assert.True(Hatch.Hatch!.Associative);
    }

    [Fact]
    public void HatchPropertiesPreviewPrivatelyAndReattachmentRefreshesTheBoundary()
    {
        Run("RECT 0,0 30,20", "SELECT ALL", "HATCH");
        Assert.True(_engine.PreviewProperty("PATTERN", "Solid", out var preview).Success);
        Assert.Equal(HatchPattern.Solid, Assert.Single(preview).Hatch!.Pattern);
        Assert.Equal(HatchPattern.Parallel, Hatch.Hatch!.Pattern);
        Run("SET ANGLE 30", "SET SPACING 4", "SET ORIGINX 5", "SET PATTERN Steel", "SET ASSOCIATIVE Off");
        Assert.Equal(5, Hatch.Points[0].X);
        Assert.Equal(30, Hatch.Hatch.Angle);
        Assert.Equal(4, Hatch.Hatch.Spacing);
        Assert.False(_engine.Execute("SET SPACING 0").Success);
        Run("SELECT #001", "SET WIDTH 50");
        Assert.False(HatchGeometry.Contains(Hatch, new(42, 10)));
        Run("SELECT LAST", "SET ASSOCIATIVE On");
        Assert.True(HatchGeometry.Contains(Hatch, new(42, 10)));
    }

    [Fact]
    public void CopiesRelinkOnlyWithinTheCopiedGroup()
    {
        Run("C 0,0 9", "SELECT ALL", "HATCH", "SELECT ALL", "COPY 0,0 40,0");
        Assert.Equal(Drawing.Entities[2].Id, Drawing.Entities[3].Hatch!.Loops[0].SourceId);
        Run("SELECT #003", "SET RADIUS 15");
        Assert.Equal(15, HatchGeometry.Contours(Drawing.Entities[3]).Single().Radius);
        Assert.Equal(9, HatchGeometry.Contours(Drawing.Entities[1]).Single().Radius);
        Run("SELECT #002", "COPY 0,0 0,20");
        Assert.False(Drawing.Entities.Last().Hatch!.Associative);
        Run("SELECT #002", "MOVE 0,0 0,30");
        Assert.False(Drawing.Entities[1].Hatch!.Associative);
    }

    [Theory]
    [InlineData("Solid")]
    [InlineData("Crosshatch")]
    public void SvgRetainsEditableHatchAndMapsSourcesIntoTheDestination(string pattern)
    {
        Run("RECT 0,0 40,40", "C 20,20 5", "SELECT ALL", $"HATCH 3 35 {pattern} 1 4");
        var svg = SvgDrawingExporter.Create(Drawing);
        Assert.Contains(pattern == "Solid" ? "fill-rule=\"evenodd\"" : "<line ", svg.ToString());
        var imported = SvgDrawingImporter.Parse(svg.ToString()).Drawing;
        var destination = new DrawingDocument { Layers = [new DrawingLayer()] };
        _engine.SetDrawing(destination);
        Assert.True(_engine.ImportGeometry(imported).Success);
        Assert.Equal(3, Drawing.Entities.Count);
        Assert.Equal(pattern, Hatch.Hatch!.Pattern.ToString());
        Assert.True(Hatch.Hatch.Associative);
        if (pattern == "Solid") Assert.Same(Drawing.Entities[0], Hatch);
        var hole = Drawing.Entities.Single(e => e.Kind == EntityKind.Circle);
        Assert.Equal(hole.Id, Hatch.Hatch.Loops[1].SourceId);
        _engine.SetSelection([hole.Id]);
        Run("SET RADIUS 7");
        Assert.False(HatchGeometry.Contains(Hatch, new(26, 20)));
        var inches = SvgDrawingImporter.Parse(svg.ToString(), DrawingUnits.Inches).Drawing;
        Assert.Equal(3 / 25.4, inches.Entities.Single(e => e.Kind == EntityKind.Hatch).Hatch!.Spacing, 8);
    }

    [Fact]
    public void MissingSvgBoundariesDetachWithoutLosingGeometry()
    {
        Run("C 0,0 5", "SELECT ALL", "HATCH");
        var svg = SvgDrawingExporter.Create(Drawing);
        svg.Descendants().Single(e => e.Name.LocalName == "circle").Remove();
        var copy = Assert.Single(SvgDrawingImporter.Parse(svg.ToString()).Drawing.Entities);
        Assert.False(copy.Hatch!.Associative);
        Assert.True(HatchGeometry.Contains(copy, default));
        svg.Descendants().Single(e => e.Attribute("data-hatch") != null).SetAttributeValue("data-loops", "invalid");
        Assert.Throws<InvalidDataException>(() => SvgDrawingImporter.Parse(svg.ToString()));
    }

    [Fact]
    public void PickRegionUsesInnermostVisibleOutlineAndNestedIslands()
    {
        Run("RECT 0,0 40,20", "C 10,10 5", "C 10,10 2", "C 39,5 3", "RECT 60,0 100,20", "C 5,5 1");
        var hidden = new DrawingLayer { IsVisible = false };
        Drawing.Layers.Add(hidden);
        Drawing.Entities[^1].LayerId = hidden.Id;
        Assert.Equal(Drawing.Entities.Take(3), HatchGeometry.PickRegion(Drawing, new(5, 5)));
        Assert.Equal(Drawing.Entities.Skip(1).Take(2), HatchGeometry.PickRegion(Drawing, new(14, 10)));
        Assert.Equal(Drawing.Entities[2], Assert.Single(HatchGeometry.PickRegion(Drawing, new(10, 10))));
        Assert.Empty(HatchGeometry.PickRegion(Drawing, new(50, 10)));
    }

    [Fact]
    public void StrokeCacheTracksOriginEditsTransformsAndUndo()
    {
        Run("RECT 0,0 20,20", "SELECT ALL", "HATCH 4 0");
        var rows = HatchGeometry.Strokes(Hatch);
        Assert.Same(rows, HatchGeometry.Strokes(Hatch));
        Run("SET ORIGINY 11");
        Assert.Equal(rows[0].Start.Y + 1, HatchGeometry.Strokes(Hatch)[0].Start.Y, 8);
        Run("UNDO");
        Assert.Equal(rows, HatchGeometry.Strokes(Hatch));
        var all = Drawing.Entities.Select(e => e.Id).ToArray();
        var journal = new DrawingEditJournal();
        Assert.Equal(2, journal.Scale(Drawing, all, new(1, 0), new(2, 0), default(CadPoint)));
        Assert.True(Hatch.Hatch!.Associative);
        Assert.Equal(8, Hatch.Hatch.Spacing);
        Assert.Equal(2 * rows[0].Start.Y, HatchGeometry.Strokes(Hatch)[0].Start.Y, 8);
        Assert.Equal(2, journal.Rotate(Drawing, all, new(1, 0), new(0, 1), default(CadPoint)));
        Assert.Equal(90, Hatch.Hatch.Angle, 8);
        Assert.Equal(-2 * rows[0].Start.Y, HatchGeometry.Strokes(Hatch)[0].Start.X, 8);
        var report = _engine.Execute("INSPECT").Message;
        Assert.Contains("Parallel", report);
        Assert.Contains("Associative", report);
    }

    [Fact]
    public async Task BrokenHatchMetadataFailsBeforeRendering()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """{"formatVersion":15,"entities":[{"kind":"hatch","points":[]}]}""");
            await Assert.ThrowsAsync<InvalidDataException>(() => new ProjectStore().LoadDrawingAsync(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SpatialQueriesCoverEveryQuadrantOfACircularHatch()
    {
        Run("C 0,0 20", "SELECT ALL", "HATCH 3 45 Solid");
        var index = new DrawingSpatialIndex();
        foreach (var p in new CadPoint[] { new(-9, 9), new(-9, -9), new(9, -9), new(9, 9) })
            Assert.Same(Hatch, EntityHitTester.HitTest(Drawing, p, .1, index));
    }
}
