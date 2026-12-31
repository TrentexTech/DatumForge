using DatumForge.Core.Models;
using DatumForge.App.Output;
using DatumForge.App.ViewModels;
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VectorPdfKeepsPhysicalPagesMetadataTextAndLayerOrder(bool layered)
    {
        var drawing = Model();
        drawing.Entities.Clear();
        var layer = drawing.Layers[0];
        layer.Name = "Profile";
        layer.LineWeightMm = .5;
        var labels = new DrawingLayer { Name = "Lettering", Color = "#123456" };
        drawing.Layers.Add(labels);
        drawing.Entities.Add(new DrawingEntity
        {
            Kind = EntityKind.Rectangle,
            LayerId = layer.Id,
            Points = [new(-70, -34), new(70, -34), new(70, 34), new(-70, 34)]
        });
        drawing.Entities.Add(new DrawingEntity
        {
            Kind = EntityKind.Text,
            TextHeight = 7,
            LayerId = labels.Id,
            Text = "Mounting plate",
            Points = [new(-25, -4)]
        });
        foreach (var x in new[] { -55, 55 })
            foreach (var y in new[] { -20, 20 })
                drawing.Entities.Add(new DrawingEntity { LayerId = layer.Id, Kind = EntityKind.Circle, Points = [new(x, y)], Radius = 5 });
        var models = new Dictionary<Guid, DrawingDocument> { [drawing.Id] = drawing };
        var a = new PaperSheet { Name = "Mounting plate", Number = "MP-01", Material = "Steel", TitleBlock = true };
        var b = new PaperSheet { Name = "Detail", Paper = "Letter", Landscape = false };
        using var first = SheetScene.Create(a with { Viewports = [a.FullViewport(drawing.Id) with { Scale = 1 }] }, models, PaperColor.Color);
        using var second = SheetScene.Create(b with { Viewports = [b.FullViewport(drawing.Id) with { Rotation = 90 }] }, models);
        var folder = Environment.GetEnvironmentVariable("DATUMFORGE_OUTPUT_QA") ?? _root.FullName;
        var path = Path.Combine(folder, layered ? "layered.pdf" : "flat.pdf");
        SheetPdf.Save(path, [first, second], new("Sheet QA", "Designer", "Fixture", layered));
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(path, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.Equal(2, pdf.PageCount);
        Assert.Equal("Designer", pdf.Info.Author);
        Assert.Equal("Sheet QA", pdf.Info.Title);
        Assert.Equal(297, pdf.Pages[0].Width.Millimeter, 2);
        Assert.Equal(210, pdf.Pages[0].Height.Millimeter, 2);
        Assert.Equal(279.4, pdf.Pages[1].Height.Millimeter, 2);
        var groups = pdf.Internals.Catalog.Elements.GetDictionary("/OCProperties");
        if (layered)
        {
            Assert.Equal(3, groups!.Elements.GetArray("/OCGs")!.Elements.Count);
            var forms = pdf.Pages[0].Resources.Elements.GetDictionary("/XObject")!;
            var names = forms.Elements.Keys.Order().Select(key =>
                forms.Elements.GetDictionary(key)!.Elements.GetDictionary("/OC")!.Elements.GetString("/Name"));
            Assert.Equal(["Profile", "Lettering", "Profile", "Sheet frame"], names);
        }
        else Assert.Null(groups);
        var bytes = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path));
        Assert.Contains("/ToUnicode", bytes);
        Assert.Contains("/FontFile", bytes);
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
    public async Task SheetEditsAreStagedAndLockedViewsStayFixedAcrossPaperChanges()
    {
        using var owner = new MainViewModel(_store, new UserSettingsStore(_root.FullName));
        owner.NewTemporaryDrawing();
        var editor = new MainViewModel.SheetOutput(owner);
        editor.AddViewport();
        editor.UpdateViewport(editor.View with { Locked = true, Rotation = 20 });
        var fixedView = editor.View;
        editor.UpdatePaper(editor.Page with { Paper = "A3" });
        Assert.Equal(fixedView, editor.View);
        Assert.Throws<InvalidOperationException>(() => editor.UpdateViewport(fixedView with { Scale = 5 }));
        Assert.Throws<InvalidOperationException>(() => editor.RemoveViewport());
        Assert.Empty(owner.ActiveDrawing!.Sheets);
        Assert.False(owner.HasUnsavedWork);
        editor.Apply();
        Assert.True(owner.HasUnsavedWork);
        editor.AddSheet();
        Assert.Single(owner.ActiveDrawing.Sheets);
        owner.RequestSavePathAsync = _ => Task.FromResult<string?>(Path.Combine(_root.FullName, "New.dfdraw"));
        Assert.True(await owner.SaveActiveAsync());
        var reopened = await _store.LoadDrawingAsync(owner.SelectedDrawingTab!.SourcePath);
        Assert.True(reopened.Sheets.Single().Viewports[1].Locked);
    }

    internal sealed class CapturePrinter : ISheetPrinter
    {
        public List<string> Pages { get; } = [];
        public int Copies { get; private set; }
        public Task<string[]> PrintersAsync() => Task.FromResult<string[]>(["Plotter"]);
        public Task PrintAsync(IReadOnlyList<SheetScene> pages, string printer, int copies, string title)
        {
            Assert.Equal("Plotter", printer);
            Pages.AddRange(pages.Select(p => p.Sheet.Name));
            Copies = copies;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task PrintSelectionPresetsAndWholeProjectExportUseTheSamePageOrder()
    {
        var settings = new UserSettingsStore(_root.FullName);
        using var owner = new MainViewModel(_store, settings);
        await owner.CreateProjectAsync(_root.FullName, "Sheet test");
        owner.Commands.Execute("LINE 0,0 10,10");
        owner.AddDrawing("Part");
        owner.Commands.Execute("LINE 0,0 20,20");
        var editor = new MainViewModel.SheetOutput(owner);
        Assert.Equal(2, editor.Sheets.Count);
        var preset = new PrintPreset("Shop", "Plotter", PaperColor.Color, 100, 4, false);
        await editor.SavePresetAsync(preset);
        await owner.UpdateKeyBindingsAsync(owner.UserSettings.KeyBindings);
        Assert.Equal(preset, settings.Load().PrintPresets.Single());
        var printer = new CapturePrinter();
        var details = new PdfDetails("Project", "", "", false);
        await editor.OutputAsync([editor.Page], preset, details, null, printer);
        Assert.Equal(["Part"], printer.Pages);
        Assert.Equal(4, printer.Copies);
        var path = Path.Combine(_root.FullName, "Project.pdf");
        await editor.OutputAsync(editor.Sheets, preset, details, path, printer);
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(path, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.Equal(2, pdf.PageCount);
        Assert.Single(printer.Pages);
        Assert.Empty(owner.SelectedProjectTab!.Workspace!.Project.Sheets);
    }

    [Fact]
    public async Task PrinterJobsUsePhysicalMediaAndRejectInvalidRequestsBeforeSpooling()
    {
        var paper = new PaperSheet { Paper = "Letter" };
        Assert.Equal((850, 1100), SheetPrinter.PaperHundredths(paper));
        var custom = paper with { Paper = "Custom", CustomWidth = 160.5, CustomHeight = 330 };
        Assert.Equal(["-d", "Plotter A", "-n", "3", "-t", "Test sheet", "-o", "media=Custom.160.5x330mm",
            "-o", "print-scaling=none"], SheetPrinter.CupsArguments(custom, "Plotter A", 3, "Test sheet"));
        var printer = new SheetPrinter();
        await Assert.ThrowsAsync<InvalidOperationException>(() => printer.PrintAsync([], "Test", 1, "Empty"));
        var model = Model();
        using var scene = SheetScene.Create(paper with { Viewports = [paper.FullViewport(model.Id)] },
            new Dictionary<Guid, DrawingDocument> { [model.Id] = model });
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => printer.PrintAsync([scene], "Test", 0, "Invalid"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => printer.PrintAsync([scene], "", 1, "Missing"));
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
