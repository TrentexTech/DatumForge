using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Core.Services;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class DrawingAssociationInspectorTests
{
    [Fact]
    public void StandaloneDrawingDoesNotRequireWarning()
    {
        var drawing = new DrawingDocument { ProjectId = null };
        Assert.False(DrawingAssociationInspector.Assess(drawing, null).RequiresWarning);
    }

    [Fact]
    public void DrawingFromActiveProjectDoesNotRequireWarning()
    {
        var projectId = Guid.NewGuid();
        var drawing = new DrawingDocument { ProjectId = projectId };
        Assert.False(DrawingAssociationInspector.Assess(drawing, projectId).RequiresWarning);
    }

    [Fact]
    public void ProjectDrawingOpenedAloneExplainsRisks()
    {
        var drawing = new DrawingDocument { ProjectId = Guid.NewGuid() };
        var result = DrawingAssociationInspector.Assess(drawing, null);
        Assert.True(result.RequiresWarning);
        Assert.Contains("history", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("references", result.Message, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class ProjectStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"DatumForge.Tests.{Guid.NewGuid():N}");
    private readonly ProjectStore _store = new();

    [Fact]
    public async Task CreateProducesPortableProjectStructure()
    {
        var workspace = await _store.CreateAsync(_directory, "Workshop");
        Assert.True(File.Exists(workspace.ProjectFilePath));
        Assert.Single(workspace.Project.Drawings);
        Assert.Single(workspace.Project.Layouts);
        Assert.True(File.Exists(Path.Combine(_directory, "drawings", "Drawing 1.dfdraw")));
    }

    [Fact]
    public async Task ProjectDefaultsInitializeIndependentModelLayoutsAfterReopening()
    {
        Directory.CreateDirectory(_directory);
        var settings = new ProjectSettings
        {
            DefaultUnits = DrawingUnits.Inches,
            DefaultGridSpacing = 0.125,
            DefaultShowGrid = false,
            DefaultSnapToGrid = false
        };
        var workspace = await _store.CreateInNewFolderAsync(_directory, " Workshop ", " Base plate ", settings);
        Assert.Equal(Path.Combine(_directory, "Workshop", "Workshop.dfproj"), workspace.ProjectFilePath);
        var loaded = await _store.LoadProjectAsync(workspace.ProjectFilePath);
        var first = Assert.Single(loaded.Drawings.Values);
        Assert.Equal("Base plate", first.Name);
        Assert.Equal(DrawingUnits.Inches, first.Units);
        Assert.Equal("drawings/Base plate.dfdraw", Assert.Single(loaded.Project.Drawings).RelativePath);
        var layout = Assert.Single(loaded.Project.Layouts);
        Assert.Equal(first.Id, layout.ActiveDrawingId);
        Assert.Equal(.125, layout.GridSpacing);
        Assert.False(layout.ShowGrid);
        Assert.False(layout.SnapToGrid);
        layout.GridSpacing = 2;
        layout.ShowGrid = layout.SnapToGrid = true;
        await _store.SaveAsync(loaded);

        var reopened = await _store.LoadProjectAsync(workspace.ProjectFilePath);
        var second = reopened.AddDrawing("Bracket");
        Assert.Equal(DrawingUnits.Inches, second.Units);
        var next = Assert.Single(reopened.Project.Layouts, item => item.ActiveDrawingId == second.Id);
        Assert.Equal(.125, next.GridSpacing);
        Assert.False(next.ShowGrid);
        Assert.False(next.SnapToGrid);
        Assert.Equal(2, reopened.Project.Layouts[0].GridSpacing);
    }

    [Theory]
    [InlineData("  ")]
    [InlineData("..")]
    [InlineData("../other")]
    [InlineData("a\\b")]
    [InlineData("NUL.txt")]
    [InlineData("Part.")]
    public async Task InvalidProjectNamesCannotCreateFolders(string name)
    {
        Directory.CreateDirectory(_directory);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _store.CreateInNewFolderAsync(_directory, name, "Detail", new ProjectSettings()));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
    }

    [Fact]
    public async Task FailedCreationLeavesNoPartialProjectAndNeverReplacesAnExistingOne()
    {
        Directory.CreateDirectory(_directory);
        var settings = new ProjectSettings();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _store.CreateInNewFolderAsync(_directory, "Workshop", "../outside", settings));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
        var project = await _store.CreateInNewFolderAsync(_directory, "Workshop", "Original", settings);
        await Assert.ThrowsAsync<IOException>(() =>
            _store.CreateInNewFolderAsync(_directory, "Workshop", "Replacement", settings));
        await Assert.ThrowsAsync<IOException>(() => _store.CreateAsync(project.RootDirectory, "Workshop"));
        Assert.Equal(project.Project.Id, (await _store.LoadProjectAsync(project.ProjectFilePath)).Project.Id);
        Assert.Single(Directory.EnumerateFileSystemEntries(_directory));
        Assert.Single(Directory.EnumerateFiles(Path.Combine(project.RootDirectory, "drawings")));
    }

    [Fact]
    public async Task MultipleDrawingsKeepIndependentFilesAndNeverClaimAnExistingPath()
    {
        var workspace = await _store.CreateAsync(_directory, "Workshop");
        workspace.Project.Settings.DefaultUnits = DrawingUnits.Inches;
        var existing = Path.Combine(_directory, "drawings", "Detail.dfdraw");
        await File.WriteAllTextAsync(existing, "unrelated");
        var first = Assert.Single(workspace.Drawings.Values);
        var second = workspace.AddDrawing(" Detail ");
        var third = workspace.AddDrawing(workspace.NextDrawingName());
        Assert.Equal("Drawing 3", third.Name);
        Assert.Equal(DrawingUnits.Inches, second.Units);
        Assert.Equal(workspace.Project.Id, second.ProjectId);
        Assert.NotEqual(first.Layers[0].Id, second.Layers[0].Id);
        Assert.Equal("drawings/Detail (2).dfdraw", workspace.Project.Drawings[1].RelativePath);
        Assert.Throws<ArgumentException>(() => workspace.AddDrawing(" dETAIL "));
        Assert.Throws<ArgumentException>(() => workspace.AddDrawing("  "));
        Assert.Throws<ArgumentException>(() => workspace.AddDrawing("../outside"));
        Assert.Equal(3, workspace.Project.Drawings.Count);
        await _store.SaveAsync(workspace);
        Assert.Equal("unrelated", await File.ReadAllTextAsync(existing));
        var loaded = await _store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Equal([first.Id, second.Id, third.Id], loaded.Project.Drawings.Select(reference => reference.DrawingId));
        Assert.Equal(3, loaded.Drawings.Count);
        foreach (var reference in loaded.Project.Drawings)
        {
            Assert.Equal(reference.Name, loaded.Drawings[reference.DrawingId].Name);
            Assert.Equal("Model", Assert.Single(loaded.Project.Layouts, layout => layout.ActiveDrawingId == reference.DrawingId).Name);
        }
    }

    [Fact]
    public async Task MissingAndUnassignedLayoutsGetMatchedToDrawingsOnLoad()
    {
        var workspace = await _store.CreateAsync(_directory, "Workshop");
        var first = Assert.Single(workspace.Drawings.Values);
        var second = workspace.AddDrawing("Detail");
        workspace.Project.Layouts.RemoveAt(1);
        workspace.Project.Layouts[0].ActiveDrawingId = null;
        workspace.Project.Layouts[0].GridSpacing = 17;
        await _store.SaveAsync(workspace);
        var loaded = await _store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Equal(17, Assert.Single(loaded.Project.Layouts, layout => layout.ActiveDrawingId == first.Id).GridSpacing);
        Assert.Equal("Model", Assert.Single(loaded.Project.Layouts, layout => layout.ActiveDrawingId == second.Id).Name);
    }

    [Fact]
    public async Task RoundTripPreservesLayerOptionsAndGeometry()
    {
        var workspace = await _store.CreateAsync(_directory, "Workshop");
        var drawing = Assert.Single(workspace.Drawings.Values);
        var layer = Assert.Single(drawing.Layers);
        layer.Color = "#FF00FF";
        layer.LineType = CadLineType.DashDot;
        layer.LineWeightMm = 0.7;
        layer.Opacity = 0.45;
        layer.Group = "Annotations";
        var layout = Assert.Single(workspace.Project.Layouts);
        layout.SnapToObjects = false;
        layout.GridOpacity = .37;
        layout.ShowMinorGrid = false;
        layout.ScaleLineWeights = true;
        layout.PolarTracking = true;
        layout.PolarIncrementDegrees = 30;
        layout.ObjectSnaps = ObjectSnapMode.Endpoint | ObjectSnapMode.Quadrant | ObjectSnapMode.Nearest |
            ObjectSnapMode.Perpendicular | ObjectSnapMode.Tangent | ObjectSnapMode.Extension | ObjectSnapMode.Parallel;
        layout.ViewportModules =
        [
            new() { Kind = ViewportModuleKind.Viewer, Size = 720 },
            new() { Kind = ViewportModuleKind.Layers, Size = 310 }
        ];
        drawing.Entities.Add(new DrawingEntity { Kind = EntityKind.Line, LayerId = layer.Id, Points = [new(1, 2), new(3, 4)] });
        drawing.Entities.Add(new DrawingEntity
        {
            Kind = EntityKind.Arc,
            LayerId = layer.Id,
            Points = [new(-5, 0), new(0, 5), new(5, 0)],
            Radius = 5
        });
        drawing.Entities.Add(new DrawingEntity
        {
            Kind = EntityKind.Text,
            LayerId = layer.Id,
            Points = [new(12, 18)],
            Text = "Workshop",
            TextHeight = 8,
            TextRotationDegrees = 30
        });
        await _store.SaveAsync(workspace);

        var loaded = await _store.LoadProjectAsync(workspace.ProjectFilePath);
        var loadedDrawing = Assert.Single(loaded.Drawings.Values);
        Assert.Equal(DrawingDocument.CurrentFormatVersion, loadedDrawing.FormatVersion);
        var loadedLayer = Assert.Single(loadedDrawing.Layers);
        Assert.Equal(CadLineType.DashDot, loadedLayer.LineType);
        Assert.Equal(0.7, loadedLayer.LineWeightMm);
        Assert.Equal(0.45, loadedLayer.Opacity);
        Assert.Equal("Annotations", loadedLayer.Group);
        Assert.Equal(3, loadedDrawing.Entities.Count);
        Assert.Equal(EntityKind.Arc, loadedDrawing.Entities[1].Kind);
        Assert.Equal([new CadPoint(-5, 0), new CadPoint(0, 5), new CadPoint(5, 0)], loadedDrawing.Entities[1].Points);
        Assert.Equal("Workshop", loadedDrawing.Entities[2].Text);
        Assert.Equal(8, loadedDrawing.Entities[2].TextHeight);
        Assert.Equal(30, loadedDrawing.Entities[2].TextRotationDegrees);
        var loadedLayout = Assert.Single(loaded.Project.Layouts);
        Assert.False(loadedLayout.SnapToObjects);
        Assert.Equal(.37, loadedLayout.GridOpacity);
        Assert.False(loadedLayout.ShowMinorGrid);
        Assert.True(loadedLayout.ScaleLineWeights);
        Assert.True(loadedLayout.PolarTracking);
        Assert.Equal(30, loadedLayout.PolarIncrementDegrees);
        Assert.Equal(
            ObjectSnapMode.Endpoint | ObjectSnapMode.Quadrant | ObjectSnapMode.Nearest |
            ObjectSnapMode.Perpendicular | ObjectSnapMode.Tangent | ObjectSnapMode.Extension | ObjectSnapMode.Parallel,
            loadedLayout.ObjectSnaps);
        Assert.Equal([ViewportModuleKind.Viewer, ViewportModuleKind.Layers], loadedLayout.ViewportModules.Select(module => module.Kind));
        Assert.Equal(310, loadedLayout.ViewportModules[1].Size);
    }

    [Fact]
    public async Task SaveCreatesProjectAndDrawingHistory()
    {
        var workspace = await _store.CreateAsync(_directory, "Workshop");
        await _store.SaveAsync(workspace);
        var history = await _store.ReadHistoryAsync(workspace.ProjectFilePath);
        Assert.Contains(history, entry => entry.Scope == "project");
        Assert.Contains(history, entry => entry.Scope == "drawing");
        Assert.All(history, entry => Assert.True(File.Exists(Path.Combine(_directory, entry.RelativePath))));
    }

    [Fact]
    public async Task SaveIncrementsDocumentRevisions()
    {
        var workspace = await _store.CreateAsync(_directory, "Workshop");
        var initialProjectRevision = workspace.Project.Revision;
        var drawing = Assert.Single(workspace.Drawings.Values);
        var initialDrawingRevision = drawing.Revision;
        await _store.SaveAsync(workspace);
        Assert.Equal(initialProjectRevision + 1, workspace.Project.Revision);
        Assert.Equal(initialDrawingRevision + 1, drawing.Revision);
    }

    [Fact]
    public async Task LayoutCanPersistWithEveryViewportModuleRemoved()
    {
        var workspace = await _store.CreateAsync(_directory, "EmptyModules");
        Assert.Single(workspace.Project.Layouts).ViewportModules.Clear();

        await _store.SaveAsync(workspace);

        var loaded = await _store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Empty(Assert.Single(loaded.Project.Layouts).ViewportModules);
    }

    [Fact]
    public async Task ProjectFilesDoNotPersistLocalViewportPosition()
    {
        var workspace = await _store.CreateAsync(_directory, "LocalView");
        var layout = Assert.Single(workspace.Project.Layouts);
        layout.Zoom = 3.5;
        layout.Pan = new CadPoint(120, -45);

        await _store.SaveAsync(workspace);

        var json = await File.ReadAllTextAsync(workspace.ProjectFilePath);
        Assert.DoesNotContain("\"zoom\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"pan\"", json, StringComparison.OrdinalIgnoreCase);
        var loaded = await _store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Equal(1, Assert.Single(loaded.Project.Layouts).Zoom);
        Assert.Equal(default, Assert.Single(loaded.Project.Layouts).Pan);
    }

    [Fact]
    public async Task EllipticalArcPreservesSignedSweepWhenUpgradingVersionEight()
    {
        var path = Path.Combine(_directory, "Arc.dfdraw");
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(path, """{"formatVersion":8,"layers":[{}],"entities":[]}""");
        var drawing = await _store.LoadDrawingAsync(path);
        var engine = new Core.Commands.DrawingCommandEngine(drawing);
        Assert.True(engine.Execute("EA 2,3 5 7 315 -270 45").Success);
        await _store.SaveDrawingAsync(path, drawing);
        var loaded = await _store.LoadDrawingAsync(path);
        Assert.Equal(DrawingDocument.CurrentFormatVersion, loaded.FormatVersion);
        Assert.True(CadEllipse.TryCreate(Assert.Single(loaded.Entities), out var arc));
        Assert.Equal(7 * Math.PI / 4, arc.StartAngle, 10);
        Assert.Equal(-1.5 * Math.PI, arc.SweepAngle, 10);
        Assert.Equal(Math.PI / 4, arc.Angle, 10);
        Assert.Equal(7, arc.RadiusY);
    }

    [Fact]
    public async Task BezierControlsSurviveDrawingUpgradeAndReload()
    {
        var path = Path.Combine(_directory, "Bezier.dfdraw");
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(path, """{"formatVersion":10,"layers":[{}],"entities":[]}""");
        var drawing = await _store.LoadDrawingAsync(path);
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Bezier,
            Points = [new(0, 0), new(0, 6), new(6, 6), new(6, 0), new(6, -6), new(12, -6), new(12, 0)]
        });
        await _store.SaveDrawingAsync(path, drawing);
        var loaded = await _store.LoadDrawingAsync(path);
        Assert.Equal(DrawingDocument.CurrentFormatVersion, loaded.FormatVersion);
        var curve = Assert.Single(loaded.Entities);
        Assert.Equal(EntityKind.Bezier, curve.Kind);
        Assert.Equal(drawing.Entities[0].Points, curve.Points);
    }

    [Fact]
    public async Task ClosedSplineFitPointsSurviveDrawingUpgradeAndReload()
    {
        var path = Path.Combine(_directory, "Spline.dfdraw");
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(path, """{"formatVersion":9,"layers":[{}],"entities":[]}""");
        var drawing = await _store.LoadDrawingAsync(path);
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Spline,
            Points = [new(1, 2), new(4, 6), new(8, 2), new(1, 2)]
        });
        await _store.SaveDrawingAsync(path, drawing);
        var loaded = await _store.LoadDrawingAsync(path);
        Assert.Equal(DrawingDocument.CurrentFormatVersion, loaded.FormatVersion);
        var spline = Assert.Single(loaded.Entities);
        Assert.Equal(EntityKind.Spline, spline.Kind);
        Assert.Equal(drawing.Entities[0].Points, spline.Points);
    }

    [Fact]
    public async Task EllipseAxesSurviveDrawingUpgradeAndReload()
    {
        var path = Path.Combine(_directory, "Ellipse.dfdraw");
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(path, """{"formatVersion":7,"layers":[{}],"entities":[]}""");
        var drawing = await _store.LoadDrawingAsync(path);
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Ellipse,
            Points = [new(1, 2), new(4, 6)],
            Radius = 2
        });
        await _store.SaveDrawingAsync(path, drawing);
        var loaded = await _store.LoadDrawingAsync(path);
        Assert.Equal(DrawingDocument.CurrentFormatVersion, loaded.FormatVersion);
        Assert.True(CadEllipse.TryCreate(Assert.Single(loaded.Entities), out var ellipse));
        Assert.Equal(new CadPoint(1, 2), ellipse.Center);
        Assert.Equal(new CadPoint(4, 6), ellipse.Quadrant(0));
        Assert.Equal(2, ellipse.RadiusY);
    }

    [Fact]
    public async Task StandaloneDrawingCanBeSavedDirectly()
    {
        var path = Path.Combine(_directory, "Standalone.dfdraw");
        var drawing = new DrawingDocument { Name = "Standalone", Layers = [new DrawingLayer()] };
        drawing.Entities.Add(new DrawingEntity { LayerId = drawing.Layers[0].Id });

        await _store.SaveDrawingAsync(path, drawing);

        var loaded = await _store.LoadDrawingAsync(path);
        Assert.Equal(1, loaded.Revision);
        Assert.Single(loaded.Entities);
    }

    [Fact]
    public async Task NewerFormatVersionIsRejected()
    {
        var workspace = await _store.CreateAsync(_directory, "Workshop");
        var json = await File.ReadAllTextAsync(workspace.ProjectFilePath);
        var changed = json.Replace("\"formatVersion\": 1", "\"formatVersion\": 999", StringComparison.Ordinal);
        await File.WriteAllTextAsync(workspace.ProjectFilePath, changed);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => _store.LoadProjectAsync(workspace.ProjectFilePath));
        Assert.Contains("supports up to", error.Message);
    }

    [Fact]
    public async Task VersionOneDrawingIsReadableAndUpgradedWhenSaved()
    {
        var path = Path.Combine(_directory, "Legacy.dfdraw");
        var drawing = new DrawingDocument { FormatVersion = 1, Layers = [new DrawingLayer()] };
        await _store.SaveDrawingAsync(path, drawing);
        var json = await File.ReadAllTextAsync(path);
        json = json.Replace(
            $"\"formatVersion\": {DrawingDocument.CurrentFormatVersion}",
            "\"formatVersion\": 1",
            StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, json);

        var loaded = await _store.LoadDrawingAsync(path);

        Assert.Equal(1, loaded.FormatVersion);
        await _store.SaveDrawingAsync(path, loaded);
        Assert.Equal(DrawingDocument.CurrentFormatVersion, loaded.FormatVersion);
    }

    [Fact]
    public async Task SavingVersionTwoRectangleExpandsItToFourCorners()
    {
        var path = Path.Combine(_directory, "LegacyRectangle.dfdraw");
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument
        {
            FormatVersion = 2,
            Layers = [layer],
            Entities =
            [
                new DrawingEntity
                {
                    Kind = EntityKind.Rectangle,
                    LayerId = layer.Id,
                    Points = [new CadPoint(1, 2), new CadPoint(5, 6)]
                }
            ]
        };

        await _store.SaveDrawingAsync(path, drawing);
        var loaded = await _store.LoadDrawingAsync(path);

        Assert.Equal(DrawingDocument.CurrentFormatVersion, loaded.FormatVersion);
        Assert.Equal(
            [new CadPoint(1, 2), new CadPoint(5, 2), new CadPoint(5, 6), new CadPoint(1, 6)],
            Assert.Single(loaded.Entities).Points);
    }

    [Fact]
    public async Task VersionFiveDimensionsRetainTheirProjectionAndOffset()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "Horizontal.dfdraw");
        await File.WriteAllTextAsync(path, """
            {
              "formatVersion": 5,
              "entities": [
                { "kind": "dimension", "points": [{ "x": 1, "y": 2 }, { "x": 4, "y": 6 }],
                  "dimensionAxisDegrees": 0, "dimensionOffset": -5, "radius": 3 }
              ]
            }
            """);
        var drawing = await _store.LoadDrawingAsync(path);
        var entity = Assert.Single(drawing.Entities);
        Assert.Equal(DimensionKind.Linear, entity.DimensionKind);
        Assert.True(DimensionGeometry.TryCreate(entity, out var line));
        Assert.Equal(new CadPoint(1, -3), line.Start);
        Assert.Equal(new CadPoint(4, -3), line.End);
        await _store.SaveDrawingAsync(path, drawing);
        var saved = await _store.LoadDrawingAsync(path);
        Assert.Equal(DrawingDocument.CurrentFormatVersion, saved.FormatVersion);
        Assert.True(DimensionGeometry.TryCreate(Assert.Single(saved.Entities), out var restored));
        Assert.Equal(line, restored);
    }

    [Fact]
    public async Task LegacyDimensionsLoadAlignedAndUpgradeOnSave()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "LegacyDimension.dfdraw");
        await File.WriteAllTextAsync(path, """
            {
              "formatVersion": 4,
              "entities": [
                { "kind": "dimension", "points": [{ "x": 1, "y": 2 }, { "x": 4, "y": 6 }] }
              ]
            }
            """);
        var drawing = await _store.LoadDrawingAsync(path);
        var entity = Assert.Single(drawing.Entities);
        Assert.Null(entity.DimensionAxisDegrees);
        Assert.True(DimensionGeometry.TryCreate(entity, out var line));
        Assert.Equal(5, line.Length);
        Assert.Equal(0, line.Offset);
        await _store.SaveDrawingAsync(path, drawing);
        var saved = await _store.LoadDrawingAsync(path);
        Assert.Equal(DrawingDocument.CurrentFormatVersion, saved.FormatVersion);
        Assert.True(DimensionGeometry.TryCreate(Assert.Single(saved.Entities), out var restored));
        Assert.Equal(line, restored);
    }

    [Fact]
    public async Task SavingLegacyTextAddsDefaultHeightAndNormalizesRotation()
    {
        var path = Path.Combine(_directory, "LegacyText.dfdraw");
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument
        {
            FormatVersion = 3,
            Layers = [layer],
            Entities =
            [
                new DrawingEntity
                {
                    Kind = EntityKind.Text,
                    LayerId = layer.Id,
                    Points = [new CadPoint(1, 2)],
                    Text = "Legacy",
                    TextHeight = 0,
                    TextRotationDegrees = -30
                }
            ]
        };

        await _store.SaveDrawingAsync(path, drawing);
        var loaded = await _store.LoadDrawingAsync(path);
        var text = Assert.Single(loaded.Entities);

        Assert.Equal(DrawingDocument.CurrentFormatVersion, loaded.FormatVersion);
        Assert.Equal(TextGeometry.DefaultHeight, text.TextHeight);
        Assert.Equal(330, text.TextRotationDegrees);
    }

    [Fact]
    public async Task ProjectDrawingPathsCannotEscapeProjectDirectory()
    {
        var workspace = await _store.CreateAsync(_directory, "Contained");
        Assert.Single(workspace.Project.Drawings).RelativePath = "../outside.dfdraw";

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => _store.SaveAsync(workspace));

        Assert.Contains("escapes the project directory", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HistoryCanBeDisabledAndMissingHistoryReadsAsEmpty()
    {
        var workspace = await _store.CreateAsync(_directory, "NoHistory");
        workspace.Project.Settings.CreateHistoryOnSave = false;

        Assert.Empty(await _store.ReadHistoryAsync(workspace.ProjectFilePath));
        await _store.SaveAsync(workspace);

        Assert.Empty(await _store.ReadHistoryAsync(workspace.ProjectFilePath));
        Assert.False(Directory.Exists(Path.Combine(_directory, ".datumforge")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
