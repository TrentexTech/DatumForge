using DatumForge.Core.Models;
using DatumForge.App.Output;
using SkiaSharp;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed partial class SheetOutputTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DatumForge.Sheets.");
    private readonly ProjectStore _store = new();
    public void Dispose() => _root.Delete(true);

    private static DrawingDocument Model()
    {
        var drawing = ProjectStore.NewStandaloneDrawing();
        drawing.Name = "Flange";
        var layer = drawing.Layers.Single();
        layer.Color = "#D02040";
        layer.LineWeightMm = 1;
        drawing.Entities.Add(new DrawingEntity { Kind = EntityKind.Line, LayerId = layer.Id, Points = [new(-100, 0), new(100, 0)] });
        return drawing;
    }

    [Fact]
    public void RenderClipsRotatesAndKeepsPhysicalWeightsIndependentOfModelScale()
    {
        var model = Model();
        var drawings = new Dictionary<Guid, DrawingDocument> { [model.Id] = model };
        var page = new PaperSheet();
        var view = page.FullViewport(model.Id) with { X = 20, Y = 20, Width = 60, Height = 60, Scale = 2 };
        var second = view with { X = 100, Rotation = 90, Scale = .5 };
        var sheet = page with { Viewports = [view, second] };
        using var scene = SheetScene.Create(sheet, drawings, PaperColor.Color);
        using var image = scene.Raster(4);
        Assert.Equal(SKColors.White, image.GetPixel(79, 200));
        Assert.Equal(SKColor.Parse("#D02040"), image.GetPixel(120, 200));
        Assert.Equal(SKColors.White, image.GetPixel(320, 200));
        Assert.Equal(4, Enumerable.Range(180, 40).Count(y => image.GetPixel(120, y) != SKColors.White));
        Assert.Equal(4, Enumerable.Range(500, 40).Count(x => image.GetPixel(x, 120) != SKColors.White));
        using var gray = SheetScene.Create(sheet, drawings, PaperColor.Grayscale);
        using var sample = gray.Raster(2);
        var pixel = sample.GetPixel(100, 100);
        Assert.Equal(pixel.Red, pixel.Green);
        Assert.InRange(pixel.Blue, (byte)1, (byte)254);
        using var hidden = SheetScene.Create(page with { Viewports = [view with { HiddenLayers = [model.Layers[0].Id] }] }, drawings);
        Assert.Empty(hidden.Runs);
        Assert.True(model.Layers[0].IsVisible);
    }

    [Fact]
    public void SheetDesignerTitleBlockDoesNotEditTheDrawing()
    {
        var drawing = Model();
        var paper = new PaperSheet { TitleBlock = true };
        var sheet = paper with { Viewports = [paper.FullViewport(drawing.Id)] };
        using var scene = SheetScene.Create(sheet, new Dictionary<Guid, DrawingDocument> { [drawing.Id] = drawing });
        Assert.Equal("Sheet frame", scene.Runs.Last().Name);
        Assert.Single(drawing.Entities);
        Assert.Single(drawing.Layers);
        Assert.True(scene.Scales.Single() > 0);
    }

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
