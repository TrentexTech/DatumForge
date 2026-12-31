using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed partial class SheetOutputTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DatumForge.Sheets.");
    private readonly ProjectStore _store = new();
    public void Dispose() => _root.Delete(true);

    [Fact]
    public void PaperSizesMarginsAndViewportBoundsArePhysical()
    {
        foreach (var (name, dimensions) in PaperSheet.Sizes)
        {
            var paper = new PaperSheet { Paper = name, Left = 15, Bottom = 20 };
            var sheet = paper with { Viewports = [paper.FullViewport(Guid.NewGuid())] };
            sheet.Validate();
            Assert.Equal(dimensions.Height, sheet.Width);
            Assert.Equal(dimensions.Width, (sheet with { Landscape = false }).Width);
            Assert.Equal(sheet.Height - 30, sheet.Viewports.Single().Height, 8);
            Assert.Throws<InvalidDataException>(() => (sheet with { Right = 15 }).Validate());
            Assert.Throws<InvalidDataException>(() => (sheet with { Top = double.NaN }).Validate());
        }
    }

    [Fact]
    public async Task DrawingSheetsSurviveFirstSaveRecoveryAndDetachedCopies()
    {
        var path = Path.Combine(_root.FullName, "Detail.dfdraw");
        var drawing = ProjectStore.NewStandaloneDrawing();
        Assert.Equal(18, drawing.FormatVersion);
        var sheet = new PaperSheet { Paper = "Custom", CustomWidth = 160, CustomHeight = 340 };
        drawing.Sheets.Add(sheet with { Viewports = [sheet.FullViewport(drawing.Id) with { Scale = .5, Rotation = 30, Locked = true }] });
        await _store.SaveNewDrawingAsync(path, drawing);
        var loaded = await _store.LoadDrawingAsync(path);
        Assert.Equal(20, loaded.FormatVersion);
        Assert.Equal(340, loaded.Sheets.Single().Width);
        using (var writer = new DrawingRecoveryStore(_root.FullName)) await writer.WriteAsync(loaded);
        using var reader = new DrawingRecoveryStore(_root.FullName);
        var copy = ProjectStore.DetachedCopy(Assert.Single(await reader.RecoverAsync()));
        var viewport = copy.Sheets.Single().Viewports.Single();
        Assert.Equal(copy.Id, viewport.DrawingId);
        Assert.True(viewport.Locked);
        Assert.Equal(.5, viewport.Scale);
        Assert.Equal(30, viewport.Rotation);
    }

    [Fact]
    public async Task ProjectSheetsKeepDrawingReferencesAcrossProjectCopies()
    {
        var workspace = await _store.CreateAsync(_root.FullName, "Shop");
        var second = workspace.AddDrawing("Part");
        var sheet = new PaperSheet();
        workspace.Project.Sheets.Add(sheet with
        {
            Viewports = [sheet.FullViewport(workspace.Drawings.Keys.First()) with { Width = 100 },
                sheet.FullViewport(second.Id) with { X = 120, Width = 100, HiddenLayers = [second.Layers[0].Id] }]
        });
        await _store.SaveAsync(workspace);
        var saved = await _store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Equal(2, saved.Project.FormatVersion);
        var copy = await _store.SaveProjectCopyAsync(DocumentSnapshot.Capture(saved), Path.Combine(_root.FullName, "Copy.dfproj"));
        var views = copy.Project.Sheets.Single().Viewports;
        Assert.All(views, view => Assert.Contains(view.DrawingId, copy.Drawings.Keys));
        Assert.Contains(second.Layers[0].Id, views[1].HiddenLayers);
        Assert.NotEqual(views[0].DrawingId, views[1].DrawingId);
    }
}
