using DatumForge.App.ViewModels;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class MainViewModelTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"DatumForge.ViewModelTests.{Guid.NewGuid():N}");

    [Fact]
    public async Task SavedTypographyOnlySeedsNewDrawingsAndSurvivesFirstSave()
    {
        var store = new ProjectStore();
        var settings = new UserSettingsStore(Path.Combine(_directory, "settings"));
        using var owner = new MainViewModel(store, settings);
        owner.NewTemporaryDrawing();
        var before = owner.ActiveDrawing!;
        var preferences = new TypographyPreferences
        {
            InterfaceFont = "Local Sans",
            InterfaceSize = 14,
            CommandFont = "Inter",
            CommandSize = 16,
            Drawing = new("JetBrains Mono", 5)
        };
        var dialog = new SettingsViewModel(owner) { Typography = preferences };
        Assert.True(dialog.HasChanges);
        Assert.Equal(new TypographyPreferences(), owner.UserSettings.Preferences.Typography);
        Assert.True(await dialog.SaveAsync());
        Assert.False(dialog.HasChanges);
        Assert.Equal(preferences, settings.Load().Preferences.Typography);
        Assert.Equal("osifont", before.LetteringFont);
        Assert.Equal(3.5, before.DimensionStyle.LabelHeightMm);

        static void Check(DrawingDocument drawing)
        {
            Assert.Equal("JetBrains Mono", drawing.LetteringFont);
            Assert.Equal(5, drawing.DimensionStyle.LabelHeightMm);
        }
        owner.NewTemporaryDrawing();
        Check(owner.ActiveDrawing!);
        var path = Path.Combine(_directory, "Drawing.dfdraw");
        await store.SaveNewDrawingAsync(path, owner.ActiveDrawing!);
        var reopened = await store.LoadDrawingAsync(path);
        Check(reopened);
        await owner.CreateStandaloneDrawingAsync(Path.Combine(_directory, "Standalone.dfdraw"));
        Check(owner.ActiveDrawing!);
        await owner.CreateProjectInNewFolderAsync(_directory, "Workshop", "Base", new ProjectSettings());
        Check(owner.ActiveDrawing!);
        Check((await store.LoadProjectAsync(owner.SelectedProjectTab!.Workspace!.ProjectFilePath)).Drawings.Single().Value);
        Assert.True(owner.AddDrawing("Part"));
        Check(owner.ActiveDrawing!);
        Check(owner.SelectedProjectTab.Workspace.ImportDrawing(reopened));
    }

    [Fact]
    public async Task RecentFilesWriteFailureDoesNotReportProjectCreationAsFailed()
    {
        Directory.CreateDirectory(_directory);
        var settings = Path.Combine(_directory, "settings");
        await File.WriteAllTextAsync(settings, "occupied");
        using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(settings));
        await owner.CreateProjectInNewFolderAsync(_directory, "Workshop", "Plate", new ProjectSettings());
        Assert.Equal("Plate", owner.ActiveDrawing!.Name);
        Assert.True(File.Exists(owner.SelectedProjectTab!.Workspace!.ProjectFilePath));
        Assert.Contains("Created Workshop but could not save recent files", owner.StatusText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExportSvgUsesActiveModelWithoutSavingOrChangingTheView(bool standalone)
    {
        Directory.CreateDirectory(_directory);
        using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));
        Assert.False(owner.ExportSvgCommand.CanExecute(null));
        if (standalone) owner.NewTemporaryDrawing();
        else await owner.CreateProjectAsync(Path.Combine(_directory, "project"), "Workshop");
        Assert.True(owner.ExportSvgCommand.CanExecute(null));
        var tab = owner.SelectedDrawingTab!;
        var revision = tab.Document.Revision;
        var path = Path.Combine(_directory, "Sheet.SVG");
        var source = tab.SourcePath;
        string? suggestion = null;
        owner.RequestSvgPathAsync = name =>
        {
            suggestion = name;
            return Task.FromResult<string?>(path);
        };
        await owner.ExportSvgCommand.ExecuteAsync(null);
        Assert.Null(suggestion);
        Assert.Contains("No geometry", owner.StatusText);
        owner.RunScript("LINE 0,0 100,0\nCIRCLE 2000,0 10\nSELECT #001");
        owner.SelectedLayout!.Zoom = 20;
        owner.SelectedLayout.Pan = new(25, 30);
        await owner.ExportSvgCommand.ExecuteAsync(null);
        Assert.Equal(tab.Name + ".svg", suggestion);
        Assert.Contains("Sheet.SVG", owner.StatusText);
        var xml = System.Xml.Linq.XDocument.Load(path);
        Assert.Single(xml.Descendants(), x => x.Name.LocalName == "line");
        Assert.Single(xml.Descendants(), x => x.Name.LocalName == "circle");
        Assert.Equal(source, tab.SourcePath);
        Assert.Equal(standalone, tab.IsTemporary);
        Assert.True(owner.HasUnsavedWork);
        Assert.Equal(revision, tab.Document.Revision);
        Assert.Equal(20, owner.SelectedLayout.Zoom);
        Assert.Equal(new CadPoint(25, 30), owner.SelectedLayout.Pan);
        Assert.True(owner.HasSelection);
        owner.UndoCommand.Execute(null);
        Assert.Empty(tab.Document.Entities);
    }

    [Fact]
    public async Task ExportSvgHandlesCancellationTabChangesAndWrongExtensions()
    {
        using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(_directory));
        owner.NewTemporaryDrawing();
        owner.RunScript("LINE 0,0 10,20");
        var first = owner.SelectedDrawingTab;
        var path = Path.Combine(_directory, "drawing.svg");
        owner.RequestSvgPathAsync = _ => Task.FromResult<string?>(null);
        await owner.ExportSvgCommand.ExecuteAsync(null);
        Assert.Contains("cancelled", owner.StatusText);
        owner.RequestSvgPathAsync = _ => Task.FromResult<string?>(path + ".dfdraw");
        await owner.ExportSvgCommand.ExecuteAsync(null);
        Assert.Contains("Could not export SVG", owner.StatusText);
        Assert.False(File.Exists(path + ".dfdraw"));
        owner.RequestSvgPathAsync = _ =>
        {
            owner.NewTemporaryDrawing();
            return Task.FromResult<string?>(path);
        };
        await owner.ExportSvgCommand.ExecuteAsync(null);
        Assert.Contains("cancelled", owner.StatusText);
        Assert.False(File.Exists(path));
        Assert.True(first!.IsDirty);
    }

    [Fact]
    public async Task ProjectDrawingsKeepTheirOwnLayersLayoutsAndHistoryAcrossTabSwitches()
    {
        var store = new ProjectStore();
        var settings = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var owner = new MainViewModel(store, settings);
        Assert.False(owner.AddDrawing("No project"));
        await owner.CreateProjectAsync(Path.Combine(_directory, "workshop"), "Workshop");
        var project = owner.SelectedProjectTab!;
        var first = Assert.Single(owner.DrawingTabs);
        Assert.False(owner.AddDrawing("  DRAWING 1  "));
        Assert.False(owner.HasUnsavedWork);
        var line = new DrawingEntity { LayerId = owner.ActiveLayer!.Layer.Id, Points = [new(0, 0), new(10, 0)] };
        first.Document.Entities.Add(line);
        owner.RecordEntityCreated(line);
        owner.AddLayoutCommand.Execute(null);
        var detail = owner.SelectedLayout!;
        detail.GridSpacing = 3;
        detail.Zoom = 2.5;
        owner.UpdateSelection([line.Id]);
        Assert.True(owner.AddDrawing(" Section A "));
        var second = owner.SelectedDrawingTab!;
        Assert.Equal("Section A", second.Title);
        Assert.False(second.IsStandalone);
        Assert.False(owner.HasSelection);
        Assert.Empty(second.Document.Entities);
        Assert.False(owner.UndoCommand.CanExecute(null));
        Assert.Equal(second.Document.Id, Assert.Single(owner.Layouts).ActiveDrawingId);
        Assert.Equal(1, owner.SelectedLayout!.Zoom);
        owner.AddLayerCommand.Execute(null);
        var secondLayerId = owner.ActiveLayer!.Layer.Id;
        owner.SelectedDrawingTab = first;
        Assert.Same(detail, owner.SelectedLayout);
        Assert.Equal(2, owner.Layouts.Count);
        Assert.Equal(2.5, owner.SelectedLayout.Zoom);
        Assert.Equal(line.LayerId, Assert.Single(owner.Layers).Layer.Id);
        owner.UndoCommand.Execute(null);
        Assert.Empty(first.Document.Entities);
        owner.RedoCommand.Execute(null);
        owner.SelectedDrawingTab = second;
        Assert.Equal(secondLayerId, owner.ActiveLayer!.Layer.Id);
        await owner.CreateProjectAsync(Path.Combine(_directory, "other"), "Other");
        Assert.Single(owner.DrawingTabs);
        owner.SelectedProjectTab = project;
        Assert.Same(second, owner.SelectedDrawingTab);
        Assert.True(owner.HasUnsavedWork);
        await owner.SaveCommand.ExecuteAsync(null);
        Assert.False(owner.HasUnsavedWork);

        var reopened = new MainViewModel(store, settings);
        await reopened.OpenProjectAsync(project.Workspace!.ProjectFilePath);
        Assert.Equal(["Drawing 1", "Section A"], reopened.DrawingTabs.Select(tab => tab.Title));
        Assert.Equal(line.Id, Assert.Single(reopened.ActiveDrawing!.Entities).Id);
        Assert.Equal(3, reopened.Layouts[1].GridSpacing);
        await reopened.OpenDrawingAsync(second.SourcePath);
        Assert.Equal(2, reopened.DrawingTabs.Count);
        Assert.Same(reopened.DrawingTabs[1], reopened.SelectedDrawingTab);
        Assert.Equal(secondLayerId, reopened.ActiveLayer!.Layer.Id);
        Assert.Equal(second.Document.Id, Assert.Single(reopened.Layouts).ActiveDrawingId);
        Assert.False(reopened.HasUnsavedWork);
    }

    [Fact]
    public async Task ImportDrawingPreservesContentAndSavesIndependentProjectFiles()
    {
        var store = new ProjectStore();
        using var owner = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await owner.CreateProjectAsync(_directory, "Workshop");
        var workspace = owner.SelectedProjectTab!.Workspace!;
        var path = Path.Combine(_directory, "drawings", "Detail.dfdraw");
        var source = await store.CreateStandaloneDrawingAsync(path);
        var layer = new DrawingLayer { Name = "Axes", Color = "#33BB99", LineType = CadLineType.Center, LineWeightMm = 0.7 };
        source.Layers[0].IsLocked = true;
        source.Layers.Add(layer);
        source.ActiveLayerId = layer.Id;
        source.Units = DrawingUnits.Inches;
        source.Entities.Add(new DrawingEntity { LayerId = layer.Id, Points = [new(1, 2), new(3, 4)] });
        await store.SaveDrawingAsync(path, source);
        var original = await File.ReadAllBytesAsync(path);

        Assert.True(await owner.ImportDrawingAsync(path));
        var tab = owner.SelectedDrawingTab!;
        Assert.False(tab.IsStandalone);
        Assert.Equal("Detail", tab.Title);
        Assert.NotEqual(source.Id, tab.Document.Id);
        Assert.Equal(workspace.Project.Id, tab.Document.ProjectId);
        Assert.Equal(0, tab.Document.Revision);
        Assert.Equal(layer.Id, owner.ActiveLayer!.Layer.Id);
        Assert.Equal(tab.Document.Id, Assert.Single(owner.Layouts).ActiveDrawingId);
        Assert.Equal("Model", owner.SelectedLayout!.Name);
        Assert.Equal(1, owner.EntityCount);
        Assert.True(owner.HasUnsavedWork);
        Assert.Empty(owner.RecentDrawings);
        Assert.NotEqual(path, tab.SourcePath);
        Assert.False(File.Exists(tab.SourcePath));
        Assert.Single((await store.LoadProjectAsync(workspace.ProjectFilePath)).Drawings);

        Assert.True(await owner.ImportDrawingAsync(path));
        Assert.Equal("Detail (2)", owner.SelectedDrawingTab!.Title);
        Assert.NotEqual(tab.Document.Id, owner.ActiveDrawing!.Id);
        Assert.NotEqual(tab.SourcePath, owner.SelectedDrawingTab.SourcePath);
        Assert.True(await owner.SaveAllUnsavedWorkAsync());
        Assert.False(owner.HasUnsavedWork);
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
        var reopened = await store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Equal(3, reopened.Drawings.Count);
        var copy = reopened.Drawings[tab.Document.Id];
        Assert.Equal(1, copy.Revision);
        Assert.Equal(DrawingUnits.Inches, copy.Units);
        Assert.Equal(layer.Id, copy.ActiveLayerId);
        Assert.True(copy.Layers[0].IsLocked);
        Assert.Equal(layer.Color, copy.Layers[1].Color);
        Assert.Equal(layer.LineType, copy.Layers[1].LineType);
        Assert.Equal(layer.LineWeightMm, copy.Layers[1].LineWeightMm);
        var line = Assert.Single(copy.Entities);
        Assert.Equal(layer.Id, line.LayerId);
        Assert.Equal(source.Entities[0].Points, line.Points);
    }

    [Fact]
    public async Task ImportDrawingCopiesOpenEditsWithoutSharingUndoOrSavingTheOriginal()
    {
        var store = new ProjectStore();
        using var owner = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        var path = Path.Combine(_directory, "drawing 1.dfdraw");
        await owner.CreateStandaloneDrawingAsync(path);
        var source = owner.SelectedDrawingTab!;
        var line = new DrawingEntity { LayerId = owner.ActiveLayer!.Layer.Id, Points = [new(0, 0), new(10, 0)] };
        source.Document.Entities.Add(line);
        owner.RecordEntityCreated(line);
        await owner.CreateProjectAsync(Path.Combine(_directory, "workshop"), "Workshop");
        Assert.True(await owner.ImportDrawingAsync(path));
        var copy = owner.ActiveDrawing!;
        Assert.Equal("drawing 1 (2)", copy.Name);
        Assert.False(owner.UndoCommand.CanExecute(null));
        Assert.NotSame(source.Document.Layers[0], copy.Layers[0]);
        var imported = Assert.Single(copy.Entities);
        Assert.NotSame(line.Points, imported.Points);
        owner.ApplyTransform(DatumForge.Core.Editing.EntityTransformKind.Move, [imported.Id], new(0, 0), new(2, 3));
        Assert.Equal(new CadPoint(2, 3), imported.Points[0]);
        Assert.Equal(new CadPoint(0, 0), line.Points[0]);
        await owner.SaveCommand.ExecuteAsync(null);
        Assert.True(source.IsDirty);
        Assert.Empty((await store.LoadDrawingAsync(path)).Entities);
        await owner.OpenDrawingAsync(path);
        Assert.Same(source, owner.SelectedDrawingTab);
        owner.UndoCommand.Execute(null);
        Assert.Empty(source.Document.Entities);
        Assert.Single(copy.Entities);
    }

    [Fact]
    public async Task ImportDrawingDistinguishesTheCopyFromAStandaloneTabInTheSameProject()
    {
        var store = new ProjectStore();
        using var owner = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await owner.CreateProjectAsync(_directory, "Workshop");
        var path = Path.Combine(_directory, "Detail.dfdraw");
        await store.CreateStandaloneDrawingAsync(path);
        await owner.OpenDrawingAsync(path);
        var original = owner.SelectedDrawingTab!;
        Assert.True(await owner.ImportDrawingAsync(path));
        Assert.Equal(["Drawing 1", "Detail", "Detail (2)"], owner.DrawingTabs.Select(tab => tab.Title));
        Assert.False(owner.SelectedDrawingTab!.IsStandalone);
        Assert.True(original.IsStandalone);
        Assert.Null(original.Document.ProjectId);
        Assert.Equal(2, owner.SelectedProjectTab!.Workspace!.Project.Drawings.Count);
    }

    [Fact]
    public async Task FailedImportsLeaveTheProjectAndSelectionUntouched()
    {
        using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));
        var path = Path.Combine(_directory, "Bad.dfdraw");
        Assert.False(await owner.ImportDrawingAsync(path));
        Assert.Contains("Open a project", owner.StatusText);
        await owner.CreateProjectAsync(_directory, "Workshop");
        var workspace = owner.SelectedProjectTab!.Workspace!;
        var first = owner.SelectedDrawingTab!;
        var layout = owner.SelectedLayout;
        Assert.False(await owner.ImportDrawingAsync(first.SourcePath));
        Assert.Contains("belongs to a project", owner.StatusText);
        Assert.False(await owner.ImportDrawingAsync(workspace.ProjectFilePath));
        Assert.False(await owner.ImportDrawingAsync(path));
        foreach (var json in new[] { "{", "{}", """{"formatVersion":999}""", """{"layers":[{}],"entities":[{}]}""" })
        {
            await File.WriteAllTextAsync(path, json);
            Assert.False(await owner.ImportDrawingAsync(path));
            Assert.Contains("Could not import", owner.StatusText);
        }
        Assert.Same(first, owner.SelectedDrawingTab);
        Assert.Same(layout, owner.SelectedLayout);
        Assert.Single(owner.DrawingTabs);
        Assert.Single(workspace.Project.Drawings);
        Assert.Single(workspace.Drawings);
        Assert.Single(workspace.Project.Layouts);
        Assert.False(owner.HasUnsavedWork);
    }

    [Fact]
    public async Task NewDrawingDoesNotOverwriteAFileCreatedBeforeTheFirstProjectSave()
    {
        var store = new ProjectStore();
        var owner = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await owner.CreateProjectAsync(Path.Combine(_directory, "workshop"), "Workshop");
        Assert.True(owner.AddDrawing("Detail"));
        var path = owner.SelectedDrawingTab!.SourcePath;
        await File.WriteAllTextAsync(path, "existing file");
        await owner.SaveCommand.ExecuteAsync(null);
        Assert.True(owner.HasUnsavedWork);
        Assert.Contains("already exists", owner.StatusText);
        Assert.Equal("existing file", await File.ReadAllTextAsync(path));
        var workspace = owner.SelectedProjectTab!.Workspace!;
        Assert.Single((await store.LoadProjectAsync(workspace.ProjectFilePath)).Drawings);
        File.Move(path, path + ".bak");
        Assert.True(await owner.SaveAllUnsavedWorkAsync());
        Assert.Equal(2, (await store.LoadProjectAsync(workspace.ProjectFilePath)).Drawings.Count);
    }

    [Fact]
    public async Task ProjectChangesAreTrackedAndSaveAllClearsDirtyState()
    {
        var store = new ProjectStore();
        var workspace = await store.CreateAsync(Path.Combine(_directory, "project"), "Workshop");
        var viewModel = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await viewModel.OpenProjectAsync(workspace.ProjectFilePath);

        viewModel.AddLayerCommand.Execute(null);

        Assert.True(viewModel.HasUnsavedWork);
        Assert.Contains("Workshop", viewModel.UnsavedWorkSummary, StringComparison.Ordinal);
        Assert.True(await viewModel.SaveAllUnsavedWorkAsync());
        Assert.False(viewModel.HasUnsavedWork);
        var loaded = await store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Equal(2, Assert.Single(loaded.Drawings.Values).Layers.Count);
    }

    [Fact]
    public async Task CurrentLayerIsSavedPerDrawingAndSelectionAloneMarksItDirty()
    {
        var store = new ProjectStore();
        var owner = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        var workspace = await store.CreateAsync(Path.Combine(_directory, "layers"), "Layers");
        await owner.OpenProjectAsync(workspace.ProjectFilePath);
        var projectTab = owner.SelectedDrawingTab!;
        var first = Assert.Single(owner.Layers);
        Assert.Same(first, owner.ActiveLayer);
        first.ActivateCommand.Execute(null);
        Assert.False(owner.HasUnsavedWork);
        owner.AddLayerCommand.Execute(null);
        var added = owner.Layers[1];
        Assert.Same(added, owner.ActiveLayer);
        Assert.True(await owner.SaveAllUnsavedWorkAsync());
        var saved = await store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Equal(added.Layer.Id, Assert.Single(saved.Drawings.Values).ActiveLayerId);

        var standalonePath = Path.Combine(_directory, "detail.dfdraw");
        var standalone = new DrawingDocument { Layers = [new DrawingLayer(), new DrawingLayer { Name = "Walls" }] };
        await store.SaveDrawingAsync(standalonePath, standalone);
        await owner.OpenDrawingAsync(standalonePath);
        var standaloneTab = owner.SelectedDrawingTab!;
        Assert.False(owner.HasUnsavedWork);
        owner.Layers[1].ActivateCommand.Execute(null);
        Assert.True(owner.HasUnsavedWork);
        owner.SelectedDrawingTab = projectTab;
        Assert.Same(added.Layer, owner.ActiveLayer!.Layer);
        owner.Layers[0].ActivateCommand.Execute(null);
        owner.SelectedDrawingTab = standaloneTab;
        Assert.Equal("Walls", owner.ActiveLayer!.Name);
        Assert.True(await owner.SaveAllUnsavedWorkAsync());
        Assert.Equal(standalone.Layers[1].Id, (await store.LoadDrawingAsync(standalonePath)).ActiveLayerId);
        saved = await store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Equal(first.Layer.Id, Assert.Single(saved.Drawings.Values).ActiveLayerId);
    }

    [Fact]
    public async Task DeleteLayerWithoutADestinationRequiresExplicitObjectRemoval()
    {
        var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));
        await owner.CreateProjectAsync(Path.Combine(_directory, "project"), "Layers");
        owner.AddLayerCommand.Execute(null);
        owner.Layers[0].IsLocked = true;
        var source = owner.Layers[1];
        var drawing = owner.ActiveDrawing!;
        drawing.Entities.Add(new DrawingEntity { LayerId = source.Layer.Id });
        var deletion = new LayerDeletionViewModel(owner, source);
        Assert.False(deletion.CanConfirm);
        Assert.False(deletion.TryDelete());
        Assert.Single(drawing.Entities);

        deletion.DeleteObjects = true;
        Assert.True(deletion.TryDelete());
        Assert.Null(owner.ActiveLayer);
        Assert.Empty(drawing.Entities);
        owner.AddLayerCommand.Execute(null);
        Assert.Equal(source.Name, owner.ActiveLayer!.Name);
        owner.UndoCommand.Execute(null);
        Assert.Single(owner.Layers);
        Assert.Empty(drawing.Entities);
        owner.UndoCommand.Execute(null);
        Assert.Equal(2, owner.Layers.Select(layer => layer.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(source.Layer.Id, Assert.Single(drawing.Entities).LayerId);
        Assert.Equal(source.Layer.Id, owner.ActiveLayer!.Layer.Id);
    }

    [Fact]
    public async Task DeleteLayerSavesTransferredObjectsAndRestoresTheCurrentLayerOnUndo()
    {
        var store = new ProjectStore();
        var owner = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        var path = Path.Combine(_directory, "layers.dfdraw");
        var first = new DrawingLayer();
        var source = new DrawingLayer { Name = "Walls" };
        var target = new DrawingLayer { Name = "Outline" };
        var line = new DrawingEntity { LayerId = source.Id, Points = [new(0, 0), new(10, 0)] };
        await store.SaveDrawingAsync(path, new DrawingDocument
        {
            Layers = [first, source, target],
            Entities = [line],
            ActiveLayerId = source.Id
        });
        await owner.OpenDrawingAsync(path);
        owner.UpdateSelection([line.Id]);
        var deletion = new LayerDeletionViewModel(owner, owner.Layers[1]) { Destination = owner.Layers[2] };
        Assert.False(owner.DeleteLayer(owner.Layers[1]));
        Assert.False(owner.HasUnsavedWork);
        Assert.True(deletion.TryDelete());
        Assert.False(deletion.TryDelete());
        Assert.True(owner.HasUnsavedWork);
        Assert.False(owner.HasSelection);
        Assert.Equal(target.Id, owner.ActiveLayer!.Layer.Id);
        Assert.True(await owner.SaveAllUnsavedWorkAsync());
        var saved = await store.LoadDrawingAsync(path);
        Assert.Equal([first.Id, target.Id], saved.Layers.Select(layer => layer.Id));
        Assert.Equal(target.Id, saved.ActiveLayerId);
        Assert.Equal(target.Id, Assert.Single(saved.Entities).LayerId);
        owner.UndoCommand.Execute(null);
        Assert.True(owner.HasUnsavedWork);
        Assert.Equal(source.Id, owner.Layers[1].Layer.Id);
        Assert.Same(owner.Layers[1], owner.ActiveLayer);
        Assert.Equal(source.Id, Assert.Single(owner.ActiveDrawing!.Entities).LayerId);
        owner.Layers[2].IsLocked = true;
        Assert.False(owner.RedoCommand.CanExecute(null));
        owner.Layers[2].IsLocked = false;
        Assert.False(owner.RedoCommand.CanExecute(null));
        Assert.True(owner.DeleteLayer(owner.Layers[1], owner.Layers[2]));
        owner.UndoCommand.Execute(null);
        Assert.True(owner.RedoCommand.CanExecute(null));
        owner.RedoCommand.Execute(null);
        Assert.Equal(target.Id, owner.ActiveLayer!.Layer.Id);
    }

    [Fact]
    public void LayerHistoryRestoresStyleVisibilityLocksAndActiveLayerInOrder()
    {
        using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));
        owner.NewTemporaryDrawing();
        var first = owner.ActiveLayer!;
        owner.AddLayerCommand.Execute(null);
        var added = owner.ActiveLayer!;
        var name = added.Name;
        owner.UpdateLayerProperties(added, "Guide", "#556677", CadLineType.Center, 0.4);
        added.IsVisible = false;
        first.IsLocked = true;
        Assert.Null(owner.ActiveLayer);
        owner.UndoCommand.Execute(null);
        Assert.Same(first, owner.ActiveLayer);
        owner.UndoCommand.Execute(null);
        Assert.True(added.IsVisible);
        Assert.Same(added, owner.ActiveLayer);
        owner.UndoCommand.Execute(null);
        Assert.Equal(name, added.Name);
        owner.RedoCommand.Execute(null);
        Assert.Equal("Guide", added.Name);
        first.ActivateCommand.Execute(null);
        Assert.False(owner.Commands.CanRedo);
        owner.UndoCommand.Execute(null);
        Assert.Same(added, owner.ActiveLayer);
    }

    [Fact]
    public async Task MovingASelectionToALayerSavesOnlyActualChanges()
    {
        var store = new ProjectStore();
        var owner = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        var path = Path.Combine(_directory, "detail.dfdraw");
        var source = new DrawingLayer();
        var locked = new DrawingLayer { Name = "Reference", IsLocked = true };
        var target = new DrawingLayer { Name = "Walls" };
        var line = new DrawingEntity { LayerId = source.Id, Points = [new(0, 0), new(10, 0)] };
        var reference = new DrawingEntity { LayerId = locked.Id, Points = [new(0, 1), new(10, 1)] };
        await store.SaveDrawingAsync(path, new DrawingDocument
        {
            Layers = [source, locked, target],
            Entities = [line, reference],
            ActiveLayerId = source.Id
        });
        await owner.OpenDrawingAsync(path);
        owner.UpdateSelection([line.Id, reference.Id]);
        owner.MoveSelectionToLayer(owner.Layers[0]);
        owner.MoveSelectionToLayer(owner.Layers[1]);
        Assert.False(owner.HasUnsavedWork);
        Assert.False(owner.UndoCommand.CanExecute(null));
        Assert.Equal(2, owner.SelectedEntityCount);

        owner.MoveSelectionToLayer(owner.Layers[2]);
        Assert.Contains("Moved 1 object to Walls · 1 unchanged", owner.StatusText);
        Assert.False(owner.HasSelection);
        Assert.True(owner.UndoCommand.CanExecute(null));
        Assert.True(owner.HasUnsavedWork);
        Assert.True(await owner.SaveAllUnsavedWorkAsync());
        var saved = await store.LoadDrawingAsync(path);
        Assert.Equal(source.Id, saved.ActiveLayerId);
        Assert.Equal([line.Id, reference.Id], saved.Entities.Select(entity => entity.Id));
        Assert.Equal([target.Id, locked.Id], saved.Entities.Select(entity => entity.LayerId));
    }

    [Fact]
    public async Task EditingLayerPropertiesPreservesGeometryAndSavesInProjectsAndLooseDrawings()
    {
        var store = new ProjectStore();
        var owner = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        var workspace = await store.CreateAsync(Path.Combine(_directory, "layers"), "Layers");
        await owner.OpenProjectAsync(workspace.ProjectFilePath);
        var projectLayer = Assert.Single(owner.Layers);
        var projectEdit = new LayerEditorViewModel(owner, projectLayer) { Name = "Outline", ColorText = "#55BA49" };
        Assert.True(projectEdit.TryApply());
        Assert.True(owner.HasUnsavedWork);
        Assert.True(await owner.SaveAllUnsavedWorkAsync());
        var project = await store.LoadProjectAsync(workspace.ProjectFilePath);
        var saved = Assert.Single(Assert.Single(project.Drawings.Values).Layers);
        Assert.Equal("Outline", saved.Name);
        Assert.Equal("#55BA49", saved.Color);

        var path = Path.Combine(_directory, "detail.dfdraw");
        var other = new DrawingLayer { Name = "Axes", IsLocked = true, Opacity = 0.6 };
        var line = new DrawingEntity { LayerId = other.Id, Kind = EntityKind.Line, Points = [new(0, 0), new(5, 0)] };
        await store.SaveDrawingAsync(path, new DrawingDocument { Layers = [new DrawingLayer(), other], Entities = [line] });
        await owner.OpenDrawingAsync(path);
        projectEdit.Name = "Stale";
        Assert.False(projectEdit.TryApply());
        Assert.False(owner.HasUnsavedWork);
        var revision = owner.ViewportRevision;
        var edit = new LayerEditorViewModel(owner, owner.Layers[1])
        {
            Name = "  Centerlines  ",
            ColorText = "abcd12",
            WeightText = "0,375",
            LineType = CadLineType.DashDot
        };
        Assert.True(edit.TryApply());
        Assert.True(owner.HasUnsavedWork);
        Assert.Equal(revision, owner.ViewportRevision);
        Assert.Same(owner.Layers[0], owner.ActiveLayer);
        Assert.True(await owner.SaveAllUnsavedWorkAsync());
        var drawing = await store.LoadDrawingAsync(path);
        Assert.Equal(other.Id, Assert.Single(drawing.Entities).LayerId);
        var layer = drawing.Layers[1];
        Assert.Equal(other.Id, layer.Id);
        Assert.True(layer.IsLocked);
        Assert.Equal(0.6, layer.Opacity);
        Assert.Equal("Centerlines", layer.Name);
        Assert.Equal("#ABCD12", layer.Color);
        Assert.Equal(0.375, layer.LineWeightMm);
        Assert.Equal(CadLineType.DashDot, layer.LineType);
    }

    [Fact]
    public async Task InvalidAndUnchangedLayerEditsLeaveTheDrawingClean()
    {
        var store = new ProjectStore();
        var owner = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        var path = Path.Combine(_directory, "detail.dfdraw");
        await store.SaveDrawingAsync(path, new DrawingDocument { Layers = [new DrawingLayer(), new DrawingLayer { Name = "Axes" }] });
        await owner.OpenDrawingAsync(path);
        var layer = owner.Layers[0];
        var edit = new LayerEditorViewModel(owner, layer);
        Assert.True(edit.TryApply());
        edit.Name = " ";
        Assert.False(edit.TryApply());
        edit.Name = "  AXES  ";
        Assert.False(edit.TryApply());
        edit.Name = "Outline";
        edit.ColorText = "#ZZZZZZ";
        Assert.False(edit.TryApply());
        edit.ColorText = "#FF00FF";
        foreach (var weight in new[] { null, "", "0", "-1", "NaN", "Infinity", "1e90", "0.1.2" })
        {
            edit.WeightText = weight;
            Assert.False(edit.TryApply());
        }
        Assert.Equal("Layer 0", layer.Name);
        Assert.Equal("#E8EDF2", layer.Color);
        Assert.Equal(0.25, layer.Layer.LineWeightMm);
        Assert.Equal(0, owner.LayerStyleRevision);
        Assert.False(owner.HasUnsavedWork);
    }

    [Fact]
    public async Task SaveAllKeepsOnlyFailedWorkDirtyAfterAPartialSave()
    {
        var viewModel = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));
        await viewModel.CreateProjectAsync(Path.Combine(_directory, "project"), "Workshop");
        viewModel.AddLayerCommand.Execute(null);

        // A temporary tab without a Save As destination leaves only that tab unsaved.
        var tab = new DrawingTabViewModel(new DrawingDocument { Name = "Detail" }, string.Empty, true);
        viewModel.DrawingTabs.Add(tab);
        viewModel.SelectedDrawingTab = tab;
        viewModel.AddLayerCommand.Execute(null);
        Assert.Contains("Workshop", viewModel.UnsavedWorkSummary);
        Assert.Contains("Detail", viewModel.UnsavedWorkSummary);

        Assert.False(await viewModel.SaveAllUnsavedWorkAsync());
        Assert.True(viewModel.HasUnsavedWork);
        Assert.DoesNotContain("Workshop", viewModel.UnsavedWorkSummary);
        Assert.Contains("Detail", viewModel.UnsavedWorkSummary);
    }

    [Fact]
    public async Task ReopeningRecentProjectKeepsTheExistingTabAndItsEdits()
    {
        var settings = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var viewModel = new MainViewModel(new ProjectStore(), settings);
        await viewModel.CreateProjectAsync(Path.Combine(_directory, "project"), "Workshop");
        var tab = viewModel.SelectedProjectTab;
        var drawing = viewModel.ActiveDrawing;
        viewModel.AddLayerCommand.Execute(null);

        await viewModel.OpenRecentProjectCommand.ExecuteAsync(Assert.Single(viewModel.RecentProjects));

        Assert.Same(tab, viewModel.SelectedProjectTab);
        Assert.Same(drawing, viewModel.ActiveDrawing);
        Assert.Equal(2, viewModel.Layers.Count);
        Assert.True(viewModel.HasUnsavedWork);
        Assert.Single(viewModel.ProjectTabs, item => item.Workspace is not null);
        Assert.Single((await settings.LoadAsync()).RecentProjects);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SavesNotifyPropertiesOfTheDrawingRevision(bool standalone)
    {
        using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));
        if (standalone)
        {
            owner.NewTemporaryDrawing();
            owner.RequestSavePathAsync = _ => Task.FromResult<string?>(Path.Combine(_directory, "Panel.dfdraw"));
        }
        else await owner.CreateProjectAsync(Path.Combine(_directory, "project"), "Workshop");
        var tab = owner.SelectedDrawingTab!;
        var initial = tab.Revision;
        var revisions = new List<int>();
        tab.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(tab.Revision)) revisions.Add(tab.Revision);
        };
        for (var i = 0; i < 2; i++)
        {
            owner.AddLayerCommand.Execute(null);
            Assert.True(await owner.SaveActiveAsync());
        }
        Assert.Equal([initial + 1, initial + 2], revisions);
    }

    [Fact]
    public async Task WelcomeSampleCanBeEditedSavedAndReopenedAndRemovalOnlyChangesHistory()
    {
        var settings = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var store = new ProjectStore();
        using var owner = new MainViewModel(store, settings);
        await owner.CreateProjectAsync(Path.Combine(_directory, "project"), "Workshop");
        owner.SelectedProjectTab = owner.ProjectTabs[0];
        owner.OpenSampleDrawing();
        var sample = owner.SelectedDrawingTab!;
        var path = Path.Combine(_directory, "Plate.dfdraw");
        owner.RequestSavePathAsync = _ => Task.FromResult<string?>(path);
        owner.RunScript("LINE 0,0 1,1");
        Assert.True(sample.IsDirty);
        Assert.True(await owner.SaveStandaloneDrawingAsync(sample));
        owner.CloseStandaloneDrawing(sample);
        owner.SelectedProjectTab = owner.ProjectTabs[0];
        await owner.OpenWelcomeFileCommand.ExecuteAsync(Assert.Single(owner.VisibleRecentFiles, file => !file.IsProject));
        Assert.Equal(sample.Document.Entities.Count, owner.ActiveDrawing!.Entities.Count);
        Assert.Equal("Plate", owner.ActiveDrawing.GetActiveLayer()!.Name);

        owner.SelectedProjectTab = owner.ProjectTabs[0];
        var bytes = await File.ReadAllBytesAsync(path);
        await owner.RemoveRecentFileCommand.ExecuteAsync(Assert.Single(owner.VisibleRecentFiles, file => !file.IsProject));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
        Assert.True(Assert.Single(owner.VisibleRecentFiles).IsProject);
        var saved = await settings.LoadAsync();
        Assert.Empty(saved.RecentDrawings);
        Assert.Single(saved.RecentProjects);
    }

    [Fact]
    public async Task WelcomeKeepsRecentEntryAndReportsFailureWhenSettingsCannotBeSaved()
    {
        var settings = new UserSettingsStore(_directory);
        var preferences = new UserSettings();
        preferences.RememberProject(Path.Combine(_directory, "Workshop.dfproj"));
        settings.Save(preferences);
        using var owner = new MainViewModel(new ProjectStore(), settings);
        Directory.CreateDirectory(settings.SettingsFilePath + ".tmp");
        var file = Assert.Single(owner.VisibleRecentFiles);
        await owner.RemoveRecentFileCommand.ExecuteAsync(file);
        Assert.Equal(file, Assert.Single(owner.VisibleRecentFiles));
        Assert.Contains("Could not update recent files", owner.WelcomeMessage);
        Assert.Single(settings.Load().RecentProjects);
    }

    [Fact]
    public async Task MissingRecentItemsAreRemovedFromTheCorrectListAndSaved()
    {
        var settings = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var preferences = new UserSettings();
        preferences.RememberProject(Path.Combine(_directory, "missing.dfproj"), "Workshop");
        preferences.RememberDrawing(Path.Combine(_directory, "missing.dfdraw"), "Detail");
        await settings.SaveAsync(preferences);
        var viewModel = new MainViewModel(new ProjectStore(), settings);

        await viewModel.OpenRecentDrawingCommand.ExecuteAsync(Assert.Single(viewModel.RecentDrawings));
        Assert.False(viewModel.HasRecentDrawings);
        Assert.True(viewModel.HasRecentProjects);
        Assert.Empty((await settings.LoadAsync()).RecentDrawings);

        await viewModel.OpenRecentProjectCommand.ExecuteAsync(Assert.Single(viewModel.RecentProjects));
        Assert.True(viewModel.HasNoRecentItems);
        Assert.Empty((await settings.LoadAsync()).RecentProjects);
    }

    [Fact]
    public async Task TemporaryDrawingsRecoverIndependentlyAndOnlyEnterRecentsAfterSaveAs()
    {
        var store = new ProjectStore();
        var settings = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var temp = Path.Combine(settings.DataDirectoryPath, "Temp");
        var line = new DrawingEntity { Points = [new(0, 0), new(10, 5)] };
        using (var original = new MainViewModel(store, settings))
        {
            original.NewTemporaryDrawing();
            await original.SaveRecoveryCopiesAsync();
            Assert.False(Directory.Exists(temp));
            line.LayerId = original.ActiveLayer!.Layer.Id;
            original.ActiveDrawing!.Entities.Add(line);
            original.RecordEntityCreated(line);
            await original.SaveRecoveryCopiesAsync();
            original.AddLayerCommand.Execute(null);
            original.NewTemporaryDrawing();
            original.AddLayerCommand.Execute(null);
            await original.SaveRecoveryCopiesAsync();
            Assert.Equal(2, Directory.GetFiles(temp, "*.draft").Length);
            Assert.Empty(original.RecentDrawings);
            Assert.All(original.DrawingTabs, tab => Assert.Equal(0, tab.Document.Revision));
            using var concurrent = new MainViewModel(store, settings);
            await concurrent.RecoverTemporaryDrawingsAsync();
            Assert.Empty(concurrent.DrawingTabs);
        }

        using var owner = new MainViewModel(store, settings);
        await owner.RecoverTemporaryDrawingsAsync();
        Assert.Equal(2, owner.DrawingTabs.Count);
        Assert.True(owner.HasUnsavedWork);
        Assert.All(owner.DrawingTabs, tab => Assert.True(tab.IsTemporary && tab.IsDirty));
        Assert.Empty(owner.RecentDrawings);
        var recovered = owner.DrawingTabs.Single(tab => tab.Document.Entities.Count > 0);
        owner.SelectedDrawingTab = recovered;
        Assert.Equal(2, owner.Layers.Count);
        Assert.Equal(line.Id, Assert.Single(recovered.Document.Entities).Id);
        var path = Path.Combine(_directory, "Recovered.dfdraw");
        owner.RequestSavePathAsync = _ => Task.FromResult<string?>(path);
        await owner.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Recovered", recovered.Title);
        Assert.Single(Directory.GetFiles(temp, "*.draft"));
        Assert.Equal(path, Assert.Single(owner.RecentDrawings).Path);
        owner.RequestSavePathAsync = _ => throw new InvalidOperationException("Second save must use the existing path");
        owner.AddLayerCommand.Execute(null);
        await owner.SaveCommand.ExecuteAsync(null);
        var saved = await store.LoadDrawingAsync(path);
        Assert.Equal(2, saved.Revision);
        Assert.Equal(3, saved.Layers.Count);
        Assert.Equal(line.Points, Assert.Single(saved.Entities).Points);
        owner.CloseStandaloneDrawing(owner.DrawingTabs.Single(tab => tab.IsTemporary), discard: true);
        Assert.Empty(Directory.GetFiles(temp));
        Assert.False(owner.HasUnsavedWork);
    }

    [Fact]
    public async Task TemporaryDrawingRecoveryPreservesDamagedFilesAndSkipsCleanTabs()
    {
        var settings = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var temp = Directory.CreateDirectory(Path.Combine(settings.DataDirectoryPath, "Temp"));
        var damaged = Path.Combine(temp.FullName, $"{Guid.NewGuid():N}.draft");
        await File.WriteAllTextAsync(damaged, "damaged");
        using (var original = new MainViewModel(new ProjectStore(), settings))
        {
            original.NewTemporaryDrawing();
            original.NewTemporaryDrawing();
            original.AddLayerCommand.Execute(null);
            await original.SaveRecoveryCopiesAsync();
        }

        using var recovered = new MainViewModel(new ProjectStore(), settings);
        await recovered.RecoverTemporaryDrawingsAsync();
        Assert.Equal("Untitled 2 (unsaved changes)", Assert.Single(recovered.DrawingTabs).Title);
        Assert.True(recovered.HasWarning);
        recovered.DiscardRecoveryCopies();
        Assert.Equal("damaged", await File.ReadAllTextAsync(damaged));
        Assert.Single(temp.GetFiles());
    }

    [Fact]
    public async Task TemporaryDrawingCancelledAndFailedSaveAsPreserveTheTabAndBackup()
    {
        var settings = new UserSettingsStore(Path.Combine(_directory, "settings"));
        using var owner = new MainViewModel(new ProjectStore(), settings);
        await owner.CreateProjectAsync(Path.Combine(_directory, "project"), "Workshop");
        var project = owner.SelectedProjectTab!;
        owner.NewTemporaryDrawing();
        var tab = Assert.Single(owner.DrawingTabs);
        owner.AddLayerCommand.Execute(null);
        await owner.SaveRecoveryCopiesAsync();
        var file = Path.Combine(_directory, "existing.dfdraw");
        await File.WriteAllTextAsync(file, "existing file");
        owner.RequestSavePathAsync = _ => Task.FromResult<string?>(file);
        Assert.False(await owner.SaveAllUnsavedWorkAsync());
        Assert.Equal("existing file", await File.ReadAllTextAsync(file));
        owner.RequestSavePathAsync = _ => Task.FromResult<string?>(null);
        Assert.False(await owner.SaveAllUnsavedWorkAsync());
        owner.CloseStandaloneDrawing(tab);
        Assert.Same(tab, owner.SelectedDrawingTab);
        Assert.True(tab.IsTemporary);
        Assert.Equal("Untitled 1 (unsaved changes)", tab.Title);
        Assert.Empty(owner.RecentDrawings);
        Assert.Single(Directory.GetFiles(Path.Combine(settings.DataDirectoryPath, "Temp"), "*.draft"));
        owner.CloseStandaloneDrawing(tab, discard: true);
        Assert.Same(project, owner.SelectedProjectTab);
        Assert.False(owner.HasUnsavedWork);
    }

    [Fact]
    public async Task CreatingStandaloneDrawingKeepsTheActiveProjectSeparateAndSupportsDirectSave()
    {
        var store = new ProjectStore();
        var settings = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var owner = new MainViewModel(store, settings);
        await owner.CreateProjectAsync(Path.Combine(_directory, "workshop"), "Workshop");
        var project = owner.SelectedProjectTab!;
        var original = owner.SelectedDrawingTab!;
        var workspace = project.Workspace!;
        var path = Path.Combine(_directory, "Drawing 1.dfdraw");
        await owner.CreateStandaloneDrawingAsync(path);
        Assert.False(owner.HasUnsavedWork);
        Assert.False(owner.HasProject);
        Assert.False(owner.HasWarning);
        Assert.True(owner.SelectedDrawingTab!.IsStandalone);
        Assert.Equal("Drawing 1", owner.SelectedDrawingTab.Title);
        Assert.NotEqual(original.Document.Id, owner.ActiveDrawing!.Id);
        Assert.Null(owner.ActiveDrawing.ProjectId);
        Assert.Equal(path, Assert.Single(owner.RecentDrawings).Path);
        Assert.Single(workspace.Drawings);
        Assert.Single(workspace.Project.Layouts);
        owner.AddLayerCommand.Execute(null);
        await owner.SaveCommand.ExecuteAsync(null);
        Assert.False(owner.HasUnsavedWork);
        owner.SelectedProjectTab = project;
        Assert.Same(original, owner.SelectedDrawingTab);
        Assert.Single(owner.Layers);
        var reopened = new MainViewModel(store, settings);
        await reopened.OpenRecentDrawingCommand.ExecuteAsync(Assert.Single(reopened.RecentDrawings));
        Assert.Equal(2, reopened.Layers.Count);
        Assert.Null(reopened.ActiveDrawing!.ProjectId);
        Assert.False(reopened.HasWarning);
    }

    [Fact]
    public async Task StandaloneCreationProtectsExistingAndPendingFilesWithoutSwitchingTabs()
    {
        var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));
        await owner.CreateProjectAsync(Path.Combine(_directory, "project"), "Workshop");
        Assert.True(owner.AddDrawing("Pending"));
        var original = owner.SelectedDrawingTab!;
        await Assert.ThrowsAsync<IOException>(() => owner.CreateStandaloneDrawingAsync(original.SourcePath));
        Assert.False(File.Exists(original.SourcePath));
        var path = Path.Combine(_directory, "Existing.dfdraw");
        await File.WriteAllTextAsync(path, "existing data");
        await Assert.ThrowsAsync<IOException>(() => owner.CreateStandaloneDrawingAsync(path));
        Assert.Equal("existing data", await File.ReadAllTextAsync(path));
        Assert.Same(original, owner.SelectedDrawingTab);
        Assert.Empty(owner.RecentDrawings);
        Assert.True(owner.HasUnsavedWork);
    }

    [Fact]
    public async Task StandaloneDrawingChangesAreSavedBySaveAll()
    {
        var store = new ProjectStore();
        var path = Path.Combine(_directory, "Standalone.dfdraw");
        var drawing = new DrawingDocument { Name = "Standalone", Layers = [new DrawingLayer()] };
        await store.SaveDrawingAsync(path, drawing);
        var viewModel = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await viewModel.OpenDrawingAsync(path);
        var entity = new DrawingEntity { LayerId = drawing.Layers[0].Id };
        viewModel.ActiveDrawing!.Entities.Add(entity);

        viewModel.RecordEntityCreated(entity);

        Assert.True(viewModel.HasUnsavedWork);
        Assert.True(await viewModel.SaveAllUnsavedWorkAsync());
        Assert.False(viewModel.HasUnsavedWork);
        Assert.Single((await store.LoadDrawingAsync(path)).Entities);
    }

    [Fact]
    public async Task KeyBindingChangesArePersistedAndReflectedInTooltips()
    {
        var settingsStore = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var viewModel = new MainViewModel(new ProjectStore(), settingsStore);
        var bindings = KeyBindingDefaults.Create();
        bindings[KeyBindingDefaults.Save] = "Ctrl+Shift+S";
        bindings[KeyBindingDefaults.Line] = "L";

        await viewModel.UpdateKeyBindingsAsync(bindings);

        var loaded = await settingsStore.LoadAsync();
        Assert.Equal("Ctrl+Shift+S", loaded.KeyBindings[KeyBindingDefaults.Save]);
        Assert.Equal("L", loaded.KeyBindings[KeyBindingDefaults.Line]);
        Assert.Equal("Save (Ctrl+Shift+S)", viewModel.SaveToolTip);
        Assert.Equal("Line (L)", viewModel.ToolTips["Line"].Title);
        Assert.Equal("Polyline", viewModel.ToolTips["Polyline"].Title);
    }

    [Fact]
    public async Task SettingsRejectDuplicateKeyBindings()
    {
        var settingsStore = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var settings = new SettingsViewModel(new MainViewModel(new ProjectStore(), settingsStore));
        settings.Shortcuts.Single(shortcut => shortcut.Id == KeyBindingDefaults.Undo).Gesture = "Ctrl+S";

        var saved = await settings.SaveAsync();

        Assert.False(saved);
        Assert.Contains("assigned to both", settings.ValidationMessage, StringComparison.Ordinal);
        Assert.False(File.Exists(settingsStore.SettingsFilePath));
    }

    [Fact]
    public async Task ViewportModulesAreLayoutSpecificAndReorderable()
    {
        var store = new ProjectStore();
        var workspace = await store.CreateAsync(Path.Combine(_directory, "modules"), "Modular");
        var viewModel = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await viewModel.OpenProjectAsync(workspace.ProjectFilePath);

        var layers = viewModel.ViewportModules.Single(module => module.IsLayers);
        viewModel.RemoveViewportModuleCommand.Execute(layers);
        Assert.False(viewModel.CanAddViewerModule);
        Assert.True(viewModel.CanAddLayersModule);

        viewModel.AddViewportModuleCommand.Execute("Layers");
        var restoredLayers = viewModel.ViewportModules.Single(module => module.IsLayers);
        viewModel.MoveViewportModuleLeftCommand.Execute(restoredLayers);
        viewModel.MoveViewportModuleLeftCommand.Execute(restoredLayers);

        Assert.Equal([ViewportModuleKind.Layers, ViewportModuleKind.Viewer, ViewportModuleKind.Properties],
            viewModel.SelectedLayout!.ViewportModules.Select(module => module.Kind));

        var modelLayout = viewModel.SelectedLayout;
        viewModel.AddLayoutCommand.Execute(null);
        var layoutLayers = viewModel.ViewportModules.Single(module => module.IsLayers);
        viewModel.RemoveViewportModuleCommand.Execute(layoutLayers);
        Assert.DoesNotContain(viewModel.ViewportModules, module => module.IsLayers);

        viewModel.SelectedLayout = modelLayout;
        Assert.Contains(viewModel.ViewportModules, module => module.IsLayers);
        Assert.True(viewModel.HasUnsavedWork);
    }

    [Fact]
    public void RibbonTabsSwitchTheirVisibleCommandGroup()
    {
        var viewModel = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));
        Assert.True(viewModel.IsFileRibbonTab);

        viewModel.SelectRibbonTabCommand.Execute("View");

        Assert.False(viewModel.IsFileRibbonTab);
        Assert.True(viewModel.IsViewRibbonTab);
        Assert.Equal("View", viewModel.SelectedRibbonTab);
    }

    [Fact]
    public void ArcCommandSelectsTheArcTool()
    {
        var viewModel = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));

        Assert.True(viewModel.TryExecuteTextCommand("arc"));
        Assert.Equal("Arc", viewModel.ActiveTool);
    }

    [Fact]
    public void MirrorCommandSelectsTheMirrorTool()
    {
        var viewModel = new MainViewModel(new ProjectStore(), new UserSettingsStore(Path.Combine(_directory, "settings")));

        viewModel.UpdateSelection([Guid.NewGuid()]);

        Assert.True(viewModel.TryExecuteTextCommand("mi"));
        Assert.Equal("Mirror", viewModel.ActiveTool);
        Assert.Contains("reflection axis", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ViewportNavigationIsStoredInUserSettingsWithoutDirtyingProject()
    {
        var store = new ProjectStore();
        var settingsStore = new UserSettingsStore(Path.Combine(_directory, "settings"));
        var workspace = await store.CreateAsync(Path.Combine(_directory, "navigation"), "Navigation");
        var projectId = workspace.Project.Id;
        var layoutId = Assert.Single(workspace.Project.Layouts).Id;
        var viewModel = new MainViewModel(store, settingsStore);
        await viewModel.OpenProjectAsync(workspace.ProjectFilePath);
        viewModel.SelectedLayout!.Zoom = 1.5;
        viewModel.SelectedLayout.Pan = new CadPoint(20, -10);
        var changedProperties = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        viewModel.NotifyViewportChanged();
        await viewModel.SaveUserSettingsAsync();

        Assert.False(viewModel.HasUnsavedWork);
        Assert.Contains("150", viewModel.StatusText, StringComparison.Ordinal);
        Assert.EndsWith("zoom", viewModel.StatusText, StringComparison.Ordinal);
        Assert.Equal($"{1.5:P0}", viewModel.ZoomStatus);
        Assert.Contains(nameof(MainViewModel.ZoomStatus), changedProperties);
        var savedSettings = await settingsStore.LoadAsync();
        Assert.True(savedSettings.TryGetProjectView(projectId, layoutId, out var savedView));
        Assert.Equal(1.5, savedView.Zoom);
        Assert.Equal(new CadPoint(20, -10), savedView.Pan);

        var reopened = new MainViewModel(store, settingsStore);
        await reopened.OpenProjectAsync(workspace.ProjectFilePath);
        Assert.Equal(1.5, reopened.SelectedLayout!.Zoom);
        Assert.Equal(new CadPoint(20, -10), reopened.SelectedLayout.Pan);
    }

    [Fact]
    public async Task OrthoCommandTogglesLayoutTrackingAndMarksProjectUnsaved()
    {
        var store = new ProjectStore();
        var workspace = await store.CreateAsync(Path.Combine(_directory, "ortho"), "Ortho");
        var viewModel = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await viewModel.OpenProjectAsync(workspace.ProjectFilePath);

        Assert.True(viewModel.TryExecuteTextCommand("ortho"));

        Assert.True(viewModel.SelectedLayout!.OrthographicTracking);
        Assert.Equal("Ortho on", viewModel.OrthoStatus);
        Assert.True(viewModel.HasUnsavedWork);
    }

    [Fact]
    public async Task PolarAndOrthoTrackingAreMutuallyExclusive()
    {
        var store = new ProjectStore();
        var workspace = await store.CreateAsync(Path.Combine(_directory, "polar"), "Polar");
        var viewModel = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await viewModel.OpenProjectAsync(workspace.ProjectFilePath);

        Assert.True(viewModel.TryExecuteTextCommand("ortho"));
        Assert.True(viewModel.SelectedLayout!.OrthographicTracking);
        Assert.True(viewModel.TryExecuteTextCommand("polar"));

        Assert.True(viewModel.SelectedLayout.PolarTracking);
        Assert.False(viewModel.SelectedLayout.OrthographicTracking);
        Assert.Equal("Polar on", viewModel.PolarStatus);
        Assert.True(viewModel.HasUnsavedWork);
    }

    [Fact]
    public async Task DrawingAidSettingsPersistPerLayoutAndRejectInvalidInput()
    {
        var store = new ProjectStore();
        var workspace = await store.CreateAsync(Path.Combine(_directory, "aids"), "Aids");
        var viewModel = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await viewModel.OpenProjectAsync(workspace.ProjectFilePath);
        var first = viewModel.SelectedLayout!;
        var revision = viewModel.LayoutRevision;
        foreach (var value in new[] { -1d, 0, double.NaN, double.PositiveInfinity })
        {
            Assert.False(viewModel.TrySetGridSpacing(value));
            Assert.False(viewModel.TrySetPolarIncrement(value));
        }
        Assert.False(viewModel.TrySetPolarIncrement(181));
        Assert.True(viewModel.TrySetGridSpacing(first.GridSpacing));
        Assert.True(viewModel.TrySetPolarIncrement(first.PolarIncrementDegrees));
        Assert.Equal(revision, viewModel.LayoutRevision);
        Assert.False(viewModel.HasUnsavedWork);

        Assert.True(viewModel.TrySetGridSpacing(2.125));
        Assert.True(viewModel.TrySetPolarIncrement(22.5));
        viewModel.SnapNearestEnabled = true;
        Assert.True(viewModel.HasUnsavedWork);
        Assert.Equal(revision + 3, viewModel.LayoutRevision);
        Assert.True(viewModel.SnappingAidsEnabled);
        viewModel.ToggleSnappingAidsCommand.Execute(null);
        viewModel.AddLayoutCommand.Execute(null);
        Assert.False(viewModel.SnappingAidsEnabled);
        viewModel.ToggleSnappingAidsCommand.Execute(null);
        Assert.Equal("2.125", viewModel.GridSpacingText);
        Assert.Equal("22.5°", viewModel.PolarAngleText);
        Assert.True(viewModel.TrySetGridSpacing(10));
        Assert.True(viewModel.TrySetPolarIncrement(180));
        viewModel.SnapNearestEnabled = false;
        viewModel.SelectedLayout = first;
        Assert.False(viewModel.SnappingAidsEnabled);
        Assert.Equal("2.125", viewModel.GridSpacingText);
        Assert.Equal("22.5°", viewModel.PolarAngleText);
        Assert.True(viewModel.SnapNearestEnabled);
        Assert.True(await viewModel.SaveAllUnsavedWorkAsync());
        var layouts = (await store.LoadProjectAsync(workspace.ProjectFilePath)).Project.Layouts;
        Assert.Equal(2.125, layouts[0].GridSpacing);
        Assert.False(layouts[0].SnappingAidsEnabled);
        Assert.True(layouts[1].SnappingAidsEnabled);
        Assert.Equal(22.5, layouts[0].PolarIncrementDegrees);
        Assert.True(layouts[0].ObjectSnaps.HasFlag(ObjectSnapMode.Nearest));
        Assert.Equal(10, layouts[1].GridSpacing);
        Assert.Equal(180, layouts[1].PolarIncrementDegrees);
        Assert.False(layouts[1].ObjectSnaps.HasFlag(ObjectSnapMode.Nearest));
    }

    [Fact]
    public async Task AdditionalObjectSnapsAreLayoutSpecificAndEditable()
    {
        var store = new ProjectStore();
        var workspace = await store.CreateAsync(Path.Combine(_directory, "additional-snaps"), "Snaps");
        var viewModel = new MainViewModel(store, new UserSettingsStore(Path.Combine(_directory, "settings")));
        await viewModel.OpenProjectAsync(workspace.ProjectFilePath);

        Assert.True(viewModel.SnapQuadrantEnabled);
        Assert.False(viewModel.SnapNearestEnabled);

        viewModel.SnapQuadrantEnabled = false;
        viewModel.SnapNearestEnabled = true;

        Assert.False(viewModel.SelectedLayout!.ObjectSnaps.HasFlag(ObjectSnapMode.Quadrant));
        Assert.True(viewModel.SelectedLayout.ObjectSnaps.HasFlag(ObjectSnapMode.Nearest));
        Assert.True(viewModel.HasUnsavedWork);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
